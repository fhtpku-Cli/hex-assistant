using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace HexAssistant {
    // 独立自绘的大字号正反例：采用 22 设计字号、等线、渐变卡面与正文。
    // 每个高度、每种渲染先送错标点再送三个有效标题，拒绝后仍须能继续正确识别。
    // 正例须整词一致，反例必须静默；耗时只包裹 ReadSeparate，不含自绘准备。
    internal static class LargeCardChecks {
        static readonly int[] Heights = { 1152, 1200, 1296, 1440, 1800, 2160 };
        static readonly string[] Valid = { "罪恶快感！", "罪恶快感", "火上浇油" };
        const string Invalid = "罪恶快感？";
        static readonly TextRenderingHint[] Hints = {
            TextRenderingHint.AntiAliasGridFit, TextRenderingHint.ClearTypeGridFit
        };

        static Bitmap Draw(string word, int height, int px, TextRenderingHint hint) {
            Func<int,int> u = x => (int)Math.Round(x * height / 1200.0);
            var card = new Bitmap(u(364), u(586));
            try {
                using (var g = Graphics.FromImage(card))
                using (var format = new StringFormat { Alignment = StringAlignment.Center })
                using (var font = new Font("DengXian", px, GraphicsUnit.Pixel))
                using (var fill = new LinearGradientBrush(new Rectangle(Point.Empty, card.Size),
                    Color.FromArgb(16, 23, 49), Color.FromArgb(39, 50, 71), 27f)) {
                    g.TextRenderingHint = hint;
                    g.FillRectangle(fill, 0, 0, card.Width, card.Height);
                    g.DrawString(word, font, Brushes.Ivory, u(182), u(262), format);
                    g.DrawString("连续命中时生效", font, Brushes.Ivory, u(182), u(386), format);
                }
                return card;
            } catch {
                card.Dispose();
                throw;
            }
        }

        static Frame ReadOne(RegionReader reader, string word, int height, int px,
            TextRenderingHint hint, out long ticks) {
            using (var card = Draw(word, height, px, hint)) {
                var watch = Stopwatch.StartNew();
                var frame = reader.ReadSeparate(card, new[] { new Rectangle(Point.Empty, card.Size) });
                watch.Stop();
                ticks = watch.ElapsedTicks;
                return frame;
            }
        }

        static string Shown(Frame frame) {
            return frame.Names.Length == 0 ? "无" : String.Join("/", frame.Names);
        }

        static double Milliseconds(long ticks) {
            return ticks * 1000.0 / Stopwatch.Frequency;
        }

        internal static int Run() {
            var reader = new RegionReader();
            int positives = 0, negatives = 0;
            foreach (int height in Heights) {
                int px = (int)Math.Round(height * 22.0 / 1200.0);
                double heightMs = 0;
                foreach (var hint in Hints) {
                    long ticks = 0, elapsed;
                    var invalid = ReadOne(reader, Invalid, height, px, hint, out elapsed);
                    ticks += elapsed;
                    if (invalid.Phase != Phase.Quiet || invalid.Names.Length != 0)
                        throw new Exception("大字号误认 高=" + height + " " + hint + " " + Invalid + " → " + Shown(invalid));
                    negatives++;
                    int read = 0;
                    foreach (string word in Valid) {
                        var frame = ReadOne(reader, word, height, px, hint, out elapsed);
                        ticks += elapsed;
                        if (frame.Phase != Phase.Cards || frame.Names.Length != 1 || frame.Names[0] != word)
                            throw new Exception("大字号错读 高=" + height + " " + hint + " " + px + "px " + word + " → " + Shown(frame));
                        positives++;
                        read++;
                    }
                    double ms = Milliseconds(ticks);
                    heightMs += ms;
                    Console.WriteLine("大字号 本进程 高={0} {1} {2}px 正例={3}/{4} 反例=1 识别={5:F1}ms",
                        height, hint == TextRenderingHint.ClearTypeGridFit ? "分色" : "灰色", px, read, Valid.Length, ms);
                }
                Console.WriteLine("大字号 高={0} 两模式合计={1:F1}ms", height, heightMs);
            }
            FontSceneChecks.LargeCanvas();
            int modes = Heights.Length * Hints.Length;
            Console.WriteLine("大字号 高度={0} 模式={1} 正例={2} 反例={3}",
                Heights.Length, Hints.Length, positives, negatives);
            if (positives != modes * Valid.Length || negatives != modes)
                throw new Exception("大字号样本数异常");
            return 0;
        }
    }
}
