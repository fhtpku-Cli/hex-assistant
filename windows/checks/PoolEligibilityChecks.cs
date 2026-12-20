using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    // 候选池只影响追加建议；次数或品质资格不足时仍显示已确认的整排候选。
    internal static class PoolEligibilityChecks {
        static readonly string[] Gold = { "火上浇油", "循环往复", "坦克引擎", "吞噬灵魂" };

        static void Check(bool ok, string reason) {
            if (!ok) throw new InvalidOperationException("候选池资格：" + reason);
        }

        static string Join(string[] values) { return String.Join("|", values); }

        static string[] Names(int columns, bool mixed) {
            var names = new string[columns];
            for (int i = 0; i < columns; i++)
                names[i] = mixed && i == 1 ? "巨像的勇气" : Gold[i];
            return names;
        }

        static string Repeated(string value, int columns) {
            var cells = new string[columns];
            for (int i = 0; i < columns; i++) cells[i] = value;
            return Join(cells);
        }

        // 共享按钮至少留一栏可刷新，是否应查询只取决于次数和同级品质。
        static string SharedButtons(int columns) {
            var cells = new string[columns];
            for (int i = 0; i < columns; i++) cells[i] = i == 0 ? "可刷新" : "已刷新";
            return Join(cells);
        }

        // 仅左端一栏缺数字；false 时其余已知次数全为零。
        static string PartialButtons(int columns, bool positive) {
            var cells = new string[columns];
            for (int i = 0; i < columns; i++) cells[i] = "刷新0次";
            cells[0] = "刷新次";
            if (positive) cells[2] = "刷新1次";
            return Join(cells);
        }

        static Bitmap Scene(int columns, string[] names, string controls, string footer) {
            if (controls == null) return SeparateChecks.Draw(1920, 1080, columns, 1, "", names);
            int height = columns == 4 ? 384 : 380;
            using (var panel = RegionReaderChecks.Draw(columns * 320, height, 32, false, "选择强化",
                Join(names), controls, footer))
            using (var owned = RegionReaderChecks.Draw(640, 120, 32, false, "已选强化0"))
                return SessionChecks.Compose(new Size(1920, 1080), panel, owned);
        }

        static void RunCase(TestOwner owner, string json, int columns, string state,
            string[] names, string controls, string footer, int slotQueries, int sharedQueries) {
            string label = columns + "栏 " + state;
            long now = 0;
            int slotCalls = 0, sharedCalls = 0;
            Func<Snapshot, string[][]> slots = delegate(Snapshot snap) {
                Interlocked.Increment(ref slotCalls);
                return null;
            };
            Func<Snapshot, string[]> shared = delegate(Snapshot snap) {
                Interlocked.Increment(ref sharedCalls);
                return null;
            };
            using (var scene = Scene(columns, names, controls, footer))
            using (var host = new SessionHost(owner, slots, delegate { return now; }, shared)) {
                Frame confirmed = null;
                host.CardsConfirmed += s => { confirmed = s.Current; };
                Action submit = delegate {
                    now += 100;
                    Check(host.Submit(json, "pool-eligibility", scene, 1f, now - 20, now),
                        label + " 帧未接收");
                };
                submit();
                SessionChecks.Drain(host);
                Check(Volatile.Read(ref slotCalls) == 0 && Volatile.Read(ref sharedCalls) == 0 &&
                    !host.Visible && host.Current == null, label + " 首帧提前查询或显示");
                submit();
                SessionChecks.Drain(host);
                Check(Volatile.Read(ref slotCalls) == slotQueries &&
                    Volatile.Read(ref sharedCalls) == sharedQueries,
                    label + " 查询次数不符：" + slotCalls + "/" + sharedCalls);
                Check(host.Visible && host.Current != null && confirmed != null, label + " 未显示本排");
                if (controls == null) Check(confirmed.CanReroll == null, label + " 装饰图案被当成次数");
                else if (controls.Contains("次")) {
                    var left = controls.Split('|').Select(b => b == "刷新次" ? -1 : b[b.Length - 2] - '0');
                    Check(confirmed.SlotRemaining != null && confirmed.SlotRemaining.SequenceEqual(left), label + " 逐栏读数不符");
                } else {
                    Check(confirmed.Remaining == (footer == "" ? -1 : footer[footer.Length - 2] - '0') &&
                        confirmed.CanReroll != null && confirmed.CanReroll.SequenceEqual(controls.Split('|').Select(c => c == "可刷新")),
                        label + " 共享次数或可刷状态不符");
                }
                Check(host.Current.Tips.Length == columns &&
                    host.Current.Tips.Select(t => t.Title).SequenceEqual(names),
                    label + " 贴条与本排不一致");
            }
        }

        // 缺字时若启动慢查询，即使数字已经补齐，唯一的后台查询仍被占用。
        static void Recovery(TestOwner owner, string json) {
            var names = Names(3, false);
            using (var missing = Scene(3, names, "金色刷新次|刷新0次|刷新0次", ""))
            using (var full = Scene(3, names, "金色刷新2次|刷新0次|刷新0次", ""))
            using (var release = new ManualResetEvent(false)) {
                long now = 0;
                int missed = 0, valid = 0;
                using (var host = new SessionHost(owner, s => {
                    if (s.Current.SlotRemaining[0] < 0) {
                        Interlocked.Increment(ref missed);
                        release.WaitOne(2500);
                        return null;
                    }
                    Interlocked.Increment(ref valid);
                    return new[] { new[] { "巨像的勇气" }, null, null };
                }, () => now)) {
                    try {
                        foreach (var image in new[] { missing, missing, full, full }) {
                            now += 100;
                            Check(host.Submit(json, "recover", image, 1, now, now), "恢复时帧未接收");
                            SessionChecks.Drain(host);
                            if (now == 200) Check(host.Visible && host.Current.Tips.Length == 3 &&
                                host.Current.Refresh == "", "缺字时应只比较本排");
                            if (now < 400) Check(valid == 0 && missed == 0, "补齐前提前查询");
                        }
                        Check(valid == 1 && missed == 0 && host.Visible &&
                            host.Current.Refresh == "左栏升阶找巨像的勇气，刷新余2次", "补齐后错过升阶机会");
                    } finally { release.Set(); }
                }
            }
        }

        internal static void Run() {
            string json = AnalysisChecks.Sample("芮尔");
            int cases = 0;
            using (var owner = new TestOwner {
                FormBorderStyle = FormBorderStyle.None,
                Opacity = 0,
                StartPosition = FormStartPosition.Manual,
                ShowInTaskbar = false,
                Bounds = new Rectangle(-24000, -23000, 1920, 1080)
            }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "宿主必须离屏");
                owner.Show();
                foreach (int columns in new[] { 3, 4 }) {
                    string[] names = Names(columns, false);
                    string[] mixed = Names(columns, true);
                    RunCase(owner, json, columns, "独立卡框", names, null, "", 0, 0);
                    RunCase(owner, json, columns, "无次数", names, SharedButtons(columns), "", 0, 0);
                    RunCase(owner, json, columns, "逐栏全零", names,
                        Repeated("刷新0次", columns), "", 0, 0);
                    RunCase(owner, json, columns, "共享全零", names,
                        Repeated("已刷新", columns), "剩余刷新0次", 0, 0);
                    RunCase(owner, json, columns, "共享全锁", names,
                        Repeated("不可刷新", columns), "剩余刷新2次", 0, 0);
                    RunCase(owner, json, columns, "混合等级共享", mixed,
                        SharedButtons(columns), "剩余刷新1次", 0, 0);
                    RunCase(owner, json, columns, "逐栏缺读且其余全零", names,
                        PartialButtons(columns, false), "", 0, 0);
                    RunCase(owner, json, columns, "逐栏部分读数有一栏已知正数", names,
                        PartialButtons(columns, true), "", 1, 0);
                    RunCase(owner, json, columns, "同级共享余一次", names,
                        SharedButtons(columns), "剩余刷新1次", 0, 1);
                    cases += 9;
                }
                Recovery(owner, json);
                owner.Close();
            }
            Console.WriteLine("候选池资格：{0} 组，另有缺字后连续补齐恢复", cases);
        }
    }
}
