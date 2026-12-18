using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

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

    internal static partial class GridChecks {
        // 每个资源组一个原创几何图案。空槽也有独立样式，未知图案不能降级为空槽。
        internal static Bitmap Tile(int id, int side, bool dim) {
            var image = new Bitmap(side,side);
            using (var g = Graphics.FromImage(image)) {
                g.Clear(Color.MidnightBlue);
                var pattern = new Random(157+id*17);
                for (int i=0;i<36;i++) if (pattern.Next(2)==1) {
                    int x=i%6, y=i/6;
                    g.FillRectangle(dim ? Brushes.Gray : Brushes.White, x*side/6,y*side/6,side/6,side/6);
                }
            }
            return image;
        }

        internal static Bitmap Panel(int side, params int[] ids) {
            // 默认画五格。额外给出的右下图案专用于检测溢出，不能在造样时被截掉。
            if (ids.Length>6) throw new ArgumentOutOfRangeException("ids");
            var panel = new Bitmap(228*side/60,159*side/60);
            using (var g=Graphics.FromImage(panel)) {
                g.Clear(Color.Ivory);
                for (int i=0;i<Math.Max(5,ids.Length);i++) {
                    int id = i<ids.Length ? ids[i] : 0;
                    if (id < 0) continue;
                    using (var tile=Tile(id,side,true)) g.DrawImageUnscaled(tile,
                        ((15+69*(i%3))*side+30)/60, ((12+69*(i/3))*side+30)/60);
                }
            }
            return panel;
        }
    }

    internal static partial class OpeningStream {
        internal const int AvailableTile=778;
        internal static OwnedGrid References() {
            var ids=GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct()
                .Select((k,i)=>new { k,i }).ToDictionary(x=>x.k,x=>x.i+1);
            return new OwnedGrid(k=>GridChecks.Tile(k=="" ? 0 : ids[k],60,false),
                (tier,picked)=>GridChecks.Tile(picked ? 601 : 602,60,false),
                ()=>GridChecks.Tile(AvailableTile,60,false));
        }

        internal static Bitmap Pending(Size size,int n,int tile=AvailableTile) {
            double scale=size.Width/1920.0;
            var canvas=SeparateChecks.Draw(size.Width,size.Height,n,scale,"缺名单");
            int h=(int)Math.Round(159*scale);
            using (var slots=GridChecks.Panel(60,tile))
            using (var g=Graphics.FromImage(canvas))
                g.DrawImage(slots,new Rectangle(10,size.Height-h-10,(int)Math.Round(228*scale),h));
            return canvas;
        }
    }
}
