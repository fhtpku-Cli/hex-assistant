using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace HexAssistant {
    // 只读自绘画布的独立离线验证：16.24 的 1600×1200 设计按高度等比缩放。
    // 不读取游戏、不联网、不调用生产 ToggleBounds 生成预期值。
    internal static class ToggleChecks {
        static readonly string[] Expected = { "火上浇油", "循环往复", "坦克引擎", "吞噬灵魂" };

        static int Px(double value, double scale) { return (int)Math.Round(value * scale); }
        static double Scale(Size size) { return size.Height / 1200.0; }

        static Rectangle Owned(Size size) {
            double scale = Scale(size);
            int w = Px(228, scale), h = Px(159, scale);
            return new Rectangle(10, size.Height - h - 10, w, h);
        }

        internal static Rectangle Toggle(Size size) {
            double unit = size.Height / 1200.0;
            return new Rectangle(size.Width / 2 - (int)Math.Round(122 * unit), (int)Math.Round(911 * unit),
                (int)Math.Round(247 * unit), (int)Math.Round(89 * unit));
        }

        static Rectangle Card(Size size, int n, int i) {
            double scale = Scale(size), h = size.Height;
            int center = size.Width / 2 + (int)Math.Round((i - (n - 1) * .5) * .342 * h);
            return new Rectangle(center - Px(182, scale), Px(237, scale), Px(364, scale), Px(586, scale));
        }

        static Rectangle Button(Rectangle card, Size size) {
            double scale = Scale(size);
            return new Rectangle(card.X + Px(147, scale), card.Y + Px(611, scale), Px(78, scale), Px(48, scale));
        }

        internal static Bitmap Draw(Size size, int n, string state) {
            int w = size.Width, h = size.Height;
            double scale = Scale(size);
            var result = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(result)) {
                g.Clear(Color.SlateGray);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                using (var source = SeparateChecks.Draw(w, h, n, scale, "缺名单")) {
                    for (int i = 0; i < n; ++i) {
                        int oldX = w / 2 + Px((2 * i - n + 1) * 198 - 182, scale), oldY = h / 10;
                        Rectangle card = Card(size, n, i);
                        Rectangle button = Button(card, size);
                        g.DrawImage(source, card, new Rectangle(oldX, oldY, card.Width, card.Height), GraphicsUnit.Pixel);
                        g.DrawImage(source, button,
                            new Rectangle(oldX + Px(147, scale), oldY + Px(611, scale), button.Width, button.Height), GraphicsUnit.Pixel);
                    }
                }
                // 零选：左下角五个空槽，不预先画任何已选文字。
                Rectangle owned = Owned(size);
                using (var slots = GridChecks.Panel(60, 0)) g.DrawImage(slots, owned);
                Rectangle toggle = Toggle(size);
                if (state == "渐变") {
                    using (var brush = new LinearGradientBrush(toggle, Color.DarkBlue, Color.RoyalBlue, LinearGradientMode.Horizontal))
                        g.FillRectangle(brush, toggle);
                } else {
                    using (var brush = new SolidBrush(state == "悬停" ? Color.RoyalBlue : Color.DarkSlateBlue))
                        g.FillRectangle(brush, toggle);
                }
                int icon = Px(28, scale);
                g.FillEllipse(Brushes.Ivory, toggle.X + (toggle.Width - icon) / 2, toggle.Y + (toggle.Height - icon) / 2, icon, icon);
            }
            return result;
        }

        static void Expect(bool ok, string message) {
            if (!ok) throw new InvalidOperationException(message);
        }

        static string Box(Rectangle r) {
            return r.Left + "," + r.Top + " " + r.Width + "×" + r.Height;
        }

        static void Verify(Size size, int n, string state, string json, Bitmap canvas, Analysis app, ref long time) {
            string tag = size.Width + "×" + size.Height + " " + n + "栏 " + state;
            Rectangle owned = Owned(size), toggle = Toggle(size);
            Rectangle[] cards = Enumerable.Range(0, n).Select(i => Card(size, n, i)).ToArray();
            Rectangle[] buttons = cards.Select(c => Button(c, size)).ToArray();
            string[] blocks = { "卡框", "刷新键" };
            for (int frame = 0; frame < 2; ++frame) {
                string at = tag + " 第" + (frame + 1) + "帧";
                var obs = app.Scan(json, tag, canvas);
                Expect(obs != null, at + " Scan 返回空");
                Expect(obs.Client == size, at + " 画布尺寸=" + obs.Client);
                Expect(obs.Panel.Phase == Phase.Cards && obs.Panel.Names != null && obs.Panel.Names.Length == n,
                    at + " 未识别到完整" + n + "条候选，实际=" + (obs.Panel.Names == null ? "null" : String.Join("/", obs.Panel.Names)));
                Expect(obs.Panel.Names.SequenceEqual(Expected.Take(n)), at + " 候选卡序=" + String.Join("/", obs.Panel.Names));
                Expect(obs.Owned == owned, at + " 已选区=" + Box(obs.Owned) + "，画上的=" + Box(owned));
                Expect(obs.Count == 0, at + " 零选却被读为" + obs.Count + "个已选");
                Expect(obs.Buttons != null && obs.Buttons.Length == n, at + " 识别到的刷新键数量不符");
                Placement placement;
                var advice = app.Commit(obs, time += 100, 1f, out placement);
                if (frame == 0) {
                    Expect(advice.Tips.Length == 0 && placement.Strips.Length == 0,
                        at + " 首帧不应出建议，实际 tips=" + advice.Tips.Length + " strips=" + placement.Strips.Length);
                    continue;
                }
                Expect(advice.Tips.Length == n && placement.Strips.Length == n,
                    at + " 连续两帧后应为" + n + "条完整建议，实际 tips=" + advice.Tips.Length + " strips=" + placement.Strips.Length);
                for (int i = 0; i < n; ++i)
                    Expect(advice.Tips[i].Title == Expected[i], at + " 第" + i + "条标题=" + advice.Tips[i].Title + "，应为" + Expected[i]);
                Rectangle bounds = new Rectangle(Point.Empty, size);
                for (int i = 0; i < n; ++i) {
                    Rectangle strip = placement.Strips[i];
                    Expect(strip.Width > 0 && strip.Height > 0 && bounds.Contains(strip), at + " 贴条" + i + " 越界 " + Box(strip));
                    int center = strip.Left + strip.Width / 2;
                    Expect(center >= cards[i].Left && center < cards[i].Right,
                        at + " 贴条" + i + " 未对准第" + i + "张卡，贴条=" + Box(strip) + " 卡=" + Box(cards[i]));
                    for (int k = 0; k < n; ++k) {
                        Expect(!strip.IntersectsWith(cards[k]), at + " 贴条" + i + " 挡住" + blocks[0] + k + " " + Box(cards[k]));
                        Expect(!strip.IntersectsWith(buttons[k]), at + " 贴条" + i + " 挡住" + blocks[1] + k + " " + Box(buttons[k]));
                    }
                    Expect(!strip.IntersectsWith(owned), at + " 贴条" + i + " 挡住已选栏 " + Box(owned));
                    Expect(!strip.IntersectsWith(toggle), at + " 贴条" + i + " 挡住切换键 " + Box(toggle));
                    for (int j = 0; j < i; ++j)
                        Expect(!strip.IntersectsWith(placement.Strips[j]), at + " 贴条" + i + " 与贴条" + j + " 重叠");
                }
                // 单独构造有摘要的布局，不给实际识别的卡片编造刷新余额。
                var withSummary = Layout.Place(bounds,Phase.Cards,obs.Panel.Anchors,1,true,owned,Rectangle.Empty,toggle);
                Expect(withSummary.Strips.Length==n && !withSummary.Summary.IsEmpty, at + " 摘要无位置");
                foreach (var p in new[]{placement,withSummary}) {
                    if (p.Summary.IsEmpty) continue;
                    Rectangle summary = p.Summary;
                    Expect(!p.Strips.Any(s=>s.IntersectsWith(summary) || s.IntersectsWith(toggle) || s.IntersectsWith(owned)),at+" 贴条与摘要或按钮相交");
                    Expect(bounds.Contains(summary), at + " 摘要越界 " + Box(summary));
                    for (int k = 0; k < n; ++k) {
                        Expect(!summary.IntersectsWith(cards[k]), at + " 摘要挡住卡框" + k + " " + Box(cards[k]));
                        Expect(!summary.IntersectsWith(buttons[k]), at + " 摘要挡住刷新键" + k + " " + Box(buttons[k]));
                    }
                    Expect(!summary.IntersectsWith(owned), at + " 摘要挡住已选栏 " + Box(owned));
                    Expect(!summary.IntersectsWith(toggle), at + " 摘要挡住切换键 " + Box(toggle));
                }
            }
        }

        internal static void Run() {
            var json = AnalysisChecks.Sample("芮尔");
            var sizes = new[] { new Size(1280, 720), new Size(1920, 1080), new Size(2560, 1440), new Size(3440, 1440) };
            var states = new[] { "普通", "渐变", "悬停" };
            int total = 0, passed = 0, failed = 0;
            string first = null;
            long time = 0;
            foreach (Size size in sizes)
                foreach (int n in new[] { 3, 4 })
                    foreach (string state in states) {
                        total++;
                        string tag = size.Width + "×" + size.Height + " " + n + "栏 " + state;
                        try {
                            using (Bitmap canvas = Draw(size, n, state)) {
                                var app = new Analysis(OpeningStream.References());
                                Verify(size, n, state, json, canvas, app, ref time);
                            }
                            passed++;
                        } catch (Exception ex) {
                            failed++;
                            if (first == null) first = tag + "：" + ex.Message;
                            Console.WriteLine("失败 " + tag + "：" + ex.Message);
                        }
                    }
            Console.WriteLine("中央切换按钮检查：通过=" + passed + "/" + total + "，失败=" + failed);
            if (failed > 0) throw new InvalidOperationException("切换按钮验证失败 " + failed + "/" + total + "：" + first);
        }
    }
}
