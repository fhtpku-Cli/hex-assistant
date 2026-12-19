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

        // 只略过贯穿页签条的直边。竖笔画、残缺字和额外页签仍在后续分组中。
        static bool TabEdge(int[] pixels,int stride,int at,int height) {
            if (!Ink(pixels[at],pixels[at-1],9)) return false;
            int left=pixels[at-1],right=pixels[at];
            for (int y=1;y<height;y++) {
                at+=stride;
                if (pixels[at-1]!=left || pixels[at]!=right) return false;
            }
            return true;
        }

        // 右侧合成提示从设计稿 x=944 开始。为两种外沿留出取整余量。
        static Rectangle TabStrip(Rectangle r) { return ShopArea(r,15,15,655,37); }

        // 在同一行寻找实际文字列。先把相邻字归在一起，额外一列不能藏在两个固定框之间。
        static Rectangle[] ShopTabs(Rectangle strip,int[] pixels,int stride,int start) {
            int w=strip.Width,h=strip.Height;
            var columns=new bool[w];
            for (int x=1;x<w;x++) {
                int first=start+x;
                if (TabEdge(pixels,stride,first,h)) continue;
                for (int y=0;y<h;y++) {
                    int i=first+y*stride;
                    if (Ink(pixels[i],pixels[i-1],9)) { columns[x]=true; break; }
                }
            }
            var words=Bands(columns,Math.Max(3,h/4));
            if (words.Count!=3) return null;
            var tabs=new Rectangle[3];
            for (int i=0;i<3;i++) {
                var word=words[i];
                if (word.Length<h/2 || word.Length>3*h || word.Start<1 || word.End>=w) return null;
                int left=i==0 ? 0 : words[i-1].End;
                int right=i==2 ? w : words[i+1].Start;
                int pad=Math.Min(h/2,Math.Min(word.Start-left,right-word.End)/2);
                if (pad<2) return null;
                tabs[i]=new Rectangle(strip.Left+word.Start-pad,strip.Top,word.Length+2*pad,h);
            }
            return tabs;
        }

        // 识别与撤回都重找页签。页签数异常时保留整行，与原先的三个词框必然不一致。
        internal static Rectangle[] ShopWords(Bitmap image,Rectangle[] controls) {
            var top=controls[0];
            var pixels=new int[top.Width*top.Height];
            RegionReader.CopyPixels(image,top,pixels);
            var tabs=ShopTabs(top,pixels,top.Width,0);
            return tabs==null ? controls : tabs.Concat(controls.Skip(1)).ToArray();
        }

        static bool TabBackground(int[] pixels,int stride,Rectangle shop,Rectangle box) {
            var strip=TabStrip(shop);
            if (box.Top>strip.Top || box.Bottom<strip.Bottom || box.Height>strip.Height*5/3 ||
                box.Width>strip.Height*6 || !strip.IntersectsWith(box)) return false;
            var tabs=ShopTabs(strip,pixels,stride,strip.Top*stride+strip.Left);
            return tabs!=null && tabs.Count(t=>box.IntersectsWith(t))==1 && tabs.Any(t=>box.Contains(t));
        }

        // 快速撤回覆盖页签之间的空隙，商品、价格、说明和搜索内容不参与比较。
        internal static Rectangle[] ShopControls(Rectangle r) {
            return new[]{TabStrip(r),ShopArea(r,26,721,92,31),
                ShopArea(r,138,721,92,31),ShopArea(r,775,445,180,32)};
        }

        // 仅筛选可能的店面。必须另行核对所有操作的文字与位置。
        static bool ShopMarks(int[] p, int stride, Rectangle r) {
            if (!ShopShape(r.Size)) return false;
            foreach (var patch in new[] { TabStrip(r), ShopArea(r,26,721,92,31),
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
            var areas=PanelLocator.ShopWords(image,PanelLocator.ShopControls(r));
            if (areas.Length!=6) return new Frame();
            var labels=new string[6];
            using (var strip=new Bitmap(1260,216)) {
                using (var g=Graphics.FromImage(strip)) {
                    g.Clear(image.GetPixel(0,0));
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    for (int i=0;i<areas.Length;i++) {
                        int w=i<3 ? 74*areas[i].Width/areas[i].Height : i==3 || i==4 ? 184 : 360;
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