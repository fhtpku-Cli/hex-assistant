using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace HexAssistant {
    // 独立原创的局部画布，只验颜色契约；不读取真实画面，也不经过整窗、定位器或时序。
    internal static class ButtonToneChecks {
        static readonly int[] Heights = { 720, 1080, 1440, 2160 };
        // 每行依次为渐变亮端、暗端、居中浅亮弧；暖棕各色 R-B=+45，冷灰各色 R-B=-8。
        static readonly Color[] Warm = { Color.FromArgb(148, 112, 103), Color.FromArgb(108, 82, 63), Color.FromArgb(240, 220, 195) };
        static readonly Color[] Cool = { Color.FromArgb(106, 112, 114), Color.FromArgb(78, 85, 86), Color.FromArgb(219, 225, 227) };
        static readonly Color[] Boundary = { Color.FromArgb(130, 124, 118), Color.FromArgb(98, 92, 86), Color.FromArgb(230, 220, 218) };
        static readonly Color[] Noisy = { Color.FromArgb(230, 55, 80), Color.FromArgb(35, 175, 70), Color.FromArgb(25, 160, 210), Color.FromArgb(195, 60, 205) };
        static readonly Color[] BrightWarm = { Color.FromArgb(255, 252, 234), Color.FromArgb(255, 251, 210), Color.FromArgb(255, 255, 248) };
        static readonly Color[] BrightCool = { Color.FromArgb(242, 255, 255), Color.FromArgb(232, 253, 255), Color.FromArgb(245, 253, 255) };
        const int CanvasWidth = 192, CanvasHeight = 120;

        static int Px(double value, double scale) { return (int)Math.Round(value * scale); }
        static Rectangle Box(int height) {
            double scale = height / 1080.0;
            int width = Px(78, scale), tall = Px(48, scale);
            return new Rectangle((CanvasWidth - width) / 2, (CanvasHeight - tall) / 2, width, tall);
        }
        static Bitmap Paint(Action<Graphics> paint) {
            Bitmap canvas = new Bitmap(CanvasWidth, CanvasHeight);
            try {
                using (Graphics g = Graphics.FromImage(canvas)) paint(g);
                return canvas;
            } catch { canvas.Dispose(); throw; }
        }
        static void Expect(int height, Bitmap canvas, Rectangle button, RerollTone want, string name) {
            RerollTone got = RegionReader.ButtonTone(canvas, button);
            if (got != want) throw new InvalidOperationException("按钮色调验证失败：" + height + "p " +
                button.Width + "×" + button.Height + " " + name + "，实际=" + got + "，预期=" + want);
        }
        static Bitmap Tone(int height, Color[] p) {
            Rectangle b = Box(height);
            return Paint(g => {
                g.Clear(Color.FromArgb(40, 44, 50));
                using (var fill = new LinearGradientBrush(b, p[0], p[1], 90f)) g.FillRectangle(fill, b);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float d = Math.Min(b.Width, b.Height) * .46f;
                using (var pen = new Pen(p[2], Math.Max(1.5f, d * .15f))) {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, b.X + (b.Width - d) / 2f, b.Y + (b.Height - d) / 2f, d, d, -55f, 280f);
                }
            });
        }
        static Bitmap Split(int height, Color[] left, Color[] right, int warmParts) {
            Rectangle b = Box(height);
            return Paint(g => {
                g.Clear(Color.FromArgb(40, 44, 50));
                int x = b.X + b.Width * warmParts / 4;
                var first = new Rectangle(b.X, b.Y, x - b.X, b.Height);
                var second = new Rectangle(x, b.Y, b.Right - x, b.Height);
                using (var fill = new LinearGradientBrush(first, left[0], left[1], 90f)) g.FillRectangle(fill, first);
                using (var fill = new LinearGradientBrush(second, right[0], right[1], 90f)) g.FillRectangle(fill, second);
            });
        }
        static Bitmap NoiseBoard(int height) {
            Rectangle b = Box(height);
            return Paint(g => {
                g.Clear(Color.FromArgb(40, 44, 50));
                int cell = Math.Max(2, b.Height / 8);
                for (int y = 0; y < b.Height; y += cell)
                for (int x = 0; x < b.Width; x += cell) {
                    using (var fill = new SolidBrush(Noisy[(x / cell + y / cell) % Noisy.Length]))
                        g.FillRectangle(fill, b.X + x, b.Y + y, Math.Min(cell, b.Width - x), Math.Min(cell, b.Height - y));
                }
            });
        }

        internal static void Run() {
            int samples = 0;
            foreach (int height in Heights) {
                Rectangle b = Box(height);
                using (var canvas = Tone(height, Warm)) { Expect(height, canvas, b, RerollTone.Warm, "暖棕"); samples++; }
                using (var canvas = Tone(height, Cool)) { Expect(height, canvas, b, RerollTone.Cool, "冷灰"); samples++; }
            }
            foreach (Color flat in new[] { Color.Black, Color.White }) {
                using (var canvas = Paint(g => g.Clear(flat))) {
                    Expect(1080, canvas, Box(1080), RerollTone.Unknown, flat.R == 0 ? "纯黑" : "纯白"); samples++;
                }
            }
            using (var canvas = Tone(1080, Warm)) {
                Rectangle b = Box(1080);
                Expect(1080, canvas, new Rectangle(CanvasWidth + 4, b.Top, b.Width, b.Height), RerollTone.Unknown, "整框界外"); samples++;
                Expect(1080, canvas, new Rectangle(CanvasWidth - b.Width / 2, b.Top, b.Width, b.Height), RerollTone.Unknown, "右半界外"); samples++;
                Expect(1080, canvas, new Rectangle(-b.Width / 2, b.Top, b.Width, b.Height), RerollTone.Unknown, "左半界外"); samples++;
            }
            foreach (Color[] bright in new[] { BrightWarm, BrightCool }) {
                using (var canvas = Tone(1080, bright)) {
                    Expect(1080, canvas, Box(1080), RerollTone.Unknown, bright == BrightWarm ? "过曝暖" : "过曝冷"); samples++;
                }
            }
            for (int warmParts = 2; warmParts <= 3; warmParts++) {
                using (var canvas = Split(1080, Warm, Cool, warmParts)) {
                    Expect(1080, canvas, Box(1080), RerollTone.Unknown, "左右冷暖 " + warmParts + "/4"); samples++;
                }
            }
            using (var canvas = Tone(1080, Boundary)) { Expect(1080, canvas, Box(1080), RerollTone.Unknown, "均值临界 R-B≈+12"); samples++; }
            using (var canvas = Tone(1080, Warm)) {
                Rectangle b = Box(1080);
                using (var g = Graphics.FromImage(canvas))
                using (var lid = new SolidBrush(Color.FromArgb(226, 218, 210)))
                    g.FillRectangle(lid, Rectangle.Inflate(b, -b.Width / 10, -b.Height / 10));
                Expect(1080, canvas, b, RerollTone.Unknown, "中心遮盖大半"); samples++;
            }
            using (var canvas = NoiseBoard(1080)) { Expect(1080, canvas, Box(1080), RerollTone.Unknown, "明显多色杂块"); samples++; }
            Console.WriteLine("按钮色调通过：正例 8，反例 {0}，样本 {1}（暖棕 R-B≈+45，冷灰 R-B≈-8）", samples - 8, samples);
        }
    }
}
