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

        internal static void Run() {
            int thresholdCases = 0, swapCases = 0;
            foreach (int count in new[] { 3, 4 })
                foreach (bool shared in new[] { true, false })
                    foreach (bool golden in new[] { true, false }) {
                        for (int left = 1; left <= 3; left++) {
                            Threshold(count, shared, golden, left);
                            thresholdCases += 9;
                        }
                        Swap(count, shared, golden);
                        swapCases += 2;
                    }
            Console.WriteLine("首次刷新门槛：{0} 组分数档位；双栏机会成本换位：{1} 组", thresholdCases, swapCases);
        }
    }
}
