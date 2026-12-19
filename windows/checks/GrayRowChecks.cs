using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    // 灰阶抗锯齿三栏整排：9–14px 等线/微软雅黑，白/浅金标题，深蓝渐变底，原位与上移。
    // 罪恶快感 与 罪恶快感！ 分两排占同一中槽，两侧固定为 火上浇油、循环往复。
    // 错标点、遮掉字心、单个额外标点必须拒绝；正例漏读、错读或反例被接受均报错。
    internal static class GrayRowChecks {
        const int FirstPx = 9, LastPx = 14;
        static readonly string[] Faces = { "DengXian", "Microsoft YaHei" };
        static readonly string[] Row = { "火上浇油", "循环往复" };
        static readonly string[] Similar = { "罪恶快感", "罪恶快感！" };
        static readonly string[] Body = { "连续命中时生效", "参与击败后生效" };
        static readonly TextRenderingHint[] Hints = { TextRenderingHint.AntiAlias, TextRenderingHint.AntiAliasGridFit };

        static int Px(double v, double scale) { return (int)Math.Round(v * scale); }

        static Rectangle Card(Size size, int i) {
            double scale = size.Height / 1200.0;
            int center = size.Width / 2 + (int)Math.Round((i - 1) * .342 * size.Height);
            return new Rectangle(center - Px(182, scale), Px(237, scale), Px(364, scale), Px(586, scale));
        }

        // 与 PanelLocator.Relative 相同取整，只用于把标题画在 ReadSeparate 会读取的框内。
        static Rectangle Rel(Rectangle c, int x, int y, int w, int h) {
            return new Rectangle(c.X + (x * c.Width + 182) / 364, c.Y + (y * c.Height + 293) / 586,
                (w * c.Width + 182) / 364, (h * c.Height + 293) / 586);
        }

        static Bitmap Draw(Size size, string[] titles, FontFamily family, int px, TextRenderingHint hint,
            bool gold, int raised, int cover) {
            var image = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
            try {
                using (var g = Graphics.FromImage(image))
                using (var back = new LinearGradientBrush(new Rectangle(Point.Empty, size), Color.FromArgb(8, 13, 23), Color.FromArgb(22, 29, 48), 90f))
                using (var format = new StringFormat()) {
                    double scale = size.Height / 1200.0;
                    g.Clear(Color.FromArgb(8, 13, 23));
                    g.TextRenderingHint = hint;
                    g.FillRectangle(back, 0, 0, size.Width, size.Height);
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;
                    format.FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap;
                    for (int i = 0; i < 3; i++) {
                        Rectangle card = Card(size, i);
                        using (var fill = new LinearGradientBrush(card, Color.FromArgb(16, 23, 49), Color.FromArgb(39, 50, 71), 27f)) {
                            g.FillRectangle(fill, card);
                            using (var body = new Font(family, Math.Max(1, Px(20, scale)), FontStyle.Regular, GraphicsUnit.Pixel))
                            using (var detail = new SolidBrush(Color.FromArgb(245, 237, 216)))
                            using (var title = new Font(family, px, FontStyle.Regular, GraphicsUnit.Pixel))
                            using (var ink = new SolidBrush(gold ? Color.FromArgb(242, 213, 149) : Color.White)) {
                                Rectangle area = Rel(card, 44, 348, 276, 194);
                                float line = Px(44, scale);
                                float top = area.Top + (area.Height - 2f * line) / 2f;
                                for (int k = 0; k < 2; k++)
                                    g.DrawString(Body[k], body, detail, new RectangleF(area.Left, top + k * line, area.Width, line), format);
                                Rectangle box = Rel(card, 38, raised == 0 ? 261 : 239, 288, 33);
                                g.DrawString(titles[i], title, ink, (RectangleF)box, format);
                                // 遮掉字心：用同卡渐变擦掉标题中心一方块，不改变其余画面。
                                if (i == cover)
                                    g.FillRectangle(fill, box.X + box.Width / 2 - px / 2, box.Y + box.Height / 2 - px / 2, px, px);
                            }
                        }
                    }
                }
                return image;
            } catch { image.Dispose(); throw; }
        }

        static Frame Read(RegionReader reader, int px, FontFamily family, TextRenderingHint hint, bool gold,
            int raised, string[] titles, int cover) {
            Size size = new Size((int)Math.Round(px * 75 * 16.0 / 9.0), px * 75);
            var slots = new Rectangle[3];
            for (int i = 0; i < 3; i++) slots[i] = Card(size, i);
            using (var image = Draw(size, titles, family, px, hint, gold, raised, cover))
                return reader.ReadSeparate(image, slots);
        }

        internal static void Run() {
            var reader = new RegionReader();
            int hits = 0, missed = 0, rejected = 0;
            foreach (var hint in Hints) {
                int hit = 0, miss = 0, reject = 0;
                for (int f = 0; f < Faces.Length; f++)
                using (var family = new FontFamily(Faces[f]))
                for (int px = FirstPx; px <= LastPx; px++)
                for (int c = 0; c < 2; c++)
                for (int raised = 0; raised < 2; raised++) {
                    int v = (px - FirstPx + f + c + raised) % 2;
                    string tag = hint + " " + Faces[f] + " " + px + "px " + (c == 0 ? "金" : "白") + (raised == 0 ? " 原位" : " 上移");
                    for (int k = 0; k < Similar.Length; k++) {
                        string[] want = { Row[0], Similar[k], Row[1] };
                        var got = Read(reader, px, family, hint, c == 0, raised, want, -1);
                        if (got.Phase == Phase.Quiet && got.Names.Length == 0) {
                            Console.WriteLine(tag + " 漏读 " + Similar[k]);
                            miss++;
                        }
                        else if (got.Phase != Phase.Cards || !got.Names.SequenceEqual(want))
                            throw new Exception(tag + " 读错 " + String.Join("/", want) + " → " + String.Join("/", got.Names));
                        else hit++;
                    }
                    string[][] bad = {
                        new[] { Row[0], v == 0 ? "罪恶快感？" : "罪恶快感。", Row[1] },
                        new[] { Row[0] + (v == 0 ? "！" : ""), Similar[v], Row[1] + (v == 0 ? "" : "！") },
                        new[] { Row[0], Similar[v], Row[1] }
                    };
                    for (int k = 0; k < bad.Length; k++) {
                        var seen = Read(reader, px, family, hint, c == 0, raised, bad[k], k == 2 ? 1 : -1);
                        if (seen.Names.Length != 0 || seen.Phase != Phase.Quiet)
                            throw new Exception(tag + " 误认 " + (k == 0 ? "错标点 " : k == 1 ? "额外标点 " : "遮字心 ") + String.Join("/", bad[k]) + " → " + String.Join("/", seen.Names));
                        reject++;
                    }
                }
                Console.WriteLine("灰阶三栏 {0} 读对={1} 漏读={2} 拒绝={3}", hint, hit, miss, reject);
                hits += hit; missed += miss; rejected += reject;
            }
            Console.WriteLine("灰阶三栏 读对={0} 漏读={1} 拒绝={2}", hits, missed, rejected);
            if (missed!=0 || hits!=192 || rejected!=288) throw new Exception("灰阶三栏识别不完整");
        }
    }
}
