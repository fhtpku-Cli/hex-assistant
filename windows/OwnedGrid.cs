using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Linq;

namespace HexAssistant {
    // 内存中的已选小图标对照。调用方提供对应版本的完整参考集和明确空槽样式。
    // 仓库只用自绘测试图案，未提供游戏图标。不能将空白、漏读或未匹配的图标记作空槽。
    internal sealed class OwnedGrid {
        sealed class Symbol {
            internal string Name, Key;
            internal double[] Samples, Black, White;
        }
        readonly List<Symbol> symbols = new List<Symbol>();
        readonly Dictionary<string,List<Symbol>> states = new Dictionary<string,List<Symbol>>();
        readonly Symbol available;
        readonly bool layered;
        const int Side = 12;

        internal OwnedGrid(Func<string,Bitmap> reference, Func<string,bool,Bitmap> status = null, Func<Bitmap> available = null,
            Color? iconBackground = null) {
            layered=iconBackground.HasValue;
            if (iconBackground.HasValue && iconBackground.Value.A!=255) throw new ArgumentException("图案底色必须不透明");
            if (status!=null) foreach (var tier in GameData.Augments.Values.Select(a=>a.Tier).Distinct()) {
                var pair=new List<Symbol>();
                Add(pair,k=>status(tier,true),"picked",null);
                Add(pair,k=>status(tier,false),"other",null);
                if (pair.Any(p=>Match(p.Samples,pair)==null)) throw new ArgumentException("两种状态无法区分");
                states.Add(tier,pair);
            }
            Add(symbols,reference, "", "",layered);
            // 就绪是独立样式。和所有已选图案、空槽一起竞争，重名或过于相似时拒绝。
            if (available != null) {
                Add(symbols,k=>available(),null,null,layered);
                this.available = symbols[symbols.Count-1];
            }
            foreach (var group in GameData.Augments.Values.GroupBy(a => a.SmallIcon)) {
                if (String.IsNullOrEmpty(group.Key)) throw new ArgumentException("缺少小图标来源");
                // 同图多名仍加入比对，防止它被当成另一个相似图标。
                Add(symbols,reference,group.Key,group.Count()==1 ? group.First().Name : null,layered,iconBackground);
            }
        }

        static void Add(List<Symbol> symbols, Func<string,Bitmap> reference, string key, string name,
            bool average = false, Color? background = null) {
            using (var image = reference(key)) {
                if (image == null || image.Width != image.Height || image.Width < 24)
                    throw new ArgumentException("缺少完整参考图");
                var pixels = Reference(image,background,average);
                if (pixels==null) throw new ArgumentException("参考图没有可辨识内容");
                var icon=new Symbol { Name=name, Key=key, Samples=pixels };
                // 只有明确的透明留角才可使用格子底色。普通图、空格与选中标记不参与。
                if (background.HasValue && image.GetPixel(0,0).A==0 && image.GetPixel(image.Width-1,0).A==0 &&
                    image.GetPixel(0,image.Height-1).A==0 && image.GetPixel(image.Width-1,image.Height-1).A==0) {
                    icon.Black=Composite(image,Color.Black,true);
                    icon.White=Composite(image,Color.White,true);
                }
                symbols.Add(icon);
            }
        }

        // 透明层只允许来自已声明底色的小图案参考。输入画面缺像素时，不得用底色补齐。
        static double[] Reference(Bitmap image, Color? background, bool average) {
            var bounds=new Rectangle(Point.Empty,image.Size);
            if (!background.HasValue) {
                if (average) return Average(image,bounds);
                return Opaque(image,bounds) ? Read(image,bounds) : null;
            }
            return Composite(image,background.Value,false);
        }

        static double[] Composite(Bitmap image,Color background,bool raw) {
            // 每格最多 4×4 像素。先平滑缩小高分辨率参考，避免细线只在参考里可见。
            int side=Math.Min(Side*4,image.Width);
            using (var flat=new Bitmap(side,side)) {
                using (var g=Graphics.FromImage(flat)) {
                    g.Clear(background);
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image,0,0,side,side);
                }
                return Average(flat,new Rectangle(0,0,side,side),raw);
            }
        }

        // 放大整块面板时外侧两圈可能被插值成半透明。所有格子均在其内，外框仍由定位器核对。
        internal static bool CompletePanel(Bitmap image, Rectangle panel) {
            return Opaque(image,Rectangle.Inflate(panel,-2,-2));
        }

