using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    // 固定 1920×1080 窗口内，双列已选栏可独立按设计高度缩放。
    // 参考画面由自绘检查场景生成，只把不同分辨率参考里完整的已选框复制到实际窗口的底边；
    // 再用三选就绪画面验证完整识别、首轮收敛以及尺寸变化时的撤回与重新确认。
    internal static class HudWindowChecks {
        static readonly int[] DesignHeights = { 720, 900, 1080 };

        static void Check(bool ok, string tag) { if (!ok) throw new Exception("窗口双列缩放：" + tag); }

        // 左边缘为中心减 676*s，外框 228*s×159*s；s 是设计高度相对 1200 的比例。
        static Rectangle Box(int designHeight) {
            double s = designHeight / 1200.0;
            int width = (int)Math.Round(228 * s);
            int height = (int)Math.Round(159 * s);
            return new Rectangle((int)Math.Round(1920 * .5 - 676 * s), 1080 - height, width, height);
        }

        // 设计高度 H 的参考画面宽 H*16/9、高 H；只裁出它底部的完整已选框，
        // 不缩放参考画面，贴到 1920×1080 实际窗口的底边。
        internal static Bitmap Frame(int designHeight, string fault = "") {
            int width = designHeight * 16 / 9;
            double s = designHeight / 1200.0;
            int boxWidth = (int)Math.Round(228 * s);
            int boxHeight = (int)Math.Round(159 * s);
            var source = new Rectangle((int)Math.Round(width * .5 - 676 * s), designHeight - boxHeight, boxWidth, boxHeight);
            var target = Box(designHeight);
            var canvas = SeparateChecks.Draw(1920, 1080, 3, 1, "缺名单");
            using (var reference = CompactGridChecks.Scene(width, 0, fault, 3))
            using (var dock = reference.Clone(source, reference.PixelFormat))
            using (var g = Graphics.FromImage(canvas)) {
                if (fault == "离底") target.Offset(0, -3);
                if (fault == "错位") target.Offset(5, 0);
                g.DrawImageUnscaled(dock, target.X, target.Y);
                if (fault == "扩宽") g.FillRectangle(Brushes.Ivory, target.Right, target.Top, 3, target.Height);
            }
            return canvas;
        }

        static void Sizes(OwnedGrid grid) {
            string json = AnalysisChecks.Sample("芮尔");
            foreach (int designHeight in DesignHeights)
            using (var image = Frame(designHeight)) {
                string tag = "设计高度 " + designHeight;
                var app = new Analysis(grid);
                long time = 0;
                for (int frame = 0; frame < 2; frame++) {
                    var input = app.Scan(json, "窗口", image);
                    Check(input != null && input.Compact && input.Count == 0 && input.Panel.HasAvailableSlot, tag + " 三选就绪未读出 " + frame);
                    Check(input.Owned == Box(designHeight) && input.Client == new Size(1920, 1080), tag + " 已选框或实际窗口尺寸");
                    Placement layout;
                    var tips = app.Commit(input, time += 100, 1, out layout);
                    int want = frame == 0 ? 0 : 3;
                    Check(tips.Tips.Length == want && layout.Strips.Length == want, tag + " 稳定确认 " + frame + " 实际 " + tips.Tips.Length);
                    if (want > 0) Check(layout.Strips.All(r => !r.IntersectsWith(input.Owned) && !input.Panel.Anchors.Any(r.IntersectsWith)), tag + " 贴条遮挡");
                }
            }
            int rejected = 0;
            foreach (int h in DesignHeights)
            foreach (string fault in new[] { "未知", "右下遮挡", "缺0", "缺2", "额外", "微弱", "离底", "错位", "扩宽" })
            using (var image = Frame(h, fault)) {
                var app = new Analysis(grid);
                Check(app.Scan(json, "缺证", image) == null, h + " 误收不完整画面 " + fault);
                rejected++;
            }
            Console.WriteLine("双列独立缩放：固定窗口自绘参考 正例={0} 反例={1}", DesignHeights.Length, rejected);
        }

        static void SwitchSizes(OwnedGrid grid) {
            long now = 0;
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
                Bounds = new Rectangle(-24000, -23000, 1920, 1080) })
            using (var low = Frame(720))
            using (var mid = Frame(900))
            using (var full = Frame(1080)) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "仅离屏");
                owner.Show();
                using (var host = new SessionHost(owner, null, () => now, references: grid))
                using (var input = new SessionInput(host)) {
                    Action<Bitmap> submit = image => {
                        now += 100; input.Response(SessionChecks.TimedSample(400, 9), now);
                        Check(input.Frame(image, 1, now), "未送入 " + now);
                    };
                    var scenes = new[] { full, low, mid, full };
                    for (int k = 0; k < 2; k++) {
                        submit(scenes[0]); SessionChecks.Drain(host);
                        Check(host.Visible == (k == 1), "初始确认 " + now);
                    }
                    Check(host.Current != null && host.Current.Tips.Length == 3, "初始贴条");
                    for (int i = 0; i + 1 < scenes.Length; i++) {
                        submit(scenes[i]);
                        Check(host.Busy && host.Visible, "重复提交闪烁 " + now);
                        Check(!input.Frame(scenes[i + 1], 1, now += 25) && !host.Visible && host.Current == null, "设计高度变化未立即撤回 " + now);
                        SessionChecks.Drain(host);
                        Check(!host.Visible, "过期建议复现 " + now);
                        submit(scenes[i + 1]); SessionChecks.Drain(host);
                        Check(!host.Visible, "尺寸切换后下一帧沿用旧确认 " + now);
                        submit(scenes[i + 1]); SessionChecks.Drain(host);
                        Check(host.Visible && host.Current != null && host.Current.Tips.Length == 3, "新尺寸稳定后未展示 " + now);
                    }
                    // 仅向旧外框之外扩展底色，原采样区域的图案和亮度完全不动。
                    foreach (int h in DesignHeights) foreach (bool busy in new[] { false, true })
                    using (var normal = Frame(h)) using (var wider = Frame(h, "扩宽")) {
                        submit(normal); SessionChecks.Drain(host);
                        submit(normal); SessionChecks.Drain(host);
                        Check(host.Visible, "扩宽前未确认 " + h);
                        if (busy) submit(normal);
                        Check(!input.Frame(wider, 1, now += 25) && !host.Visible && host.Current == null,
                            "扩宽后旧建议未立即撤回，忙时=" + busy);
                        SessionChecks.Drain(host);
                        Check(!host.Visible, "扩宽后旧建议复现");
                        submit(normal); SessionChecks.Drain(host);
                        Check(!host.Visible, "扩宽后沿用原确认");
                        submit(normal); SessionChecks.Drain(host);
                        Check(host.Visible, "原外框恢复后未显示");
                    }
                }
                owner.Close();
            }
            Console.WriteLine("双列独立缩放：固定窗口 尺寸切换=3 外框扩宽撤回=6");
        }

        internal static void Run() {
            var grid = OpeningStream.References();
            Sizes(grid);
            SwitchSizes(grid);
        }
    }
}
