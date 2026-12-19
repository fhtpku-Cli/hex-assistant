using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace HexAssistant {
    public static partial class PanelLocator {
        // 16.24 公开元素的设计尺寸。以每张完整卡框换算比例，不假定固定屏宽或绝对坐标。
        static bool Collect(List<Rectangle> shapes, Rectangle r, Size canvas) {
            if (!IsCard(r, canvas) && !IsControl(r,canvas.Height)) return false;
            if (shapes.Count < 12 && !shapes.Any(a => Math.Abs(a.Left-r.Left)<=3 && Math.Abs(a.Top-r.Top)<=3 &&
                Math.Abs(a.Right-r.Right)<=3 && Math.Abs(a.Bottom-r.Bottom)<=3)) shapes.Add(r);
            return true;
        }

        // KIWI 的独立开关使用画布底部中心锚点，图标居中。允许缩放取整，不识别开关状态。
        internal static Rectangle ToggleBounds(Size size) {
            double unit=size.Height/1200.0;
            return new Rectangle(size.Width/2-(int)Math.Round(122*unit),(int)Math.Round(911*unit),
                (int)Math.Round(247*unit),(int)Math.Round(89*unit));
        }

        // 仅把靠近设计位置、边界和图标范围均吻合的单一小图案排除在已选文字之外。
        static bool ToggleIcon(int[] pixels, Size size, Rectangle box) {
            var target=ToggleBounds(size);
            if (Math.Abs(box.Left-target.Left)>2 || Math.Abs(box.Top-target.Top)>2 ||
                Math.Abs(box.Right-target.Right)>2 || Math.Abs(box.Bottom-target.Bottom)>2) return false;
            var center=new Point(box.Left+box.Width/2,box.Top+box.Height/2);
            int half=(int)Math.Ceiling(size.Height*14.0/1200)+3;
            int minX=box.Right, minY=box.Bottom, maxX=0, maxY=0;
            for (int y=box.Top+2;y<box.Bottom-2;y++) for (int x=box.Left+2;x<box.Right-2;x++) {
                int at=y*size.Width+x;
                if (!Ink(pixels[at],pixels[at-1]) && !Ink(pixels[at],pixels[at-size.Width])) continue;
                if (Math.Abs(x-center.X)>half || Math.Abs(y-center.Y)>half) return false;
                minX=Math.Min(minX,x); minY=Math.Min(minY,y); maxX=Math.Max(maxX,x); maxY=Math.Max(maxY,y);
            }
            return maxX-minX>=box.Height/5 && maxY-minY>=box.Height/5;
        }

        static bool IsCard(Rectangle r, Size canvas) {
            return r.Height >= canvas.Height * .30 && r.Height <= canvas.Height * .82 &&
                r.Width >= 128 && Math.Abs(r.Width - 364.0 * r.Height / 586) <= 4;
        }

        // 已定位卡片附近的灰色渐变可能只有一侧和背景接近。弱边只认连续同向的色差。
        internal static int ButtonContrast(int a, int b) {
            int r=((a>>16)&255)-((b>>16)&255), g=((a>>8)&255)-((b>>8)&255), blue=(a&255)-(b&255);
            int peak=Math.Abs(r)>Math.Abs(g) ? r : g;
            if (Math.Abs(blue)>Math.Abs(peak)) peak=blue;
            return Math.Abs(peak)>=18 ? Math.Sign(peak) : 0;
        }

        // 全图长边搜索会略过短按钮。已有完整卡框后只检查预期位置附近的四条边。
        static int? Edge(int[] p, int start, int step, int across, int length, int slack, bool end=false) {
            int? found = null;
            bool rim=false;
            for (int d=-slack; d<=slack; d++) {
                int count=0, direction=0, at=start+d*across;
                for (int j=0; j<length; j++,at+=step) {
                    if (Ink(p[at],p[at-across])) count++;
                    direction+=ButtonContrast(p[at],p[at-across]);
                }
                if (Math.Max(count,Math.Abs(direction)) < length*.86) continue;
                if (!found.HasValue) { found=d; continue; }
                // 单像素暗描边产生两条相邻边，须跨过描边仍能看见内外差异。
                if (rim || d!=found.Value+1) return null;
                rim=true;
                int bridge=0;
                for (int j=0,k=start+d*across; j<length; j++,k+=step)
                    bridge+=ButtonContrast(p[k],p[k-2*across]);
                if (Math.Abs(bridge)<length*.86) return null;
                if (end) found=d;
            }
            return found;
        }

        static Rectangle ControlEdges(int[] p, Size size, Rectangle near, int canvasHeight) {
            int w=size.Width, x=near.Left, y=near.Top;
            if (x<=3 || y<=3 || near.Right+6>=w || near.Bottom+6>=size.Height || near.Height<16)
                return Rectangle.Empty;
            var l=Edge(p,(y+4)*w+x,w,1,near.Height-8,3);
            var t=Edge(p,y*w+x+4,1,w,near.Width-8,3);
            if (!l.HasValue || !t.HasValue) return Rectangle.Empty;
            x+=l.Value; y+=t.Value;
            var r=Edge(p,(y+4)*w+x+near.Width,w,1,near.Height-8,3,true);
            var b=Edge(p,(y+near.Height)*w+x+4,1,w,near.Width-8,3,true);
            if (!r.HasValue || !b.HasValue) return Rectangle.Empty;
            var box = new Rectangle(x,y,near.Width+r.Value,near.Height+b.Value);
            return IsControl(box,canvasHeight) ? box : Rectangle.Empty;
        }

        // 双像素亮描边会产生两个相邻梯度。只把两侧都比背景亮的连续细线作为一个边缘。
        static int? RimEdge(int[] p, int start, int step, int inward, int length) {
            int? found=null;
            for (int d=-3;d<=3;d++) {
                int count=0;
                for (int j=0,at=start+d*inward;j<length;j++,at+=step) {
                    int outside=(p[at-inward]>>16)&255, inside=(p[at+2*inward]>>16)&255;
                    if (((p[at]>>16)&255)>outside+32 && ((p[at+inward]>>16)&255)>inside+32) count++;
                }
                if (count<length*.86) continue;
                if (found.HasValue) return null;
                found=d;
            }
            return found;
        }

        static Rectangle RoundedControl(int[] pixels, Size size, Rectangle r, int canvasHeight) {
            int w=size.Width, dx=r.Width/4, dy=r.Height/4;
            if (r.Left<5 || r.Top<5 || r.Right+5>w || r.Bottom+5>size.Height || r.Height<16) return Rectangle.Empty;
            var l=RimEdge(pixels,(r.Top+dy)*w+r.Left,w,1,r.Height-2*dy);
            var t=RimEdge(pixels,r.Top*w+r.Left+dx,1,w,r.Width-2*dx);
            var b=RimEdge(pixels,(r.Bottom-1)*w+r.Left+dx,1,-w,r.Width-2*dx);
            var right=RimEdge(pixels,(r.Top+dy)*w+r.Right-1,w,-1,r.Height-2*dy);
            if (!l.HasValue || !t.HasValue || !right.HasValue || !b.HasValue) return Rectangle.Empty;
            var box=Rectangle.FromLTRB(r.Left+l.Value,r.Top+t.Value,r.Right-right.Value,r.Bottom-b.Value);
            return IsControl(box,canvasHeight) ? box : Rectangle.Empty;
        }

        // 纯色框可能和背景只差几个色阶。仅在四边同色且框外逐点不同，
        // 周围没有额外强边时保留这类已定位按钮。渐变和描边仍走各自的规则。
        static bool SolidButton(int[] p, Size size, Rectangle r) {
            int w=size.Width;
            if (r.Left<1 || r.Top<1 || r.Right>=w || r.Bottom>=size.Height) return false;
            int fill=p[r.Top*w+r.Left];
            for (int side=0;side<4;side++) {
                int step=side<2 ? 1 : w, outward=side<2 ? w : 1;
                if (side%2==0) outward=-outward;
                int start=(side==1 ? r.Bottom-1 : r.Top)*w+(side==3 ? r.Right-1 : r.Left);
                int length=side<2 ? r.Width : r.Height;
                for (int i=0; i<length; i++) {
                    int at=start+i*step;
                    if (p[at]!=fill || p[at+outward]==fill) return false;
                }
                int space=side==0 ? r.Top : side==1 ? size.Height-r.Bottom : side==2 ? r.Left : w-r.Right;
                for (int d=1;d<=3 && d<space;d++) {
                    int marks=0;
                    for (int i=4;i<length-4;i++) {
                        int at=start+i*step+d*outward;
                        if (Ink(p[at],p[at+outward])) marks++;
                    }
                    if (marks >= (length-8)*.86) return false;
                }
            }
            return true;
        }

        static bool ConfirmButton(int[] pixels, Size size, Rectangle button, int canvasHeight) {
            if (HollowButton(pixels,size.Width,button)) return false;
            if (SolidButton(pixels,size,button)) return true;
            var found=ControlEdges(pixels,size,button,canvasHeight);
            if (found.IsEmpty) found=RoundedControl(pixels,size,button,canvasHeight);
            return found==button;
        }

        // 高频撤回只复核原位置的按钮和邻近边缘，不扫描画布，也不解释图案。
        internal static bool SameButton(Bitmap image, Rectangle button) {
            if (image==null || !IsControl(button,image.Height)) return false;
            // 近边可偏三像素，远边还要再搜索三像素，并检查其外侧。
            Rectangle area=Rectangle.Inflate(button,7,7);
            area.Intersect(new Rectangle(Point.Empty,image.Size));
            var pixels=new int[area.Width*area.Height];
            var data=image.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                for (int y=0; y<area.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),pixels,y*area.Width,area.Width);
            } finally { image.UnlockBits(data); }
            button.Offset(-area.Left,-area.Top);
            return ConfirmButton(pixels,area.Size,button,image.Height);
        }

        static bool IsControl(Rectangle r, int canvasHeight) {
            return r.Height >= 16 && r.Height <= canvasHeight / 10 &&
                Math.Abs(r.Width - 78.0 * r.Height / 48) <= 3;
        }

        // 全局找框可能把描边本身当成按钮。若内侧和框外完全相同，只有轮廓。
        static bool HollowButton(int[] pixels, int width, Rectangle r) {
            if (r.Left < 1 || r.Right >= width) return false;
            for (int j=1;j<=5;j++) {
                int at=(r.Top+j*r.Height/6)*width;
                if (pixels[at+r.Left+3]!=pixels[at+r.Left-1] || pixels[at+r.Right-4]!=pixels[at+r.Right])
                    return false;
            }
            return true;
        }

        static bool Detached(int[] pixels, List<Rectangle> shapes, Size canvas, Rectangle history, Rectangle proof,
            out Rectangle[] slots, out Rectangle[] controls) {
            controls = null;
            slots = null;
            var cards = shapes.Where(r => IsCard(r, canvas)).OrderBy(r => r.X).ToArray();
            int n = cards.Length;
            if ((n != 3 && n != 4) || shapes.Count > n * 2) return false;
            var buttons = new Rectangle[n];
            int accounted = n;
            var a = cards[0];
            if (Math.Abs(a.Left + cards[n-1].Right - canvas.Width) > a.Width / 5) return false;
            int pitch = cards[1].Left - a.Left;
            if (pitch < a.Width || pitch > a.Width * 1.5) return false;
            for (int i = 0; i < n; i++) {
                Rectangle c = cards[i];
                if (Math.Abs(c.Top-a.Top)>3 || Math.Abs(c.Height-a.Height)>3 || Math.Abs(c.Width-a.Width)>3 ||
                    Math.Abs(c.Left-a.Left-pitch*i)>5 || (i>0 && c.Left < cards[i-1].Right)) return false;
                var control = Relative(c,147,611,78,48);
                var exact = shapes.Where(r => Math.Abs(r.Top-control.Top)<=3 && Math.Abs(r.Left-control.Left)<=3 &&
                    Math.Abs(r.Width-control.Width)<=3 && Math.Abs(r.Height-control.Height)<=3).ToArray();
                if (exact.Length > 1) return false;
                accounted += exact.Length;
                var button = exact.Length==1 ? exact[0] : ControlEdges(pixels,canvas,control,canvas.Height);
                if (button.IsEmpty) button=RoundedControl(pixels,canvas,control,canvas.Height);
                if (button.IsEmpty || !ConfirmButton(pixels,canvas,button,canvas.Height)) return false;
                // 按钮两侧可以容纳上移的已选栏。卡片或按钮本体被挡住仍拒绝。
                if (c.IntersectsWith(history) || button.IntersectsWith(history) ||
                    (!proof.IsEmpty && (c.IntersectsWith(proof) || button.IntersectsWith(proof)))) return false;
                buttons[i]=button;
            }
            if (accounted!=shapes.Count) return false;
            controls = buttons;
            slots = cards;
            return true;
        }

        // 兼容标题上移。范围止于下方标签之前，忙时撤回必须使用同一范围。
        internal static Rectangle TitleBand(Rectangle c) {
            return Relative(c,38,210,288,84);
        }

        internal static Rectangle Relative(Rectangle c, int x, int y, int w, int h) {
            return new Rectangle(c.X+(x*c.Width+182)/364, c.Y+(y*c.Height+293)/586,
                (w*c.Width+182)/364, (h*c.Height+293)/586);
        }
    }

    public sealed partial class RegionReader {
        // 3840×2160 的自绘卡名为 48px。独立卡框按高度推算字体，只构造对应字号的整词表。
        const int MaxTitleFont = 48;
        static readonly Lazy<TitleLookup>[] CenteredFonts = Enumerable.Range(MinFont,MaxTitleFont-MinFont+1)
            .Select(px=>TitleTables.Match("center",px,names=>RenderWords(px,true,names))).ToArray();

        // 普通抗锯齿的红、绿笔画覆盖率接近。ClearType 在字的两侧会分别偏红和偏绿。
        // 扣除每行底色并按各自峰值归一，避免把金字本身的色差当成分色边缘。
        static bool HasFringes(int[] pixels, int width) {
            int red=0, green=0;
            foreach (int p in pixels) {
                red=Math.Max(red,(p>>16)&255);
                green=Math.Max(green,(p>>8)&255);
            }
            int warm=0, cold=0;
            for (int row=0;row<pixels.Length;row+=width) {
                int a=pixels[row], b=pixels[row+width-1];
                int r=(a>>16)&255, g=(a>>8)&255;
                int dr=((b>>16)&255)-r, dg=((b>>8)&255)-g;
                for (int x=1;x<width-1;x++) {
                    int p=pixels[row+x];
                    int rp=r+dr*x/(width-1), gp=g+dg*x/(width-1);
                    if (red-rp<90 || green-gp<60) continue;
                    int diff=(((p>>16)&255)-rp)*255/(red-rp)-(((p>>8)&255)-gp)*255/(green-gp);
                    if (diff>=32) warm++;
                    if (diff<=-32) cold++;
                    if (warm>=4 && cold>=4) return true;
                }
            }
            return false;
        }

        // 深色渐变上以每行两端估计底色，用最亮红通道估计金色或白色字心。
        // 同时比较实心与半亮笔画。GDI+ 灰阶字体的两条分界分别在 107 到 122、174 到 195 之间。
        static string TitleShape(Size size, int[] pixels, bool reference, out Rectangle box, bool clearType, int gray=-1) {
            box=Rectangle.Empty;
            int w=size.Width, h=size.Height;
            // 部分小字的笔画没有全亮点。补读时，参考字也用自身峰值归一。
            if (gray>=0) reference=false;
            if (!reference) {
                int peak=0;
                for (int i=0;i<pixels.Length;i++) {
                    pixels[i]=(pixels[i]>>16)&255;
                    peak=Math.Max(peak,pixels[i]);
                }
                for (int y=0;y<h;y++) {
                    int row=y*w, a=pixels[row], b=pixels[row+w-1];
                    if (peak-Math.Max(a,b)<90) return null;
                    for (int x=0;x<w;x++) {
                        int paper=a+(b-a)*x/(w-1);
                        pixels[row+x]=(pixels[row+x]-paper)*255/(peak-paper);
                    }
                }
            }
            int left=w, right=-1, top=h, bottom=-1;
            // ClearType 分色渲染时，输入和参考均取红通道。深底归一后相邻两档
            // 大约落在 72 与 90、156 与 174 之间。灰阶抗锯齿保留原来的分档。
            int solid=clearType ? 166 : 184, edge=clearType ? 84 : 114;
            // 第一档避开深底纹理，后两档保留细小字形的淡笔画。每档都要独立匹配完整名称。
            if (gray==0) { solid=179; edge=114; }
            if (gray==1) { solid=110; edge=49; }
            if (gray==2) { solid=114; edge=55; }
            for (int i=0;i<pixels.Length;i++) {
                int intensity=reference ? (pixels[i]>>16)&255 : pixels[i];
                pixels[i]=intensity>=solid ? 2 : intensity>=edge ? 1 : 0;
                if (pixels[i]==0) continue;
                int x=i%w, y=i/w;
                left=Math.Min(x,left); right=Math.Max(x,right);
                top=Math.Min(y,top); bottom=y;
            }
            if (right<0) return null;
            box=Rectangle.FromLTRB(left,top,right+1,bottom+1);
            var bits=new char[2+(box.Width*box.Height+7)/8];
            bits[0]=(char)box.Width; bits[1]=(char)box.Height;
            int n=0;
            for (int y=top;y<=bottom;y++) for (int x=left;x<=right;x++,n++)
                bits[2+n/8]|=(char)(pixels[y*w+x]<<((n%8)*2));
            return new string(bits);
        }

        static Dictionary<string,string> ContrastWords(int px, bool half, IEnumerable<string> words,
            TextRenderingHint hint=TextRenderingHint.AntiAliasGridFit, Dictionary<string,string> map=null, int boxOffset=0, int gray=-1, ISet<string> selected=null) {
            if (map==null) map=new Dictionary<string,string>();
            // 分组宽度始终来自完整目录，避免筛选改变矩形居中的半像素取整。
            foreach (var group in words.GroupBy(s=>s.Length<=5).Where(g=>selected==null || g.Any(selected.Contains)))
            // 小字的矩形居中按设计框 288×33、字号 16 还原。宽度多留一列供偏移 -1、-2。
            using (var sheet=new Bitmap(gray>=0 && boxOffset!=0 ? 18*px+1 : (group.Max(s=>s.Length)+2)*px,
                gray>=0 && hint==TextRenderingHint.AntiAlias ? (int)Math.Round(px*33.0/16) : (px*3+1)/2))
            using (var format=new StringFormat { Alignment=StringAlignment.Center })
            using (var g=Graphics.FromImage(sheet)) {
                g.TextRenderingHint=hint;
                if (half) g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                // 改变文字框的居中位置，覆盖黑体及混排词的分色笔画差异。
                var bounds=new RectangleF(0,0,sheet.Width+boxOffset,sheet.Height);
                if (boxOffset!=0) {
                    format.LineAlignment=StringAlignment.Center;
                    format.FormatFlags=StringFormatFlags.NoClip|StringFormatFlags.NoWrap;
                }
                // 参考字形用同一画布和缓冲区，避免高分辨率下反复分配大块内存。
                var candidates=selected==null ? group.ToArray() : group.Where(selected.Contains).ToArray();
                var pixels=new int[sheet.Width*sheet.Height];
                foreach (string family in new[]{"Microsoft YaHei","DengXian","SimHei"})
                foreach (var style in family=="Microsoft YaHei" ? new[]{FontStyle.Regular,FontStyle.Bold} : new[]{FontStyle.Regular}) {
                    using (var font=new Font(family,px,style,GraphicsUnit.Pixel)) {
                        foreach (string name in candidates) {
                            // 微软雅黑和等线纯汉字已由中心点覆盖，额外排版只用于含标点或混排的词。
                            if (gray<0 && boxOffset!=0 && family!="SimHei" && name.All(c=>c>=0x4e00 && c<=0x9fff)) continue;
                            g.Clear(Color.Black);
                            if (boxOffset!=0) g.DrawString(name,font,Brushes.White,bounds,format);
                            else g.DrawString(name,font,Brushes.White,sheet.Width/2,0,format);
                            Rectangle box;
                            CopyPixels(sheet,new Rectangle(Point.Empty,sheet.Size),pixels);
                            string key=TitleShape(sheet.Size,pixels,true,out box,hint==TextRenderingHint.ClearTypeGridFit,gray), existing;
                            if (key==null) continue;
                            map[key]=map.TryGetValue(key,out existing) && existing!=name ? null : name;
                        }
                    }
                }
            }
            return map;
        }

        // 以像素中心或边界为原点会改变笔画。各字号只在首次需要时载入。
        static readonly Lazy<TitleLookup>[][] ContrastFonts=new[]{false,true}.Select(half=>
            Enumerable.Range(MinContrastFont,MaxTitleFont-MinContrastFont+1)
            .Select(px=>TitleTables.Match(half ? "half" : "normal",px,names=>ContrastWords(px,half,GameData.Augments.Keys,selected:names))).ToArray()).ToArray();

        // 720p 窄卡下，按 16 个设计单位缩放后可能只有 9px。
        const int MinContrastFont = 9, MinLabelFont = 7;

        // 中心点未命中时再补矩形排版。只改留白，不变更字号或拉伸字形。
        static readonly Lazy<TitleLookup>[][] SubpixelFonts=new[]{0,-1,-2,-3}.SelectMany(offset=>
            new[]{true,false}.Select(half=>Enumerable.Range(MinContrastFont,MaxTitleFont-MinContrastFont+1)
                .Select(px=>TitleTables.Match((half ? "rgbH" : "rgb")+(-offset),px,names=>ContrastWords(px,half,GameData.Augments.Keys,
                    TextRenderingHint.ClearTypeGridFit,null,offset,selected:names))).ToArray())).ToArray();

        // 小字的整词轮廓还会受抗锯齿影响。常用方式没有命中时才生成额外参考。
        // 合并时把不同名字产生的同形键记为空，不能按字体或词表顺序二选一。
        const int SmallTitleMax = 14;
        static Dictionary<string,string> SmallWords(int size) {
            var map=new Dictionary<string,string>();
            foreach (var mode in new[]{TextRenderingHint.SingleBitPerPixelGridFit,TextRenderingHint.AntiAlias})
            foreach (bool half in new[]{false,true})
                ContrastWords(size,half,GameData.Augments.Keys,mode,map);
            return map;
        }

        static readonly Lazy<Dictionary<string,string>>[] SmallFonts=Enumerable.Range(MinContrastFont,SmallTitleMax-MinContrastFont+1)
            .Select(px=>TitleTables.Create("small",px,()=>SmallWords(px))).ToArray();

        // 灰阶小字按需生成。中心点、奇偶宽矩形都按完整笔画核对。
        static Dictionary<string,string> GrayWords(int size,int gray) {
            var map=new Dictionary<string,string>();
            foreach (var mode in new[]{TextRenderingHint.AntiAliasGridFit,TextRenderingHint.AntiAlias}) {
                foreach (bool half in new[]{false,true})
                    ContrastWords(size,half,GameData.Augments.Keys,mode,map,0,gray);
                foreach (int offset in new[]{-1,-2})
                foreach (bool half in new[]{true,false})
                    ContrastWords(size,half,GameData.Augments.Keys,mode,map,offset,gray);
            }
            return map;
        }

        static readonly Lazy<Dictionary<string,string>>[][] GrayFonts=Enumerable.Range(0,3).Select(gray=>
            Enumerable.Range(MinContrastFont,SmallTitleMax-MinContrastFont+1)
                .Select(px=>TitleTables.Create("gray"+gray,px,()=>GrayWords(px,gray))).ToArray()).ToArray();

        // 卡框和字号各自取整。例如 900 高时卡框为 440，22 号字可能落在 16 或 17 像素。
        // 只试三个设计字号对应的上下整数。按字宽安排顺序，不缩放笔画或拼接近似名称。
        static string MatchTitle(string key, Rectangle box, int cardHeight, bool clearType, int gray=-1) {
            var sizes=new List<int>(6);
            foreach (int design in new[]{24,22,16}) {
                int scaled=design*cardHeight;
                int nearest=(scaled+293)/586;
                sizes.Add(nearest);
                if (scaled%586!=0) sizes.Add(nearest+(nearest*586<scaled ? 1 : -1));
            }
            // 优先试接近整数字宽的字号，给两端留白约十分之一字宽。笔画高过字号时降低优先级。
            // 打平时先试常用的 22 号设计值。这里只改变加载次序，仍要核对完整字形。
            foreach (int size in sizes.Distinct().Where(s=>s>=MinContrastFont && s<=MaxTitleFont && box.Height<=s+2)
                .OrderBy(s=>Math.Abs(box.Width+Math.Round(s*.10)-Math.Round((double)box.Width/s)*s)+2*Math.Max(0,box.Height-s))
                .ThenBy(s=>Math.Abs(22*cardHeight-586*s))) {
                string word;
                if (gray>=0) {
                    if (size<=SmallTitleMax && GrayFonts[gray][size-MinContrastFont].Value.TryGetValue(key,out word)) return word;
                    continue;
                }
                if (clearType) {
                    foreach (var fonts in SubpixelFonts)
                        if (fonts[size-MinContrastFont].Value.TryGetValue(key,out word)) return word;
                    continue;
                }
                foreach (var fonts in ContrastFonts.Reverse()) {
                    if (fonts[size-MinContrastFont].Value.TryGetValue(key,out word)) return word;
                }
                if (size<=SmallTitleMax && SmallFonts[size-MinContrastFont].Value.TryGetValue(key,out word)) return word;
            }
            return null;
        }

        // 单独卡名可能因全角冒号、空格或中英文混排被切成数段。
        // 对整个标题的所有笔画一次匹配，不删除标点，也不拼接已知词的子串。
        static Label WholeTitle(Bitmap area, int cardHeight) {
            int px=(24*cardHeight+293)/586;
            if (px < MinFont || px > MaxTitleFont) return null;
            var ink = Ink(area);
            var parts = Phrases(ink).ToArray();
            if (parts.Length == 0) return null;
            Rectangle box = parts.Aggregate(Rectangle.Union);
            string word=null;
            if (box.Width==area.Width || box.Height==area.Height ||
                !CenteredFonts[px-MinFont].Value.TryGetValue(Shape(ink,box),out word)) {
                var pixels=new int[area.Width*area.Height];
                CopyPixels(area,new Rectangle(Point.Empty,area.Size),pixels);
                bool clearType=HasFringes(pixels,area.Width);
                string key=TitleShape(area.Size,pixels,false,out box,clearType);
                // 窄标题先试设计字号，避免在第一次显示前遍历全部较大字号。
                int narrow=(16*cardHeight+293)/586;
                if (key!=null && IsolatedWord(area,box)) {
                    if (!clearType && narrow>=MinContrastFont && narrow<=SmallTitleMax && box.Height<=narrow+1) {
                        Rectangle firstBox;
                        CopyPixels(area,new Rectangle(Point.Empty,area.Size),pixels);
                        string first=TitleShape(area.Size,pixels,false,out firstBox,false,0);
                        if (first!=null && IsolatedWord(area,firstBox) && GrayFonts[0][narrow-MinContrastFont].Value.TryGetValue(first,out word) && word!=null)
                            box=firstBox;
                    }
                    if (word==null) word=MatchTitle(key,box,cardHeight,clearType);
                }
                if (!clearType && 16*cardHeight<586*(SmallTitleMax+1)) {
                    for (int pass=0;pass<GrayFonts.Length && word==null;pass++) {
                        CopyPixels(area,new Rectangle(Point.Empty,area.Size),pixels);
                        key=TitleShape(area.Size,pixels,false,out box,false,pass);
                        if (key!=null && IsolatedWord(area,box)) word=MatchTitle(key,box,cardHeight,false,pass);
                    }
                }
            }
            if (word == null || !GameData.Augments.ContainsKey(word)) return null;
            return new Label { Text=word, Box=box };
        }

        // 系统识别器可能略过较暗的尾字。输出框之外还有明显笔画时改用整行核对。
        static bool IsolatedWord(Bitmap image, Rectangle word) {
            int w=image.Width, h=image.Height;
            var pixels=new int[w*h];
            CopyPixels(image,new Rectangle(Point.Empty,image.Size),pixels);
            word.Inflate(2,2);
            for (int y=0;y<h;y++) for (int x=0;x<w;x++) {
                if (word.Contains(x,y)) continue;
                int at=y*w+x;
                if ((x>0 && PanelLocator.Ink(pixels[at],pixels[at-1])) ||
                    (y>0 && PanelLocator.Ink(pixels[at],pixels[at-w]))) return false;
            }
            return true;
        }

        // 缓慢渐变不表示文字移出了设计框。只在上沿确有局部对比时采用加高的标题区。
        static bool AboveTitle(Bitmap canvas, Rectangle band, int stop) {
            var top=Rectangle.FromLTRB(band.Left,band.Top,band.Right,stop);
            var pixels=new int[top.Width*top.Height];
            CopyPixels(canvas,top,pixels);
            for (int i=1;i<pixels.Length;i++)
                if ((i%top.Width!=0 && PanelLocator.Ink(pixels[i],pixels[i-1])) ||
                    (i>=top.Width && PanelLocator.Ink(pixels[i],pixels[i-top.Width]))) return true;
            return false;
        }

        // 独立于卡名的“全新！”可能紧贴上沿。只允许设计位置上精确匹配的完整短语。
        // 未识别的第二行仍需连同卡名一起核对，不直接抹去上方文字。
        static bool NewLabel(Bitmap canvas, Rectangle band, Rectangle normal, Rectangle card) {
            // 多核对一行分隔像素，防止小尺寸取整把标签末行恰好裁到边界。
            var head=Rectangle.FromLTRB(band.Left,band.Top,band.Right,normal.Top+1);
            using (var label=canvas.Clone(head,PixelFormat.Format32bppArgb)) {
                Rectangle box;
                var pixels=new int[head.Width*head.Height];
                CopyPixels(label,new Rectangle(Point.Empty,label.Size),pixels);
                bool clearType=HasFringes(pixels,head.Width);
                string key=TitleShape(label.Size,pixels,false,out box,clearType);
                int px=(18*card.Height+293)/586;
                int x=head.Left+box.Left+box.Width/2-card.Left;
                int y=head.Top+box.Top+box.Height/2-card.Top;
                if (key==null || px<MinLabelFont || px>MaxTitleFont || box.Top<1 || box.Bottom>=head.Height ||
                    Math.Abs(x-110*card.Width/364)>px/2+2 || Math.Abs(y-251*card.Height/586)>px/3+1 ||
                    !IsolatedWord(label,box)) return false;
                return (clearType ? SubpixelLabels : NewLabels)[px-MinLabelFont].Value.Contains(key);
            }
        }

        static readonly Lazy<HashSet<string>>[] NewLabels=Labels(TextRenderingHint.AntiAliasGridFit);
        static readonly Lazy<HashSet<string>>[] SubpixelLabels=Labels(TextRenderingHint.ClearTypeGridFit);

        static Lazy<HashSet<string>>[] Labels(TextRenderingHint hint) {
            return Enumerable.Range(MinLabelFont,MaxTitleFont-MinLabelFont+1)
                .Select(px=>new Lazy<HashSet<string>>(()=>new HashSet<string>(new[]{false,true}
                .SelectMany(half=>ContrastWords(px,half,new[]{"全新！"},hint).Keys)))).ToArray();
        }

        // 快速排除完全没有正文的过渡帧。完整正文至少占连续七行，横向跨度至少二十像素。
        // 达标只允许等待原识别，不能确认卡名。逐行复用两个缓冲区，不保留字形。
        internal static bool DetailPresent(Bitmap canvas, Rectangle card) {
            var area=DetailBand(card);
            int width=area.Width, first=0, left=width, right=0;
            if (width<20 || area.Height<7) return false;
            int[] prev=new int[width], row=new int[width];
            var data=canvas.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                Marshal.Copy(data.Scan0,prev,0,width);
                for (int y=1;y<area.Height;y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,width);
                    bool any=false;
                    for (int x=1;x<width;x++) {
                        if (!PanelLocator.Ink(row[x],row[x-1]) && !PanelLocator.Ink(row[x],prev[x])) continue;
                        any=true; left=Math.Min(left,x); right=Math.Max(right,x);
                    }
                    if (!any) { first=y; left=width; right=0; }
                    else if (y-first>=7 && right-left+1>=20) return true;
                    var swap=prev; prev=row; row=swap;
                }
                return false;
            } finally { canvas.UnlockBits(data); }
        }

        static Rectangle DetailBand(Rectangle card) { return PanelLocator.Relative(card,44,348,276,194); }

        // 正文只用来确认存在文字行。检测相邻像素边缘，缓慢变化的底色不能填满整行。
        static bool HasDetailLine(Bitmap area) {
            int w=area.Width, h=area.Height;
            var pixels=new int[w*h];
            CopyPixels(area,new Rectangle(Point.Empty,area.Size),pixels);
            var edges=new bool[w,h];
            for (int y=1;y<h;y++) for (int x=1;x<w;x++) {
                int i=y*w+x;
                edges[x,y]=PanelLocator.Ink(pixels[i],pixels[i-1]) || PanelLocator.Ink(pixels[i],pixels[i-w]);
            }
            return Phrases(edges).Any(r => r.Width>=20 && r.Height>=7 && r.Height<h/2);
        }

        internal Frame ReadSeparate(Bitmap canvas, Rectangle[] slots, Rectangle[] controls = null) {
            if (engine == null) return new Frame();
            var names = new List<string>();
            var anchors = new List<Rectangle>();
            foreach (Rectangle c in slots) {
                var title = PanelLocator.TitleBand(c);
                var details = DetailBand(c);
                using (var area = canvas.Clone(details,PixelFormat.Format32bppArgb)) {
                    if (!HasDetailLine(area)) return new Frame();
                }
                var normal = PanelLocator.Relative(c,38,261,288,33);
                bool raised = AboveTitle(canvas,title,normal.Top);
                bool labeled = raised && NewLabel(canvas,title,normal,c);
                using (var area = canvas.Clone(raised && !labeled ? title : normal,PixelFormat.Format32bppArgb)) {
                    // 上方可能还出现新卡标志。原框以外出现笔画时，必须完整匹配单个名称，
                    // 不允许文字引擎只返回某一行或把原框里残留的下半截当成标题。
                    var words = raised ? null : Recognize(area);
                    if (raised || words.Count != 1 || !GameData.Augments.ContainsKey(words[0].Text) ||
                        !IsolatedWord(area,words[0].Box)) {
                        var titleWord = WholeTitle(area,c.Height);
                        if (titleWord == null) return new Frame();
                        words = new List<Label> { titleWord };
                    }
                    if (words == null || words.Count != 1 || !GameData.Augments.ContainsKey(words[0].Text) ||
                        Math.Abs(words[0].X - area.Width / 2) > area.Width / 8 || names.Contains(words[0].Text)) return new Frame();
                    names.Add(words[0].Text);
                }
                // KIWI 仅核对按钮区域，不套用其他模式的次数位置或升阶标记。
                anchors.Add(Rectangle.Union(c,controls==null ? PanelLocator.Relative(c,147,611,78,48) : controls[anchors.Count]));
            }
            string tier = GameData.Augments[names[0]].Tier;
            return new Frame { Phase = Phase.Cards, Names = names.ToArray(), Anchors = anchors.ToArray(),
                ButtonTones = controls == null ? null : Array.ConvertAll(controls, r => ButtonTone(canvas,r)),
                Tier = names.All(n => GameData.Augments[n].Tier == tier) ? tier : "" };
        }
    }
}
