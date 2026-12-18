using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace HexAssistant {
    // 按 16.24 ItemShop 输入区的 1080×775 归一化。外框比输入区略宽，裁剪留出边距。
    public static partial class PanelLocator {
        internal static bool ShopShape(Size size) {
            return size.Width >= 540 && Math.Abs(size.Width * 775.0 / 1080 - size.Height) <= 4;
        }

        internal static Rectangle ShopArea(Rectangle box, int x, int y, int width, int height) {
            return new Rectangle(box.X + (x*box.Width+540)/1080, box.Y + (y*box.Height+387)/775,
                (width*box.Width+540)/1080, (height*box.Height+387)/775);
        }

        // 正式识别和提前撤回共用这六处。物品列表、价格、说明和搜索内容不参与比较。
        internal static Rectangle[] ShopControls(Rectangle r) {
            return new[]{ShopArea(r,25,15,180,37),ShopArea(r,240,15,180,37),
                ShopArea(r,455,15,180,37),ShopArea(r,26,721,92,31),
                ShopArea(r,138,721,92,31),ShopArea(r,775,445,180,32)};
        }

        // 仅筛选可能的店面。必须另行核对所有操作的文字与位置。
        static bool ShopMarks(int[] p, int stride, Rectangle r) {
            if (!ShopShape(r.Size)) return false;
            foreach (var patch in new[] { ShopArea(r,15,15,625,37), ShopArea(r,26,721,92,31),
                ShopArea(r,138,721,92,31), ShopArea(r,710,445,308,32) }) {
                int count = 0;
                for (int y = patch.Top; y < patch.Bottom && count < 8; y++)
                    for (int i = y*stride+patch.Left; i < y*stride+patch.Right; i++)
                        if (Ink(p[i],p[i-1])) count++;
                if (count < 8) return false;
            }
            return true;
        }
    }

    public sealed partial class RegionReader {
        // 原区域笔画用于补读小字号。只有完整字形一致才采用，不把形近字当作同义词。
        static string ShopWord(Bitmap image, Rectangle area) {
            using (var block=image.Clone(area,System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
                var ink=Ink(block);
                var parts=Phrases(ink).ToArray();
                if (parts.Length==0) return null;
                var bounds=parts.Aggregate(Rectangle.Union);
                if (Math.Abs(bounds.Left+bounds.Right-block.Width)>block.Width/3) return null;
                string key=Shape(ink,bounds), match=null;
                for (int px=Math.Max(MinFont,bounds.Height-2); px<=Math.Min(MaxTitleFont,bounds.Height+2); px++) {
                    string name;
                    if (!CenteredFonts[px-MinFont].Value.TryGetValue(key,out name)) continue;
                    if (name==null || (match!=null && match!=name)) return null;
                    match=name;
                }
                return match;
            }
        }

        // 把分页、左下方两个按钮和右侧购买区放大到一张内存图，跳过物品和说明文字。
        Frame ReadShop(Bitmap image) {
            var r=new Rectangle(Point.Empty,image.Size);
            var areas=PanelLocator.ShopControls(r);
            var labels=new string[6];
            using (var strip=new Bitmap(1260,216)) {
                using (var g=Graphics.FromImage(strip)) {
                    g.Clear(image.GetPixel(0,0));
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    for (int i=0;i<areas.Length;i++) {
                        int w=i==3 || i==4 ? 184 : 360;
                        var dst=new Rectangle(210+420*(i%3)-w/2,17+108*(i/3),w,74);
                        g.DrawImage(image,dst,areas[i],GraphicsUnit.Pixel);
                    }
                }
                var words=Recognize(strip);
                for (int i=0;i<areas.Length;i++) {
                    int x=210+420*(i%3), y=54+108*(i/3);
                    var local=words.Where(w=>Math.Abs(w.X-x)<55 && Math.Abs(w.Y-y)<32).ToArray();
                    string text=local.Length==1 ? local[0].Text : null;
                    if (!ShopLabels.Contains(text)) text=ShopWord(image,areas[i]);
                    if (text==null) return new Frame();
                    labels[i]=text;
                }
            }
            if (ShopLabels.Take(3).Except(labels.Take(3)).Any() || !labels.Skip(3).SequenceEqual(ShopLabels.Skip(3)))
                return new Frame();
            return new Frame { Phase=Phase.Shop, Anchors=new[] { r } };
        }

        static readonly string[] ShopLabels={ "推荐", "所有物品", "配装方案", "出售", "撤销", "购买" };
    }
}