        // 12×12 的比对点会跨过整列缺口。逐行只检查透明度，不保留画面。
        internal static bool Opaque(Bitmap image, Rectangle bounds) {
            if (bounds.Width<=0 || bounds.Height<=0 || !new Rectangle(Point.Empty,image.Size).Contains(bounds)) return false;
            var data=image.LockBits(bounds,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                var row=new int[bounds.Width];
                for (int y=0;y<bounds.Height;y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                    foreach (int pixel in row) if ((pixel>>24)!=-1) return false;
                }
                return true;
            } finally { image.UnlockBits(data); }
        }

        // 比较相对亮度，允许同一图案在亮暗两种状态下出现。
        static double[] Read(Bitmap image, RectangleF cell) {
            double[] values = new double[Side*Side];
            for (int j=0; j<Side; j++) for (int i=0; i<Side; i++) {
                double total=0;
                // 采样点收在小格中部，减小缩图时相邻图案的插值污染。
                for (int x=3; x<=5; x+=2) for (int y=3; y<=5; y+=2) {
                    Color c=image.GetPixel((int)(cell.Left+(8*i+x)*cell.Width/(8*Side)),(int)(cell.Top+(8*j+y)*cell.Height/(8*Side)));
                    if (c.A != 255) return null;
                    total += .299*c.R + .587*c.G + .114*c.B;
                }
                values[j*Side+i] = total/4;
            }
            return Normalize(values);
        }

