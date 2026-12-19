using System.Drawing;
using System.Drawing.Text;

namespace HexAssistant {
    // 标准离线自检与窗口回归共用的原创文字面板。
    internal static class OfflinePanel {
        internal static Bitmap Draw(int width, int height, int pixels, bool dark, params string[] rows) {
            var bitmap = new Bitmap(width, height);
            using (var g = Graphics.FromImage(bitmap))
            using (var font = new Font("Microsoft YaHei", pixels, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center }) {
                g.Clear(dark ? Color.MidnightBlue : Color.Ivory);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                for (int y = 0; y < rows.Length; y++) {
                    var cells = rows[y].Split('|');
                    for (int x = 0; x < cells.Length; x++)
                        g.DrawString(cells[x], font, dark ? Brushes.White : Brushes.Black,
                            width * (x + .5f) / cells.Length, (y + .5f) * height / rows.Length - pixels * .65f, format);
                }
            }
            return bitmap;
        }
    }
}
