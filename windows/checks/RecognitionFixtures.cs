using System;
using System.Drawing;
using System.Drawing.Text;

namespace HexAssistant {
    public static partial class RegionReaderChecks {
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
    internal static partial class SeparateChecks {
        static readonly string[] Names = { "火上浇油", "循环往复", "坦克引擎", "吞噬灵魂" };
        static readonly int[] Counts = { 2, 1, 0, 3 };
        // 按设计图坐标独立绘制，测试端不调用定位器来生成预期值。
        internal static Bitmap Draw(int width, int height, int n, double scale, string fault, string[] titles = null) {
            var canvas = new Bitmap(width,height);
            Func<int,int> px = x => (int)Math.Round(x*scale);
            using (var g = Graphics.FromImage(canvas))
            using (var title = new Font("Microsoft YaHei",px(24),FontStyle.Regular,GraphicsUnit.Pixel))
            using (var number = new Font("Microsoft YaHei",px(18),FontStyle.Regular,GraphicsUnit.Pixel))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center })
            using (var owned = RegionReaderChecks.Draw(360,80,26,false,"已选强化0")) {
                g.Clear(Color.SlateGray);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                if (fault != "缺名单") g.DrawImageUnscaled(owned,12,height-85);
                int y = height/10;
                for (int i=0; i<n; ++i) {
                    if (fault == "缺" + i) continue;
                    int x = width/2 + px((2*i-n+1)*198 - 182);
                    g.FillRectangle(Brushes.MidnightBlue,x,y,px(364),px(586));
                    g.FillEllipse(Brushes.Teal,x+px(132),y+px(104),px(100),px(100));
                    string name = i != n-1 ? Names[i] : fault == "残缺" ? "未知词" : fault == "重名" ? Names[0] : Names[i];
                    g.DrawString(titles==null ? name : titles[i],title,Brushes.White,x+px(182),y+px(262),fmt);
                    if (i!=0 || fault!="缺介绍") g.DrawString("连续命中时生效",number,Brushes.White,x+px(182),y+px(383),fmt);
                    if (i==1 && fault=="缺按钮") continue;
                    int by = y+px(611) + (fault=="错位" && i==0 ? 15 : 0);
                    g.FillRectangle(Brushes.DarkSlateGray,x+px(147),by,px(fault=="错版" ? 93 : 78),px(48));
                    if (fault!="缺次数" || i!=0) g.DrawString(Counts[i].ToString(),number,Brushes.White,x+px(200),by+px(12),fmt);
                }
            }
            return canvas;
        }
    }
}
