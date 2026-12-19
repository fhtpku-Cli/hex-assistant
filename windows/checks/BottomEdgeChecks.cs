using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace HexAssistant {
    // 贴底已选栏的底边可能与画布边界重合，渐变底色未必在最后一行留下可配对的对比边。
    // 这里直接绘制 228×159 五格图案，只检查定位结果，不把图标识别或名称解码混入取舍。
    internal static class BottomEdgeChecks {
        const int Width = 228;
        const int Height = 159;
        const int Side = 60;
        static readonly int[] CanvasWidths = { 1280, 1920, 3440, 4096 };
        static readonly int[] TileX = { 15, 84, 153, 15, 84 };
        static readonly int[] TileY = { 12, 12, 12, 81, 81 };
        static readonly int[] Ids = { 1, 2, 3, 4, 5 };
        static int positives, missed, controls, controlWrong, negatives, negativeWrong;

        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("贴底渐变已选栏检查：" + message);
        }

        static int HeightFor(int width) {
            if (width == 4096) return 1152; // 比普通边长阈值更窄的已选栏
            return width == 3440 ? 1440 : width * 9 / 16;
        }

        static Rectangle Expected(int width, int height) {
            return new Rectangle((width - Width) / 2, height - Height, Width, Height);
        }

        static Bitmap Scene(Bitmap panel, int width, int height, int top) {
            var canvas = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(canvas)) {
                g.Clear(Color.SlateGray);
                g.DrawImageUnscaled(panel, (width - Width) / 2, top);
            }
            return canvas;
        }

        // 先铺竖直渐变，再把原来的五个 60×60 图案格原样贴回；渐变不进入图案内部。
        static Bitmap GradientPanel(Color top, Color bottom) {
            var panel = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (var source = GridChecks.Panel(Side, Ids))
            using (var g = Graphics.FromImage(panel))
            using (var brush = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), top, bottom, 90f)) {
                g.FillRectangle(brush, 0, 0, Width, Height);
                for (int i = 0; i < Ids.Length; i++) {
                    var cell = new Rectangle(TileX[i], TileY[i], Side, Side);
                    g.DrawImage(source, cell, cell, GraphicsUnit.Pixel);
                }
            }
            Check(IconsUnchanged(panel), "渐变改写了图案内部");
            Check(panel.GetPixel(0, 0).ToArgb() != panel.GetPixel(0, Height - 1).ToArgb(), "底色没有形成渐变");
            return panel;
        }

        static bool IconsUnchanged(Bitmap gradient) {
            using (var source = GridChecks.Panel(Side, Ids)) {
                for (int i = 0; i < Ids.Length; i++)
                    for (int y = TileY[i]; y < TileY[i] + Side; y++)
                        for (int x = TileX[i]; x < TileX[i] + Side; x++)
                            if (gradient.GetPixel(x, y).ToArgb() != source.GetPixel(x, y).ToArgb()) return false;
            }
            return true;
        }

        // 在指定侧边中段挖去约一半高度、10 像素深；五格与完整宽高不变，只打断一条侧边。
        static Bitmap CutSide(Bitmap source, bool left) {
            var panel = (Bitmap)source.Clone();
            int top = Height / 4;
            using (var g = Graphics.FromImage(panel))
                g.FillRectangle(Brushes.SlateGray, left ? 0 : Width - 10, top, 10, Height - 2 * top);
            Check(IconsUnchanged(panel), "削边误伤图案内部");
            int changed = 0;
            for (int y = 0; y < Height; y++) {
                var edge = source.GetPixel(left ? 0 : Width - 1, y);
                var cut = panel.GetPixel(left ? 0 : Width - 1, y);
                if (edge.ToArgb() != cut.ToArgb()) changed++;
            }
            Check(changed >= Height / 2 - 1, "削边不足半条边");
            return panel;
        }

        // 悬浮时把渐变底部 16 行羽化进画布色：顶边清晰、两侧仍足够连续，但没有任何可配对的下沿。
        static Bitmap WithoutBottom(Bitmap source) {
            var panel = (Bitmap)source.Clone();
            const int fade = 16;
            for (int y = Height - fade; y < Height; y++) {
                double t = (y - (Height - fade) + 1.0) / fade;
                for (int x = 0; x < Width; x++) {
                    Color c = source.GetPixel(x, y);
                    int r = (int)Math.Round(c.R * (1.0 - t) + Color.SlateGray.R * t);
                    int g = (int)Math.Round(c.G * (1.0 - t) + Color.SlateGray.G * t);
                    int b = (int)Math.Round(c.B * (1.0 - t) + Color.SlateGray.B * t);
                    panel.SetPixel(x, y, Color.FromArgb(r, g, b));
                }
            }
            Check(IconsUnchanged(panel), "下沿羽化误伤图案内部");
            return panel;
        }

        static bool Locate(Bitmap canvas, out Rectangle owned, out string detail) {
            Rectangle panel, proof;
            Rectangle[] detached;
            bool ok = PanelLocator.Locate(canvas, out panel, out owned, true, out detached, out proof, true);
            if (!ok) { detail = "未定位"; return false; }
            if (!panel.IsEmpty || detached != null || !proof.IsEmpty) {
                detail = "仅已选栏时应无其它输出，panel=" + panel + " detached=" + (detached == null ? "null" : detached.Length.ToString()) + " proof=" + proof;
                return false;
            }
            detail = "";
            return true;
        }

        static void Positive(string label, Bitmap panel, int width, bool control) {
            int height = HeightFor(width);
            var expected = Expected(width, height);
            using (var canvas = Scene(panel, width, height, expected.Top)) {
                Rectangle owned; string detail;
                bool ok = Locate(canvas, out owned, out detail);
                if (control) controls++; else positives++;
                if (!ok || owned != expected) {
                    if (control) controlWrong++; else missed++;
                    Report(label + " " + width + "×" + height + "：预期已选栏 " + expected + "，实际 " + (ok ? owned.ToString() : detail));
                }
            }
        }

        static void Negative(string label, Bitmap panel, int width, int top) {
            negatives++;
            using (var canvas = Scene(panel, width, HeightFor(width), top)) {
                Rectangle owned; string detail;
                bool ok = Locate(canvas, out owned, out detail);
                if (ok) {
                    negativeWrong++;
                    Report(label + " " + width + "×" + HeightFor(width) + "：不应接受，却定位 " + owned);
                }
            }
        }

        static void Report(string message) { Console.WriteLine(message); }

        internal static void Run() {
            positives = missed = controls = controlWrong = negatives = negativeWrong = 0;
            using (var solid = GridChecks.Panel(Side, Ids))
            using (var warm = GradientPanel(Color.Ivory, Color.Tan))
            using (var fade = GradientPanel(Color.Ivory, Color.SlateGray)) {
                foreach (int width in CanvasWidths) {
                    int height = HeightFor(width);
                    Positive("纯色贴底对照", solid, width, true);
                    Positive("暖色渐变贴底", warm, width, false);
                    Positive("渐隐到画布色贴底", fade, width, false);
                    using (var left = CutSide(warm, true))
                        Negative("左侧边挖去半条", left, width, height - Height);
                    using (var right = CutSide(warm, false))
                        Negative("右侧边挖去半条", right, width, height - Height);
                    using (var floating = WithoutBottom(warm))
                        Negative("无下沿悬浮渐变", floating, width, height - Height - 80);
                }
            }
            Report(String.Format("贴底渐变已选栏：渐变正例通过 {0}/{1}，纯色对照通过 {2}/{3}，反例拒绝 {4}/{5}",
                positives - missed, positives, controls - controlWrong, controls, negatives - negativeWrong, negatives));
            if (missed + controlWrong + negativeWrong != 0)
                throw new InvalidOperationException(String.Format("贴底渐变已选栏检查失败：正例漏读{0} 对照失败{1} 反例误收{2}", missed, controlWrong, negativeWrong));
        }
    }
}
