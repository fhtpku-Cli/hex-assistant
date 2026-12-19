using System;
using System.Drawing;
using System.Windows.Forms;

namespace HexAssistant {
    // 卡名和按键不变、任一栏缺少介绍时，也必须立即撤回，忙时迟到结果不得回填。
    internal static class DetailGapChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("缺介绍：" + message);
        }

        internal static void Run() {
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
                Bounds = new Rectangle(-24000, -23000, 1920, 1080) }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "宿主必须离屏");
                owner.Show();
                foreach (int n in new[] { 3, 4 })
                using (var full = SeparateChecks.Draw(1920, 1080, n, 1, ""))
                for (int i=0; i<n; i++) using (var gap = (Bitmap)full.Clone()) {
                    int center = 960 + (2*i-n+1)*198;
                    using (var g=Graphics.FromImage(gap)) g.FillRectangle(Brushes.MidnightBlue,center-150,445,300,210);
                    string label = n+"栏第"+(i+1)+"张";
                    foreach (bool busy in new[] { false, true }) Submit(owner, label, full, gap, busy);
                    Standalone(owner, label, full, gap);
                }
                owner.Close();
                Console.WriteLine("逐栏缺介绍 21 组：三/四栏的空闲、忙时提交与独立图像，撤回、拒绝旧结果、无闪烁与双帧恢复通过");
            }
        }

        static void Submit(TestOwner owner, string slot, Bitmap full, Bitmap gap, bool busy) {
            string label = slot + (busy ? "忙时" : "空闲") + "提交", json = SessionChecks.TimedSample(400, 9);
            long now = 0;
            using (var host = new SessionHost(owner, null, () => now)) {
                Func<Bitmap, bool> submit = scene => { now += 70; return host.SubmitTimed(json, scene, 1f, now, now); };
                Action confirm = () => {
                    for (int i = 0; i < 2; i++) {
                        Check(submit(full), label + "完整帧未接收");
                        SessionChecks.Drain(host);
                        Check(host.Visible == (i == 1), label + "未按两帧确认");
                    }
                };
                confirm();
                Check(submit(full) && host.Visible, label + "重复完整图闪烁");
                if (!busy) SessionChecks.Drain(host);
                Check(host.Visible && host.Busy == busy, label + "重复完整图后状态错误");
                Check(submit(gap) != busy, label + "缺介绍帧接收状态错误");
                Check(!host.Visible && host.Current == null, label + "缺介绍未立即撤回");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, label + "忙时旧结果回填");
                confirm();
            }
        }

        static void Standalone(TestOwner owner, string slot, Bitmap full, Bitmap gap) {
            string label = slot + "独立图像", json = SessionChecks.TimedSample(400, 9);
            long now = 0;
            using (var host = new SessionHost(owner, null, () => now)) {
                Func<Bitmap, bool> submit = scene => { now += 70; return host.SubmitTimed(json, scene, 1f, now, now); };
                for (int i = 0; i < 2; i++) {
                    Check(submit(full), label + "完整帧未接收");
                    SessionChecks.Drain(host);
                    Check(host.Visible == (i == 1), label + "未按两帧确认");
                }
                var original = host.Current;
                now += 70;
                Check(!host.ReceiveFrame(null, 0, full, 1f, now) && host.Visible && host.Current == original,
                    label + "重复完整图闪烁");
                now += 70;
                Check(!host.ReceiveFrame(null, 0, gap, 1f, now), label + "独立图像被当作有效帧");
                Check(!host.Visible && host.Current == null, label + "缺介绍未立即撤回");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, label + "迟到任务恢复旧建议");
                for (int i = 0; i < 2; i++) {
                    Check(submit(full), label + "恢复帧未接收");
                    SessionChecks.Drain(host);
                    Check(host.Visible == (i == 1), label + "恢复未按两帧确认");
                }
            }
        }
    }
}