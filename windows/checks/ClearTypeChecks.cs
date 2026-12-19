using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    // 批量试验只检查标题笔画，独立于下方带正文和整排名单的验证。
    public sealed partial class RegionReader {
        internal static void CheckRenderedTitles(TextRenderingHint hint) {
            bool small=hint!=TextRenderingHint.ClearTypeGridFit;
            int hits=0;
            foreach (string face in new[]{"Microsoft YaHei","DengXian","SimHei"})
            foreach (var style in face=="Microsoft YaHei" ? new[]{FontStyle.Regular,FontStyle.Bold} : new[]{FontStyle.Regular})
            foreach (int px in new[]{9,10,11,12,13,14,16,18,22,28}) {
                if (small && px>14) continue;
                int w=18*px, h=(int)Math.Round(33.0*px/16);
                int cardHeight=(int)Math.Round(586.0*px/16);
                using (var image=new Bitmap(w,h))
                using (var g=Graphics.FromImage(image))
                using (var font=new Font(face,px,style,GraphicsUnit.Pixel))
                using (var ink=new SolidBrush(Color.FromArgb(241,209,142)))
                using (var fill=new LinearGradientBrush(new Rectangle(0,0,w,h),Color.FromArgb(16,23,49),Color.FromArgb(39,50,71),27f))
                using (var format=new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center,
                    FormatFlags=StringFormatFlags.NoClip|StringFormatFlags.NoWrap }) {
                    g.TextRenderingHint=hint;
                    foreach (string name in GameData.Augments.Keys)
                    foreach (int width in new[]{w-1,w}) {
                        g.FillRectangle(fill,0,0,w,h);
                        g.DrawString(name,font,ink,new RectangleF(0,0,width,h),format);
                        var seen=WholeTitle(image,cardHeight);
                        if (seen==null || seen.Text!=name)
                            throw new InvalidOperationException(face+" "+style+" "+px+"px 宽"+width+" "+name+" 读到 "+(seen==null ? "空" : seen.Text));
                        hits++;
                    }
                }
            }
            Console.WriteLine("{0} 全目录标题 读对={1}",hint,hits);
        }
    }

    // 只做自绘小字测量：不读真实截图、不接游戏，唯一被测入口是 RegionReader.ReadSeparate。
    // 正例为 9–14px × 微软雅黑/黑体/等线 × 白/金标题 ×（完整四张 + 轮换三张）。
    // 反例在同矩阵上加入错词、改标点、整标题遮挡、半标题遮挡，必须全部返回空帧。
    internal static class ClearTypeChecks {
        const int FirstPx = 9, LastPx = 14;

        // 完整名单中 罪恶快感 与 罪恶快感！ 同时存在，必须按各自的整词分别读出。
        static readonly string[] Roster = { "罪恶快感", "罪恶快感！", "火上浇油", "循环往复" };

        // 三张卡的四个三选场景：四张中任取三张，保证每一个词都出现在三卡布局里。
        static readonly string[][] Triples = {
            new[] { "罪恶快感", "罪恶快感！", "火上浇油" },
            new[] { "罪恶快感", "罪恶快感！", "循环往复" },
            new[] { "罪恶快感", "火上浇油", "循环往复" },
            new[] { "罪恶快感！", "火上浇油", "循环往复" }
        };

        static readonly string[][] BodyLines = {
            new[] { "午后的风很轻", "沿河走慢慢回家" },
            new[] { "清晨的街道很安静", "去花店挑一束花" },
            new[] { "周末在公园散步", "看云慢慢飘过去" },
            new[] { "厨房里飘着饭香", "窗外刚下过小雨" }
        };

        // 下标与 Roster 对齐。下面每一组都不是 GameData.Augments 中的合法卡名。
        static readonly string[][] WrongWords = {
            new[] { "罪恶块感", "罪恶快敢" },
            new[] { "罪恶块感！", "罪恶快敢！" },
            new[] { "火上浇由", "火上浇有" },
            new[] { "循环往夏", "循环往覆" }
        };

        static readonly string[][] WrongPunctuation = {
            new[] { "罪恶快感？", "罪恶快感。" },
            new[] { "罪恶快感？", "罪恶快感。" },
            new[] { "火上浇油！", "火上浇油？" },
            new[] { "循环往复！", "循环往复？" }
        };

        sealed class Face {
            internal readonly string Label;
            internal readonly string Installed;
            internal readonly string[] Aliases;

            internal Face(string label, string installed, params string[] aliases) {
                Label = label;
                Installed = installed;
                Aliases = aliases;
            }
        }

        static Face[] ResolveFaces() {
            using (var installed = new InstalledFontCollection()) {
                var present = new HashSet<string>(installed.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
                return new[] {
                    ResolveFace(present, "微软雅黑", "Microsoft YaHei", "微软雅黑"),
                    ResolveFace(present, "黑体", "SimHei", "黑体"),
                    ResolveFace(present, "等线", "DengXian", "等线")
                };
            }
        }

        static Face ResolveFace(HashSet<string> present, string label, string first, string second) {
            string name = present.Contains(first) ? first : present.Contains(second) ? second : null;
            if (name == null) throw new InvalidOperationException("本机缺少字体 " + label + "（" + first + "/" + second + "）");
            var face = new Face(label, name, first, second);
            using (var font = new Font(face.Installed, 16, FontStyle.Regular, GraphicsUnit.Pixel)) {
                bool alias = face.Aliases.Any(a => String.Equals(a, font.FontFamily.Name, StringComparison.OrdinalIgnoreCase));
                if (!alias) throw new InvalidOperationException("字体发生静默回退：" + face.Label + " → " + font.FontFamily.Name);
            }
            return face;
        }

        static Size CanvasSize(int px) {
            int height = px * 75;
            return new Size((int)Math.Round(height * 16.0 / 9.0), height);
        }

        static double Scale(Size size) { return size.Height / 1200.0; }
        static int Px(double value, double scale) { return (int)Math.Round(value * scale); }

        // 与 FontSceneChecks 相同的独立自绘排布：不调用生产坐标函数。
        static Rectangle Card(Size size, int n, int i) {
            double scale = Scale(size);
            int center = size.Width / 2 + (int)Math.Round((i - (n - 1) * .5) * .342 * size.Height);
            return new Rectangle(center - Px(182, scale), Px(237, scale), Px(364, scale), Px(586, scale));
        }

        // 与生产 PanelLocator.Relative 相同的取整，只用来把标题画在会被读取的框内。
        static Rectangle Rel(Rectangle c, int x, int y, int w, int h) {
            return new Rectangle(
                c.X + (x * c.Width + 182) / 364, c.Y + (y * c.Height + 293) / 586,
                (w * c.Width + 182) / 364, (h * c.Height + 293) / 586);
        }

        static void CheckVocabulary() {
            foreach (string name in Roster)
                if (!GameData.Augments.ContainsKey(name)) throw new InvalidOperationException("卡名表缺少正例词：" + name);
            foreach (var group in new[] { WrongWords, WrongPunctuation })
            foreach (var variants in group)
            foreach (string name in variants)
                if (GameData.Augments.ContainsKey(name)) throw new InvalidOperationException("反例词变成了合法卡名：" + name);
        }

        // coverMode：0 无遮挡，1 盖住整个标题框，2 盖住左半，3 盖住右半。
        // 遮挡用同一张卡片的渐变笔刷重画，把字从画面上擦掉，不能在标题框里留下可见字形。
        static Bitmap Draw(Size size, string[] titles, int colorIndex, Face face, int px, int coverIndex, int coverMode) {
            int n = titles.Length;
            var image = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
            try {
                using (var g = Graphics.FromImage(image))
                using (var whole = new LinearGradientBrush(new Rectangle(0, 0, size.Width, size.Height), Color.FromArgb(8, 13, 23), Color.FromArgb(22, 29, 48), 90f))
                using (var format = new StringFormat()) {
                    g.Clear(Color.FromArgb(8, 13, 23));
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.FillRectangle(whole, new Rectangle(0, 0, size.Width, size.Height));
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;
                    format.FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap;
                    for (int i = 0; i < n; i++) {
                        Rectangle card = Card(size, n, i);
                        using (var fill = new LinearGradientBrush(card, Color.FromArgb(16, 23, 49), Color.FromArgb(39, 50, 71), 27f)) {
                            g.FillRectangle(fill, card);
                            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                            using (var body = new Font(face.Installed, Math.Max(1, Px(20, Scale(size))), FontStyle.Regular, GraphicsUnit.Pixel))
                            using (var bodyInk = new SolidBrush(Color.FromArgb(245, 237, 216))) {
                                Rectangle area = Rel(card, 44, 348, 276, 194);
                                float lineHeight = Px(44, Scale(size));
                                float top = area.Top + (area.Height - 2f * lineHeight) / 2f;
                                for (int k = 0; k < 2; k++)
                                    g.DrawString(BodyLines[i % BodyLines.Length][k], body, bodyInk,
                                        new RectangleF(area.Left, top + k * lineHeight, area.Width, lineHeight), format);
                            }
                            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                            Rectangle titleBox = Rel(card, 38, 261, 288, 33);
                            using (var title = new Font(face.Installed, px, FontStyle.Regular, GraphicsUnit.Pixel))
                            using (var titleInk = new SolidBrush(colorIndex == 0 ? Color.White : Color.FromArgb(242, 213, 149)))
                                g.DrawString(titles[i], title, titleInk, (RectangleF)titleBox, format);
                            if (i == coverIndex && coverMode != 0) {
                                Rectangle cover = titleBox;
                                if (coverMode == 2) cover.Width = titleBox.Width / 2;
                                if (coverMode == 3) {
                                    cover.X = titleBox.X + titleBox.Width / 2;
                                    cover.Width = titleBox.Right - cover.X;
                                }
                                g.FillRectangle(fill, cover);
                            }
                        }
                    }
                }
                return image;
            } catch {
                image.Dispose();
                throw;
            }
        }

        static Frame Read(RegionReader reader, Size size, string[] titles, int colorIndex, Face face, int px, int coverIndex, int coverMode) {
            var slots = new Rectangle[titles.Length];
            for (int i = 0; i < slots.Length; i++) slots[i] = Card(size, titles.Length, i);
            using (var image = Draw(size, titles, colorIndex, face, px, coverIndex, coverMode))
                return reader.ReadSeparate(image, slots);
        }

        internal static void Run() {
            CheckVocabulary();
            var faces = ResolveFaces();
            var reader = new RegionReader();
            int hits = 0, blocked = 0;
            for (int f = 0; f < faces.Length; f++)
            for (int px = FirstPx; px <= LastPx; px++)
            for (int color = 0; color < 2; color++) {
                Size size = CanvasSize(px);
                string tag = faces[f].Label + " " + px + "px " + (color == 0 ? "白" : "金");
                int slot = (px - FirstPx + f + color) % Roster.Length;
                foreach (var expected in new[] { Roster, Triples[slot] }) {
                    var got = Read(reader, size, expected, color, faces[f], px, -1, 0);
                    if (got.Phase != Phase.Cards || !got.Names.SequenceEqual(expected))
                        throw new InvalidOperationException(tag + " 期望 " + String.Join("/", expected) + "，读到 " + String.Join("/", got.Names));
                    hits++;
                }
                int variant = (px - FirstPx + color) % 2;
                for (int kind = 0; kind < 4; kind++) {
                    var titles = (string[])Roster.Clone();
                    int cover = 0;
                    if (kind == 0) titles[slot] = WrongWords[slot][variant];
                    else if (kind == 1) titles[slot] = WrongPunctuation[slot][variant];
                    else cover = kind == 2 ? 1 : 2 + variant;
                    var got = Read(reader, size, titles, color, faces[f], px, slot, cover);
                    if (got.Phase != Phase.Quiet || got.Names.Length != 0)
                        throw new InvalidOperationException(tag + " 反例误认 " + titles[slot] + " 遮挡=" + cover);
                    blocked++;
                }
            }
            Console.WriteLine("ClearType 小字 读对={0} 拒绝={1}", hits, blocked);
        }
    }
}