        // 多色图案缩小时，细线会偏离固定采样点。按格内像素覆盖面积求均值。
        static double[] Average(Bitmap image, Rectangle rect, bool raw=false) {
            if (!new Rectangle(Point.Empty,image.Size).Contains(rect)) return null;
            var light=new double[rect.Width*rect.Height];
            var data=image.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                var row=new int[rect.Width];
                for (int y=0;y<rect.Height;y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                    for (int x=0;x<row.Length;x++) {
                        int c=row[x];
                        if ((c>>24)!=-1) return null;
                        light[y*rect.Width+x]=.299*((c>>16)&255)+.587*((c>>8)&255)+.114*(c&255);
                    }
                }
            } finally { image.UnlockBits(data); }
            var values=new double[Side*Side];
            double w=rect.Width/(double)Side,h=rect.Height/(double)Side;
            for (int j=0;j<Side;j++) for (int i=0;i<Side;i++) {
                double left=i*w, top=j*h;
                double right=Math.Min(rect.Width,left+w), bottom=Math.Min(rect.Height,top+h);
                double sum=0;
                for (int y=(int)top;y<bottom;y++) {
                    double dy=Math.Min(y+1,bottom)-Math.Max(y,top);
                    for (int x=(int)left;x<right;x++)
                        sum+=light[y*rect.Width+x]*dy*(Math.Min(x+1,right)-Math.Max(x,left));
                }
                values[j*Side+i]=sum/(w*h);
            }
            return raw ? values : Normalize(values);
        }

        static double[] Normalize(double[] values) {
            double mean=values.Average();
            for (int i=0;i<values.Length;i++) values[i]-=mean;
            double norm=Math.Sqrt(values.Sum(v=>v*v));
            if (norm < Side*12) return null;
            for (int i=0;i<values.Length;i++) values[i]/=norm;
            return values;
        }

        static bool EdgePair(Bitmap image, Rectangle r, int y, out double light) {
            var c=image.GetPixel(r.Left,y);
            light=(.299*c.R+.587*c.G+.114*c.B)/255;
            return c.ToArgb()==image.GetPixel(r.Right-1,y).ToArgb();
        }

        // 四角同色才用纯色底。若两侧上、下留白同时呈线性变化，才按行估计底色。
        static double[] Background(Bitmap image, Rectangle r) {
            double top,bottom;
            if (image.GetPixel(r.Left,r.Top).ToArgb()==image.GetPixel(r.Left,r.Bottom-1).ToArgb() &&
                EdgePair(image,r,r.Top,out top) && EdgePair(image,r,r.Bottom-1,out bottom) &&
                EdgePair(image,r,r.Top+1,out bottom) && Math.Abs(bottom-top)<3.0/255)
                return Enumerable.Repeat(top,Side).ToArray();
            // 最外一行可能有渐变回卷。内侧两条边必须各提供两段一致的证据。
            if (r.Height<24 || !EdgePair(image,r,r.Top+1,out top) || !EdgePair(image,r,r.Bottom-2,out bottom) ||
                Math.Abs(bottom-top)<12.0/255) return null;
            double slope=(bottom-top)/(r.Height-3);
            for (int dy=2;dy<=r.Height/5;dy++) {
                double a,b;
                if (!EdgePair(image,r,r.Top+dy,out a) || !EdgePair(image,r,r.Bottom-1-dy,out b) ||
                    Math.Abs(a-top-slope*(dy-1))>1.5/255 || Math.Abs(b-bottom+slope*(dy-1))>1.5/255) return null;
            }
            var shades=new double[Side];
            for (int j=0;j<Side;j++) shades[j]=Math.Max(0,Math.Min(1,top+slope*((j+.5)*r.Height/Side-1.5)));
            return shades;
        }

        // 黑白底保留原亮度均值。按行插值后再去均值，才能保留渐变。
        static double OnBackground(Symbol icon, double[] values, double[] shades) {
            double dot=0,squares=0,total=0;
            for (int j=0,i=0;j<Side;j++) {
                double shade=shades[j];
                for (int x=0;x<Side;x++,i++) {
                    double v=icon.Black[i]*(1-shade)+icon.White[i]*shade;
                    dot+=v*values[i]; squares+=v*v; total+=v;
                }
            }
            squares-=total*total/values.Length;
            return squares<Side*Side*144 ? -1 : dot/Math.Sqrt(squares);
        }

        static Symbol Match(double[] values, List<Symbol> symbols, double[] shades=null) {
            if (values==null) return null;
            double best=-1, next=-1;
            Symbol match=null;
            foreach (var icon in symbols) {
                double score=0;
                for (int j=0;j<values.Length;++j) score+=values[j]*icon.Samples[j];
                if (shades!=null && icon.Black!=null) score=Math.Max(score,OnBackground(icon,values,shades));
                if (score>best) { next=best; best=score; match=icon; }
                else if (score>next) next=score;
            }
            return best >= .985 && best-next >= .05 ? match : null;
        }

        Symbol Recognize(Bitmap image, RectangleF cell) {
            if (!layered) return Match(Read(image,cell),symbols);
            var rect=new Rectangle((int)(cell.X+.5),(int)(cell.Y+.5),(int)(cell.Width+.5),(int)(cell.Height+.5));
            var values=Average(image,rect);
            if (values==null) return null;
            return Match(values,symbols,Background(image,rect));
        }

        internal static bool Possible(Rectangle box) {
            return box.Width>=114 && box.Width<=684 && Math.Abs(box.Height-box.Width*159.0/228)<=2;
        }

        // 状态参考须成对提供。参考样式和采样位置只用于自绘实验，不推断真实特效的像素。
        internal static Rectangle Marker(Rectangle card) { return PanelLocator.Relative(card,46,58,60,60); }
        internal bool HasStates { get { return states.Count != 0; } }
        internal int Selection(Bitmap image, Rectangle[] cards, Frame panel) {
            if (!HasStates || panel.Phase!=Phase.Cards || panel.Names.Length!=cards.Length) return -1;
            int index=-1, matches=0;
            for (int i=0; i<cards.Length; i++) {
                var zone=Marker(cards[i]);
                if (!Opaque(image,zone)) return -2;
                var symbol=Match(Read(image,zone),states[GameData.Augments[panel.Names[i]].Tier]);
                if (symbol==null) continue;
                matches++;
                if (symbol.Key=="picked") {
                    if (index>=0) return -2;
                    index=i;
                }
            }
            if (matches==0) return -1;
            return index>=0 && matches==cards.Length ? index : -2;
        }

        // 五格模型没有覆盖右下角。该处只允许逐行同色的纯底或平缓纵向渐变，或独立匹配的空槽。
        // 其它图形可能表示漏掉一项，不能靠前五格推断数量，也不能把它擅自算作第六项。
        internal bool ClearCorner(Bitmap image, Rectangle panel) {
            if (!Possible(panel) || !new Rectangle(Point.Empty,image.Size).Contains(panel)) return false;
            float sx=panel.Width/228f, sy=panel.Height/159f;
            var area = Rectangle.FromLTRB(panel.X+(int)(150*sx), panel.Y+(int)(78*sy),
                                          panel.X+(int)(216*sx), panel.Y+(int)(144*sy));
            if (ClearBackground(image,area)) return true;
            var tile = new RectangleF(panel.X+153*sx,panel.Y+81*sy,60*sx,60*sy);
            var symbol=Recognize(image,tile);
            return symbol!=null && symbol.Key=="";
        }

        // 底部中心锚定。默认和小地图换边时，背景左边缘在设计坐标 124 和 1213。
        static double CompactLeft(Rectangle box, Size client, double height) {
            int offset=box.Left>client.Width*.5 ? 413 : -676;
            return client.Width*.5+offset*(height/1200.0);
        }

        // 分辨率不变时，已选栏也可能单独缩放。用外框宽、高及离中心的距离
        // 交叉核对同一个比例。只有取整后能同时解释三个量的高度才进入图案匹配。
        static IEnumerable<double> CompactHeights(Rectangle box, Size client) {
            if (box.Bottom!=client.Height || !new Rectangle(Point.Empty,client).Contains(box)) yield break;
            double scale=client.Height/1200.0;
            if (Math.Abs(box.Width-228*scale)<=1 && Math.Abs(box.Height-159*scale)<=1) {
                if (Math.Abs(box.Left-CompactLeft(box,client,client.Height))<=1) {
                    yield return client.Height;
                    yield break;
                }
                // 原尺寸仅发生位置偏移时，仍按旧规则拒绝，不能借缩放解释。
                if (Math.Round(228*scale)==box.Width && Math.Round(159*scale)==box.Height) yield break;
            }
            double offset=box.Left>client.Width*.5 ? 413 : -676;
            double distance=box.Left-client.Width*.5;
            double estimate=distance*1200/offset;
            // 像素取整只留下很窄的范围。以四分之一像素步长核对，最多 12 个位置。
            int start=(int)Math.Ceiling(4*(estimate-600/Math.Abs(offset)));
            int end=(int)Math.Floor(4*(estimate+600/Math.Abs(offset)));
            for (int step=start;step<=end;step++) {
                double h=step*.25, s=h/1200.0;
                if (Math.Round(228*s)==box.Width && Math.Round(159*s)==box.Height &&
                    Math.Round(client.Width*.5+offset*s)==box.Left) yield return h;
            }
        }

        internal static bool ClearMargin(Bitmap image, Rectangle panel) {
            // 对比两行外围底色，连低对比度的额外图案也必须撤回。
            // 贴底外框的第一行是描边，不属于格位。
            return ClearBackground(image,new Rectangle(panel.Left,panel.Top+1,
                (int)(79*panel.Width/228.0),panel.Height-1));
        }

        // 四格中心来自 16:9 测量。改变宽高比时只平移，不横向拉伸。换边时整栏平移，格序不反转。
        static RectangleF CompactCell(int i, Rectangle box, Size client, double h) {
            int size=(int)Math.Round(h*.05);
            double width=h*16.0/9;
            if (Math.Abs(width-client.Width)<=1) width=client.Width;
            // 校验实际外框后，图案在框内的横向位置不随整栏一像素的取整差异而改变。
            double left=CompactLeft(box,client,h);
            double shift=(client.Width-width)*.5;
            if (box.Left>client.Width*.5) shift+=1089*h/1200.0;
            int x=(int)Math.Round(shift+width*(i%2==0 ? .23595 : .26795)-size*.5)-(int)Math.Round(left);
            int y=h==client.Height ? (int)Math.Round(h*(i<2 ? .9049 : .9618)-size*.5)-box.Y
                : (int)Math.Round(client.Height-h*(i<2 ? .0951 : .0382)-size*.5)-box.Y;
            return new RectangleF(x,y,size,size);
        }

        // 亮度变化小或透明时，图案采样也会失败。须单独核对每个像素和周围的留白。
        static bool ClearBackground(Bitmap image, Rectangle area) {
            var bits=image.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                int bg=Marshal.ReadInt32(bits.Scan0);
                if ((bg >> 24)!=-1) return false;
                var row=new int[area.Width];
                for (int y=0;y<area.Height;y++) {
                    Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,row.Length);
                    int current=row[0];
                    if ((current >> 24)!=-1 || Math.Abs((current&255)-(bg&255))>3 ||
                        Math.Abs(((current>>8)&255)-((bg>>8)&255))>3 ||
                        Math.Abs(((current>>16)&255)-((bg>>16)&255))>3) return false;
                    for (int i=1;i<row.Length;i++) if (row[i]!=current) return false;
                    bg=current;
                }
                return true;
            } finally { image.UnlockBits(bits); }
        }

        // 228×159 面板、60×60 图标、9 像素间隔来自 KIWI。五格起点和空槽外观仍为实验假设。
        internal Frame Decode(Bitmap panel, Frame text = null) {
            string[] ignored;
            bool pending;
            var history = Decode(panel,text,out ignored,out pending);
            // 没有同帧候选证据时，不能把待选格解释为空位。
            return pending ? null : history;
        }

        // 能确认图案组、但不能独立确认名称时只保留键。文字冲突和空槽断开连键也不可用。
        internal Frame Decode(Bitmap panel, Frame text, out string[] keys, out bool pending) {
            bool compact;
            return Decode(panel,text,out keys,out pending,Rectangle.Empty,Size.Empty,out compact);
        }

        internal Frame Decode(Bitmap panel, Frame text, out string[] keys, out bool pending,
            Rectangle box, Size client, out bool compact) {
            compact=false;
            keys=null;
            pending=false;
            if (text!=null && (text.Phase!=Phase.Chosen || text.Names==null || text.Names.Length>5)) return null;
            if (panel==null || !Possible(new Rectangle(Point.Empty,panel.Size))) return null;
            if (!CompletePanel(panel,new Rectangle(Point.Empty,panel.Size))) return null;
            var names=new List<string>();
            var groups=new List<string>();
            bool ended=false;
            float sx=panel.Width/228f, sy=panel.Height/159f;
            Symbol[] row=null;
            if (!box.IsEmpty && box.Size==panel.Size) {
                RectangleF priorFirst=RectangleF.Empty, priorLast=RectangleF.Empty;
                foreach (double h in CompactHeights(box,client)) {
                    if (!compact && !ClearMargin(panel,new Rectangle(Point.Empty,panel.Size))) break;
                    compact=true;
                    var first=CompactCell(0,box,client,h);
                    var last=CompactCell(3,box,client,h);
                    if (first==priorFirst && last==priorLast) continue;
                    priorFirst=first; priorLast=last;
                    var sample=new Symbol[4];
                    for (int i=0;i<4;i++) {
                        sample[i]=Recognize(panel,CompactCell(i,box,client,h));
                        if (sample[i]==null) break;
                    }
                    // 不拼接不同尺度下的单格，也不用文字在相互矛盾的图案之间挑选。
                    if (sample[3]==null) continue;
                    if (row!=null && !row.SequenceEqual(sample)) return null;
                    row=sample;
                }
            }
            if (compact && row==null) return null;
            if (!compact && !ClearCorner(panel,new Rectangle(Point.Empty,panel.Size))) return null;
            // 面板按整数格边长换算时，整除后的外框可能损失不足一个像素。
            // 在宽高都能核对时，以原格距计算所有格位，避免末格累计偏移。
            int size=(int)Math.Round(60*sx);
            bool integral=layered && panel.Width==228*size/60 && panel.Height==159*size/60;
            for (int i=0; i<(compact ? 4 : 5); ++i) {
                int x=15+69*(i%3), y=12+69*(i/3);
                var cell=integral ? new RectangleF((x*size+30)/60,(y*size+30)/60,size,size)
                    : new RectangleF(x*sx,y*sy,60*sx,60*sy);
                var symbol=compact ? row[i] : Recognize(panel,cell);
                if (symbol==null) return null;
                if (symbol.Key=="") { ended=true; continue; }
                if (ended) return null;
                // 只允许紧跟已选名单的一格就绪。余下每一格仍须独立匹配空槽。
                if (symbol==available) { pending=true; ended=true; continue; }
                string name=symbol.Name;
                if (text!=null) {
                    if (i>=text.Names.Length) return null;
                    name=text.Names[i];
                    AugInfo info;
                    if (String.IsNullOrEmpty(name) || !GameData.Augments.TryGetValue(name,out info) ||
                        info.SmallIcon!=symbol.Key) return null;
                }
                if (name!=null && names.Contains(name)) return null;
                names.Add(name);
                groups.Add(symbol.Key);
            }
            if (text!=null && names.Count!=text.Names.Length) return null;
            keys=groups.ToArray();
            return names.Contains(null) ? null : new Frame { Phase=Phase.Chosen, Names=names.ToArray() };
        }
    }
}
