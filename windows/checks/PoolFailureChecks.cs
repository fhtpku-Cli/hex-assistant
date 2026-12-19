using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 可选候选池失败时，只撤回池的建议，不丢本轮已确认的基础比较。
    internal static class PoolFailureChecks {
        static void Check(bool ok, string reason) {
            if (!ok) throw new InvalidOperationException("池回调失败恢复：" + reason);
        }

        static string Join(string[] parts) { return String.Join("|", parts); }

        static string[] Names(int columns, bool positive, bool switched) {
            if (positive) {
                if (!switched) return new[] { "火上浇油", "循环往复", "坦克引擎", "吞噬灵魂" }.Take(columns).ToArray();
                // 换掉一栏候选，其他栏与刷新条件保持不变。
                return columns == 3
                    ? new[] { "火上浇油", "循环往复", "吞噬灵魂" }
                    : new[] { "火上浇油", "循环往复", "坦克引擎", "活力焕发" };
            }
            if (!switched) return new[] { "活力焕发", "火上浇油", "神射法师", "超强大脑" }.Take(columns).ToArray();
            return columns == 3
                ? new[] { "坦克引擎", "火上浇油", "神射法师" }
                : new[] { "活力焕发", "火上浇油", "神射法师", "坦克引擎" };
        }

        static string Controls(int columns, bool separate, bool positive) {
            if (separate) {
                string[] cells = positive
                    ? new[] { "金色刷新2次", "刷新0次", "刷新0次", "刷新0次" }
                    : new[] { "刷新0次", "刷新3次", "刷新0次", "刷新0次" };
                return Join(cells.Take(columns).ToArray());
            }
            string[] buttons = positive
                ? new[] { "可刷新", "已刷新", "可刷新", "可刷新" }
                : new[] { "已刷新", "可刷新", "已刷新", "已刷新" };
            return Join(buttons.Take(columns).ToArray());
        }

        static string Footer(bool separate, bool positive) {
            if (separate) return "";
            return positive ? "剩余刷新2次" : "剩余刷新1次";
        }

        static Bitmap Scene(int columns, bool separate, bool positive, bool switched) {
            int height = columns == 4 ? 384 : 380;
            using (var panel = RegionReaderChecks.Draw(columns * 320, height, 32, false, "选择强化",
                Join(Names(columns, positive, switched)), Controls(columns, separate, positive),
                Footer(separate, positive)))
            using (var owned = RegionReaderChecks.Draw(640, 120, 32, false, "已选强化0"))
                return SessionChecks.Compose(new Size(1920, 1080), panel, owned);
        }

        static bool SameAdvice(Advice a, Advice b) {
            if (a.Refresh != b.Refresh || a.Tips.Length != b.Tips.Length) return false;
            for (int i = 0; i < a.Tips.Length; i++) {
                Tip x = a.Tips[i], y = b.Tips[i];
                if (x.Label != y.Label || x.Title != y.Title || x.Reason != y.Reason || x.Highlight != y.Highlight) return false;
            }
            return true;
        }

        static bool SamePlacement(Placement a, Placement b) {
            return a.Compact == b.Compact && a.Summary == b.Summary && a.Strips.SequenceEqual(b.Strips);
        }

        static void RunCase(int columns, bool separate, bool positive, Exception error) {
            string label = columns + "栏/" + (separate ? "逐栏" : "共享") + "/" +
                (positive ? "追刷" : "保留") + "/" + error.GetType().Name;
            string json = AnalysisChecks.Sample("芮尔");
            var engine = new Analysis();
            var control = new Analysis();
            int calls = 0;
            var slots = new string[columns][];
            slots[positive ? 0 : 1] = new[] { positive ? "巨像的勇气" : "循环往复" };
            var shared = new[] { positive ? "不动如山" : "循环往复" };
            Action request = () => { if (++calls == 2) throw error; };
            Func<Snapshot,string[][]> bySlot = s => { request(); return slots; };
            Func<Snapshot,string[]> common = s => { request(); return shared; };
            Advice good = null;
            Placement layout = null;
            using (var rowA = Scene(columns, separate, positive, false))
            using (var rowB = Scene(columns, separate, positive, true)) {
                // 初排两帧、查询失败、恢复、换排两帧。对照引擎接收同一份识别结果，始终不提供池。
                int[] expectedCalls = {0,1,2,3,3,4};
                for (int i=0; i<expectedCalls.Length; i++) {
                    var obs = engine.Scan(json, "pool-failure", i<4 ? rowA : rowB);
                    string tag = label + " 第" + (i+1) + "帧";
                    Check(obs != null && obs.Panel.Names.SequenceEqual(Names(columns,positive,i>=4)),tag+" 牌面不符");
                    Placement placement, plainLayout;
                    long now = (i+1)*100;
                    var plain = control.Commit(obs,now,1,out plainLayout);
                    var advice = engine.Commit(obs,now,1,out placement,null,separate ? bySlot : null,separate ? null : common);
                    Check(calls==expectedCalls[i],tag+" 实际查询次数="+calls);
                    if (i==0 || i==4) {
                        Check(advice.Tips.Length==0 && placement.Strips.Length==0 && placement.Summary.IsEmpty,tag+" 首帧残留旧建议");
                        continue;
                    }
                    Check(advice.Tips.Length==columns && placement.Strips.Length==columns,tag+" 未显示当前完整牌面");
                    if (i==1) {
                        string expected = positive ? (separate ? "巨像的勇气" : "不动如山")
                            : (separate ? "暂不刷新" : "留住最后一次刷新");
                        Check(advice.Refresh.Contains(expected) && !placement.Summary.IsEmpty,tag+" 提示不符 "+advice.Refresh);
                        good=advice; layout=placement;
                    } else if (i==2) {
                        Check(SameAdvice(advice,plain) && SamePlacement(placement,plainLayout),tag+" 与无池比较不符");
                        Check(advice.Refresh=="" && placement.Summary.IsEmpty && advice.Tips.All(t=>t.Label!="可刷新"),tag+" 残留刷新提示");
                    } else if (i==3) {
                        Check(SameAdvice(advice,good) && SamePlacement(placement,layout),tag+" 未立刻恢复");
                    } else Check(advice.Tips.Select(t=>t.Title).SequenceEqual(obs.Panel.Names),tag+" 沿用上一排名称");
                }
            }
        }

        internal static void Run() {
            int cases = 0;
            foreach (int columns in new[] {3,4})
            foreach (bool separate in new[] {true,false})
            foreach (bool positive in new[] {true,false})
            foreach (var error in new Exception[]{new TimeoutException(),new InvalidOperationException(),
                new OperationCanceledException(),new System.IO.IOException(),new FormatException()}) {
                RunCase(columns,separate,positive,error);
                cases++;
            }
            Console.WriteLine("刷新查询失败恢复={0}",cases);
        }
    }
}
