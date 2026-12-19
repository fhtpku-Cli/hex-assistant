using System;
using System.Linq;

namespace HexAssistant {
    internal static class PartialOfferChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new Exception("逐栏机会：" + message);
        }

        // 合法但没有正向上限建议时，除 Refresh 为空外也不能残留“可刷新”标签。
        static void NoSwap(Advice advice, int count, string message) {
            Check(advice.Refresh == "" && advice.Tips.Length == count &&
                advice.Tips.Count(t => t.Label == "可刷新") == 0, message);
        }

        static Rating Score(int value, int floor) {
            return new Rating { Value = value, Floor = floor, Reason = "模拟机制" };
        }

        static Snapshot State(Frame frame) {
            return new Snapshot {
                Phase = Phase.Cards, Ready = true, Current = frame,
                Player = new Player { Champion = "芮尔", ExpectedPicks = 0 }
            };
        }

        static string SlotLabel(int index, int count) {
            return count == 3 ? "左中右"[index].ToString() : "第" + (index + 1);
        }

        static string[] TierNames(string tier) {
            return GameData.Augments.Keys.Where(k => GameData.Augments[k].Tier == tier &&
                GameData.Augments[k].Tags == 0).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        }

        // 逐一交换未知栏和目标栏，未知栏提供更强的目标，一旦误用就抛错。
        static void Exercise(string[] gold, string[] higher, int count, int unknown, int swap) {
            var names = gold.Take(count).ToArray();
            int best = Enumerable.Range(0,count).First(i => i != swap && i != unknown);
            int other = Enumerable.Range(0,count).Where(i => i != swap && i != unknown && i != best).DefaultIfEmpty(-1).First();
            string target = gold[count], rival = gold[count+1], weak = gold[count+2];
            string upgrade = higher[0];
            var pools = new string[count][];
            pools[unknown] = new[]{gold[count+3]};
            pools[swap] = new[]{target};
            Func<Snapshot,string,Rating> rate = (s,name) => {
                if (name == names[best]) return Score(80,50);
                if (names.Contains(name)) return Score(60,40);
                if (name == target || name == upgrade) return Score(97,48);
                if (name == rival) return Score(95,50);
                if (name == weak) return Score(65,40);
                throw new Exception("误用未知栏或未提供的目标：" + name);
            };
            Func<Frame> make = () => {
                var f = new Frame { Phase=Phase.Cards, Names=names, Tier=GameData.Augments[names[0]].Tier,
                    SlotRemaining=new int[count], Golden=new bool[count], CanReroll=new bool[count] };
                f.SlotRemaining[unknown] = -1;
                f.SlotRemaining[swap] = 1;
                f.CanReroll[swap] = true;
                return f;
            };
            Func<Frame,Advice> run = f => OfferPlan.BySlot(State(f),pools,rate);
            Action<Frame,string> none = (f,msg) => NoSwap(run(f),count,msg);
            Action<Frame,string> want = (f,action) => {
                var a = run(f);
                Check(a.Tips.Length == count && a.Refresh.StartsWith(SlotLabel(swap,count)+"栏"+action) &&
                    a.Tips[swap].Label == "可刷新" && a.Tips.Count(t => t.Label == "可刷新") == 1 &&
                    a.Tips[best].Highlight, "只换已证实的目标栏 " + swap + "，实际 " + a.Refresh);
            };
            var row = make();
            want(row,"刷新找"+target);
            if (other >= 0) {
                row.SlotRemaining[other] = 1;
                row.CanReroll[other] = true;
                pools[other] = new[]{rival};
                want(row,"刷新找"+target);
                pools[other] = null;
            }
            row = make();
            row.CanReroll[swap] = false;
            none(row,"锁定栏不可换");
            row = make();
            row.SlotRemaining[swap] = 0;
            none(row,"零次不换，另有未知栏不报用完");
            row.CanReroll[swap] = false;
            row.SlotRemaining[unknown] = 0;
            Check(run(row).Refresh == "刷新已用完","全零仍可确认");
            row = make();
            pools[best] = new[]{target};
            pools[swap] = null;
            none(row,"无池不借其他栏");
            pools[swap] = new[]{upgrade};
            none(row,"非升阶不借高品质池");
            row.Golden[swap] = true;
            want(row,"升阶找"+upgrade);
            pools[swap] = new[]{weak};
            row = make();
            none(row,"已知栏无提升，不能断言不刷");
            row.SlotRemaining[unknown] = 0;
            Check(run(row).Refresh == "暂不刷新","完整行无提升");
            pools[swap] = new[]{target};
            want(row,"刷新找"+target);

            foreach (var corrupt in new Action<Frame>[] {
                f=>f.SlotRemaining[best]=-1, f=>f.SlotRemaining[best]=-2, f=>f.SlotRemaining[unknown]=-2,
                f=>f.CanReroll[unknown]=true, f=>f.Remaining=0, f=>f.Remaining=2, f=>f.Remaining=-2,
                f=>f.Golden=null, f=>f.CanReroll=null, f=>f.SlotRemaining=new[]{-1},
                f=>Array.Resize(ref f.Golden,count-1), f=>Array.Resize(ref f.Golden,count+1),
                f=>Array.Resize(ref f.CanReroll,count-1), f=>Array.Resize(ref f.CanReroll,count+1),
                f=>Array.Resize(ref f.SlotRemaining,count-1), f=>Array.Resize(ref f.SlotRemaining,count+1)
            }) {
                var invalid = make();
                corrupt(invalid);
                none(invalid,"次数、标记或长度冲突");
            }
        }

        public static void Run() {
            var tiers = new[]{TierNames("银色"),TierNames("金色"),TierNames("棱彩")};
            int groups = 0;
            for (int tier=0; tier<2; tier++) foreach (int n in new[]{3,4})
            for (int missing=0; missing<n; missing++) for (int swap=0; swap<n; swap++) {
                if (missing == swap) continue;
                Exercise(tiers[tier],tiers[tier+1],n,missing,swap);
                groups++;
            }
            Console.WriteLine("未知栏与目标栏换位：{0} 组，含两种升阶、完整行及冲突输入",groups);
        }
    }
}
