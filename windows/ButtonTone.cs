using System;
using System.Drawing;

namespace HexAssistant {
    // 颜色只描述按钮外观，不证明刷新次数、可用性或升阶。
    internal enum RerollTone { Unknown, Warm, Cool }

    public sealed partial class RegionReader {
        static RerollTone ToneAt(Color c) {
            if (c.A < 245 || c.G < 25 || c.G > 212) return RerollTone.Unknown;
            int d = c.R - c.B;
            if (d >= 24 && d <= 80 && c.R >= c.G && c.G >= c.B) return RerollTone.Warm;
            if (d >= -22 && d <= 2 && Math.Abs(c.G - c.B) <= 16 && Math.Abs(c.G - c.R) <= 16)
                return RerollTone.Cool;
            return RerollTone.Unknown;
        }

        internal static RerollTone ButtonTone(Bitmap canvas, Rectangle button) {
            if (canvas == null || button.Width < 24 || button.Height < 16 || button.X < 0 || button.Y < 0 ||
                button.Width > canvas.Width - button.X || button.Height > canvas.Height - button.Y ||
                Math.Abs(button.Width - 78.0 * button.Height / 48) > 3) return RerollTone.Unknown;
            // 在内侧按比例取点。四角或两侧的描边、中心图案都不能单独决定结果。
            int warm = 0, cool = 0;
            for (int half = 0; half < 2; half++) {
                int w = 0, c = 0;
                for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) {
                    int px = button.X + (5 + 2*x + 16*half) * button.Width / 40;
                    int py = button.Y + (9 + 2*y) * button.Height / 32;
                    var tone = ToneAt(canvas.GetPixel(px,py));
                    if (tone == RerollTone.Warm) w++;
                    if (tone == RerollTone.Cool) c++;
                }
                if (Math.Max(w,c) < 39 || Math.Min(w,c) > 8) return RerollTone.Unknown;
                warm += w; cool += c;
            }
            if (warm >= 84) return RerollTone.Warm;
            return cool >= 84 ? RerollTone.Cool : RerollTone.Unknown;
        }
    }
}
