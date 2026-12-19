using System;
using System.Collections.Generic;
using System.Linq;

namespace HexAssistant {
    // 金色刷新只保证这一次升阶：不管还剩几次刷新，目标都要比主牌至少高 15 分。
    // 普通刷新仍按 1/2/3 次分别要求 15/10/7 分；所有分数来自测试内的独立模拟表。
    internal static class FirstRollChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new Exception("FirstRoll: " + message);
        }

        static Rating Score(int value, int floor) {
            return new Rating { Value = value, Floor = floor, Reason = "独立模拟分数" };
        }

        static Snapshot State(Frame frame) {
            return new Snapshot {
                Phase = Phase.Cards, Ready = true, Current = frame,
                Player = new Player { Champion = "芮尔", ExpectedPicks = 0 }
            };
        }

        static string[] TierNames(string tier) {
            return GameData.Augments.Keys
                .Where(k => GameData.Augments[k].Tier == tier && GameData.Augments[k].Tags == 0)
                .OrderBy(k => k, StringComparer.Ordinal).ToArray();
        }

        static Dictionary<string, Rating> Scores(string[] names, int[] values, int[] floors) {
            var table = new Dictionary<string, Rating>();
            for (int i = 0; i < names.Length; i++) table[names[i]] = Score(values[i], floors[i]);
            return table;
        }

        static Func<Snapshot,string,Rating> Rater(Snapshot snapshot, Dictionary<string,Rating> table) {
            return (state, name) => {
                Check(Object.ReferenceEquals(state, snapshot), "评分只能读取当前快照");
                Rating value;
                if (!table.TryGetValue(name, out value))
                    throw new Exception("FirstRoll: 缺少独立模拟分数：" + name);
                return value;
            };
        }

        // 主牌 71 分 / 保底 55；其余牌分更低、保底也更低，因此全部被主牌覆盖。
        // 只有第 2 栏可刷，目标从 71+7 逐分升到 71+15，核对每次刷新的分数门槛。
        static void Threshold(int count, bool shared, bool golden, int left) {
            string[] gold = TierNames("金色");
            string[] prism = TierNames("棱彩");
            string[] names = gold.Take(count).ToArray();
            string target = golden ? prism[0] : gold[count];
            int[] values = count == 3 ? new[] { 71, 55, 50 } : new[] { 71, 55, 50, 45 };
            int[] floors = count == 3 ? new[] { 55, 40, 38 } : new[] { 55, 40, 38, 36 };

            var f = new Frame {
                Phase = Phase.Cards, Names = names, Tier = "金色", Remaining = -1,
                CanReroll = new bool[count], Seen = new string[0]
            };
            f.CanReroll[1] = true;
            if (shared) {
                f.Remaining = left;
                f.Golden = new bool[count];
            } else {
                f.SlotRemaining = new int[count];
                f.SlotRemaining[1] = left;
            }
            if (golden) {
                if (f.Golden == null) f.Golden = new bool[count];
                f.Golden[1] = true;
            }

            var snapshot = State(f);
            var pools = new string[count][];
            pools[1] = new[] { target };
            var table = Scores(names, values, floors);
            var rate = Rater(snapshot, table);

            for (int diff = 7; diff <= 15; diff++) {
                table[target] = Score(71 + diff, 50);
                var advice = OfferPlan.BySlot(snapshot, pools, rate);
                string context = (shared ? "共享次数" : "逐栏次数") + "，" + (golden ? "升阶" : "普通") +
                    "，" + count + " 栏，" + left + " 次，目标差 " + diff + "，提示[" + advice.Refresh + "]";
                Check(advice.Tips != null && advice.Tips.Length == count, "应返回每条候选的建议：" + context);
                int margin = golden ? 15 : (left == 1 ? 15 : (left == 2 ? 10 : 7));
                bool expect = diff >= margin;
                if (expect) {
                    Check(advice.Refresh.Contains((golden ? "升阶找" : "刷新找") + target),
                        "达到本次门槛应建议刷新：" + context);
                    Check(advice.Tips[1].Label == "可刷新", "目标栏应标为可刷新：" + context);
                } else {
                    Check(advice.Refresh == "暂不刷新", "没达到本次门槛应建议暂不刷新：" + context);
                    Check(advice.Tips[1].Label != "可刷新", "没达到门槛不应对目标栏标可刷新：" + context);
                }
            }
        }

        // 两栏同分（55）、同一目标（92），只交换两栏的保底：40/60 或 60/40。
        // 主牌 71/55 覆盖低保底栏，额外成本为 0；高保底栏不被覆盖，需补 60-55=5 分。
        // 所以同样刷两次时，可刷新栏位应跟着低成本的那一栏换位。
        static void Swap(int count, bool shared, bool golden) {
            string[] gold = TierNames("金色");
            string[] prism = TierNames("棱彩");
            string[] names = gold.Take(count).ToArray();
            string target = golden ? prism[0] : gold[count];
            int[] values = count == 3 ? new[] { 71, 55, 55 } : new[] { 71, 55, 55, 45 };

            for (int flip = 0; flip < 2; flip++) {
                int[] floors = flip == 0
                    ? (count == 3 ? new[] { 55, 40, 60 } : new[] { 55, 40, 60, 36 })
                    : (count == 3 ? new[] { 55, 60, 40 } : new[] { 55, 60, 40, 36 });
                int expected = flip == 0 ? 1 : 2;
                var f = new Frame {
                    Phase = Phase.Cards, Names = names, Tier = "金色", Remaining = -1,
                    CanReroll = new bool[count], Seen = new string[0]
                };
                f.CanReroll[1] = true;
                f.CanReroll[2] = true;
                if (shared) {
                    f.Remaining = 2;
                    f.Golden = new bool[count];
                } else {
                    f.SlotRemaining = new int[count];
                    f.SlotRemaining[1] = 2;
                    f.SlotRemaining[2] = 2;
                }
                if (golden) {
                    if (f.Golden == null) f.Golden = new bool[count];
                    f.Golden[1] = true;
                    f.Golden[2] = true;
                }

                var snapshot = State(f);
                var pools = new string[count][];
                pools[1] = new[] { target };
                pools[2] = new[] { target };
                var table = Scores(names, values, floors);
                table[target] = Score(92, 50);
                var rate = Rater(snapshot, table);
                var advice = OfferPlan.BySlot(snapshot, pools, rate);

                string context = (shared ? "共享次数" : "逐栏次数") + "，" + (golden ? "升阶" : "普通") +
                    "，" + count + " 栏，第 " + (flip + 1) + " 种保底排列，提示[" + advice.Refresh + "]";
                Check(advice.Tips != null && advice.Tips.Length == count, "换位应返回逐栏建议：" + context);
                Check(advice.Tips[expected].Label == "可刷新", "机会成本更低的栏应被选中：" + context);
                Check(advice.Tips[3 - expected].Label != "可刷新", "机会成本更高的栏不应被选中：" + context);
                Check(advice.Refresh.Contains((golden ? "升阶找" : "刷新找") + target),
                    "换位提示应指向同一个目标：" + context);
            }
        }

        // 留下的两张各有一项更弱，不能把两者拼成一张零损失替代牌。
        static void SingleReplacement(int count, bool shared, bool golden) {
            var names = TierNames("金色");
            var target = golden ? TierNames("棱彩")[0] : names[count];
            var f = new Frame { Phase=Phase.Cards, Tier="金色", Names=names.Take(count).ToArray(),
                CanReroll=new bool[count], Remaining=shared ? 2 : -1 };
            f.CanReroll[1]=true;
            if (!shared) { f.SlotRemaining=new int[count]; f.SlotRemaining[1]=2; }
            if (golden) { f.Golden=new bool[count]; f.Golden[1]=true; }
            var s=State(f);
            var table=Scores(f.Names,new[]{67,56,49,39},new[]{32,35,35,34});
            var rate=Rater(s,table);
            var pools=new string[count][];
            pools[1]=new[]{target};
            Func<Advice> read=()=>shared && !golden ? OfferPlan.Cards(s,pools[1],rate) : OfferPlan.BySlot(s,pools,rate);
            // 67/32 少 3 点保底，49/35 少 7 点上限。普通门槛 77，升阶门槛 82。
            int threshold=golden ? 82 : 77;
            table[target]=Score(threshold+2,60);
            Check(read().Refresh=="暂不刷新", "不能分别从两张牌取上限与保底");
            table[target]=Score(threshold+3,60);
            Check(read().Tips[1].Label=="可刷新", "达到单张替代的损失后可刷");
            table[names[2]]=Score(55,35);
            table[target]=Score(threshold+1,60);
            Check(read().Tips[1].Label=="可刷新", "另一张只差一点上限");
            table[target]=Score(threshold,60);
            Check(read().Refresh=="暂不刷新", "仍需补回一点上限");
            table[names[2]]=Score(56,35);
            Check(read().Tips[1].Label=="可刷新", "一张牌能同时保留两项时不加价");
        }

        // 同一组自绘金色牌，候选来源只为中栏提供一张模拟目标。
        static void RefreshFlow(string hero) {
            var engine = new Analysis();
            var size = new System.Drawing.Size(1920,1080);
            var pools = new string[][] { null, new[]{"命运之武器"}, null };
            int[] left = { 2,2,3,3,3,3,1,1 };
            using (var owned = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            for (int i=0; i<left.Length; i++) {
                const string names = "质变：棱彩阶|装填|缩小引擎";
                using (var panel = RegionReaderChecks.Draw(960,380,32,false,"选择强化",names,
                    "刷新0次|刷新"+left[i]+"次|刷新0次",""))
                using (var image = SessionChecks.Compose(size,panel,owned)) {
                    var frame = engine.Scan(AnalysisChecks.Sample(hero),"刷新代价",image);
                    Check(frame!=null && String.Join("|",frame.Panel.Names)==names, "全角冒号不能切断卡名");
                    Placement layout;
                    var advice = engine.Commit(frame,(i+1)*120,1,out layout,null,s=>i==4 ? null : pools);
                    bool pending = i==0 || left[i]!=left[i-1];
                    bool replace = hero=="DrMundo" && left[i]==3 && i!=4 && !pending;
                    string expected = pending || i==4 ? "" : replace ? "中栏刷新找命运之武器，余3次" : "暂不刷新";
                    Check(advice.Refresh==expected && layout.Summary.IsEmpty==(expected=="") &&
                        advice.Tips.Length==(pending ? 0 : 3) && layout.Strips.Length==advice.Tips.Length &&
                        (pending || (advice.Tips[1].Label=="可刷新")==replace),hero+" 刷新代价第"+(i+1)+"帧");
                }
            }
        }

        internal static void Run() {
            RefreshFlow("DrMundo");
            RefreshFlow("Rell");
            int thresholdCases = 0, swapCases = 0;
            foreach (int count in new[] { 3, 4 })
                foreach (bool shared in new[] { true, false })
                    foreach (bool golden in new[] { true, false }) {
                        for (int left = 1; left <= 3; left++) {
                            Threshold(count, shared, golden, left);
                            thresholdCases += 9;
                        }
                        Swap(count, shared, golden);
                        SingleReplacement(count, shared, golden);
                        swapCases += 2;
                    }
            Console.WriteLine("首次刷新门槛：{0} 组分数档位；双栏机会成本换位：{1} 组，单张替代 40 项，整窗 16 帧", thresholdCases, swapCases);
        }
    }
}
