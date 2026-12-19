using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Reflection;
using System.Linq;
using System.Runtime.InteropServices;

namespace HexAssistant {
    public static class Simulator {
        static readonly string[] Names = { "吞噬灵魂", "火上浇油", "循环往复", "星界躯体", "黎明使者的坚决", "坦克引擎", "不动如山", "面包和黄油" };
        static readonly string[] Icons = { "soul", "fire", "cycle", "heart", "shield", "bolt", "armor", "tear" };
        static readonly string[] Effects = { "定身敌方英雄，永久叠生命", "普攻附加可叠加的灼烧", "获得技能急速", "大幅加血，降低自身输出",
            "跌至半血以下时持续回血", "参与击杀叠生命，阵亡掉层", "获得余震和冰川增幅", "提升 Q 技能急速" };
        static readonly int[] Hues = { 0x104454, 0x492b2c, 0x362f58, 0x412240, 0x292f60, 0x4d3825, 0x243f55, 0x142f5d };
        const int Gold = 0xe6bf77, Ice = 0x72dbd9, Paper = 0xfff1cf;

        // 只有本程序自绘的八张金卡使用此池。实际会话必须另有可刷证据。
        internal static Advice Recommend(Snapshot state) {
            if (!state.Ready) return new Advice();
            if (state.Phase == Phase.Shop) return ItemPlan.Shop(state);
            // 保留已见项供引擎判断重现的不确定性，不提前缩小池子。
            return OfferPlan.Cards(state,Names);
        }

        static Scene Shot(string caption, Phase phase, int picks, int left, int level, params int[] ids) {
            bool upgraded = level > 9;
            return new Scene { Caption = caption, Phase = phase, Remaining = left, Labels = Array.ConvertAll(ids, i => Names[i]),
                Player = new Player { Session = "ice-bridge", Champion = "芮尔", ExpectedPicks = picks, Level = level,
                    Gold = level < 9 ? 300 : upgraded ? 450 : 2500,
                    Items = level < 9 ? new[] { 1028 } : upgraded ? new[] { 3084, 6665 } : new[] { 3084, 1031 } } };
        }

        public static Scene[] Scenes() {
            return new[] {
                Shot("首轮选择", Phase.Cards, 0, 2, 3, 0, 1, 2),
                Shot("刷新中间一张", Phase.Cards, 0, 1, 3, 0, 3, 2),
                Shot("已选吞噬灵魂", Phase.Chosen, 1, -1, 3, 0),
                Shot("回到冰桥", Phase.Quiet, 1, -1, 5),
                Shot("第二轮选择", Phase.Cards, 1, 2, 9, 4, 6, 5),
                Shot("刷新右侧一张", Phase.Cards, 1, 1, 9, 4, 6, 7),
                Shot("已选面包和黄油", Phase.Chosen, 2, -1, 9, 0, 7),
                Shot("打开商店", Phase.Shop, 2, -1, 9),
                Shot("关闭商店", Phase.Quiet, 2, -1, 9),
                Shot("合成千变者贾修后再开店", Phase.Shop, 2, -1, 11),
                Shot("回到冰桥", Phase.Quiet, 2, -1, 11)
            };
        }

        static readonly Dictionary<string, Bitmap> Art = new Dictionary<string, Bitmap>();
        static void Icon(Graphics g, string key, Rectangle r) {
            lock (Art) {
                Bitmap image;
                if (!Art.TryGetValue(key, out image)) {
                    using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(key + ".png"))
                    using (var source = new Bitmap(stream)) Art[key] = image = new Bitmap(source);
                }
                g.DrawImage(image, r);
            }
        }

        static Color C(int rgb) { return Color.FromArgb(rgb | unchecked((int)0xff000000)); }
        static Rectangle Box(Rectangle r, double x, double y, double w, double h) {
            return new Rectangle(r.X + (int)(x*r.Width), r.Y + (int)(y*r.Height), Math.Max(1,(int)(w*r.Width)), Math.Max(1,(int)(h*r.Height)));
        }
        static Rectangle Square(int x, int y, int d) { return new Rectangle(x-d/2,y-d/2,d,d); }
        static void Text(Graphics g, string s, Rectangle r, int color, int height, bool bold = false) {
            int px = Math.Max(1, Math.Min(height, Math.Min((int)(r.Height * .73), (int)(r.Width / (s.Length + .4)))));
            using (var font = new Font("Microsoft YaHei", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(C(color)))
            using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(s, font, b, r, f);
        }

        static Point[] Cut(Rectangle r, int d) {
            int x=r.Left, y=r.Top, a=r.Right-1, b=r.Bottom-1;
            return new[] { new Point(x+d,y), new Point(a-d,y), new Point(a,y+d), new Point(a,b-d),
                new Point(a-d,b), new Point(x+d,b), new Point(x,b-d), new Point(x,y+d) };
        }
        static void Panel(Graphics g, Rectangle r, int edge, int hue, int cut) {
            using (var shadow = new SolidBrush(Color.FromArgb(90,0,6,14)))
                g.FillPolygon(shadow, Cut(new Rectangle(r.X+3,r.Y+6,r.Width,r.Height),cut));
            using (var fill = new LinearGradientBrush(r,C(hue),C(0x061421),90f))
                g.FillPolygon(fill, Cut(r,cut));
            int line = Math.Min(4,Math.Max(2, r.Height/150));
            using (var rim = new Pen(C(edge),line) { Alignment = PenAlignment.Inset }) {
                g.SmoothingMode = SmoothingMode.None;
                g.DrawPolygon(rim,Cut(r,cut));
                g.SmoothingMode = SmoothingMode.AntiAlias;
            }
            int inset = Math.Max(4,r.Height/55);
            using (var trim = new Pen(Color.FromArgb(80,C(edge))))
                g.DrawPolygon(trim,Cut(Rectangle.Inflate(r,-inset,-inset),Math.Max(1,cut-inset/2)));
        }

        static void Jewel(Graphics g, string icon, int x, int y, int d) {
            using (var ring = new Pen(Color.FromArgb(118,C(Gold)))) {
                g.FillEllipse(Brushes.MidnightBlue, Square(x,y,d));
                g.DrawEllipse(ring,Square(x,y,d));
                g.DrawPolygon(ring,Cut(Square(x,y,d),d/2));
                for(int j=0; j<48; j++) {
                    double angle = Math.PI*j/24, dx = Math.Cos(angle)*d, dy = Math.Sin(angle)*d, t = j%3==0 ? .57 : .54;
                    g.DrawLine(ring, (float)(x+.5*dx),(float)(y+.5*dy),(float)(x+t*dx),(float)(y+t*dy));
                }
            }
            Icon(g,icon,Square(x,y,d));
        }

        static void Card(Graphics g, Rectangle r, string name, int left, bool chosen) {
            int id = Array.IndexOf(Names,name), cx = r.X+r.Width/2, h = r.Height, w = r.Width;
            Panel(g,r,chosen ? Ice : Gold,id<0 ? 0x153345 : Hues[id],Math.Min(w,h)/16);
            Jewel(g,id<0 ? "shield" : Icons[id],cx,r.Y+h*28/100,Math.Min(w*49/100,h*38/100));
            // 长标题在窄窗时分档缩小，保持足够的空白和稳定的笔画栅格。
            int available = Math.Min((int)(w*.88/(name.Length+.4)),(int)(h*.16));
            int fontSize = available>=32 ? 32 : available>=22 ? 22 : 16;
            Text(g,name,Box(r,.06,.49,.88,.22),0xfff8e5,fontSize,true);
            Text(g,id<0 ? "" : Effects[id],Box(r,.065,.705,.87,.104),0xc2d7e1,h/20);
            using (var p = new Pen(Color.FromArgb(100,C(Gold)))) {
                foreach(int y in new[]{83,95}) g.DrawLine(p,cx-w/5,r.Y+y*h/100,cx+w/5,r.Y+y*h/100);
            }
            if(chosen) Text(g,"已获得",Box(r,.2,.835,.6,.11),Ice,h/20,true);
            else {
                Text(g,"刷新",Box(r,.3,.835,.21,.11),Gold,h/20);
                for(int k=0; k<2; k++) {
                    Rectangle dot = Square(r.X+w*(55+7*k)/100,r.Y+h*89/100,Math.Max(6,Math.Min(w,h)/26));
                    using(var b = new SolidBrush(C(k<left ? Ice : 0x30485b))) g.FillEllipse(b,dot);
                    using(var p = new Pen(C(0x87afbf))) g.DrawEllipse(p,dot);
                }
            }
        }

        static void Store(Graphics g, Rectangle r, Player player) {
            int w=r.Width, h=r.Height;
            Panel(g,r,0xc69b67,0x142e3d,2);
            Text(g,"装备商店",Box(r,.018,.01,.2,.11),Paper,h/18,true);
            Text(g,player.Gold + " 金币",Box(r,.74,.02,.23,.095),Gold,h/23);
            using(var rule = new Pen(C(0x395462))) {
                g.DrawLine(rule,r.X+6,r.Y+h/8,r.Right-6,r.Y+h/8);
                g.DrawLine(rule,r.X+w*62/100,r.Y+h/8,r.X+w*62/100,r.Bottom-6);
            }
            string[] groups = { "团战", "抗性", "基础" };
            int[] grid = { 3,4,1,7,5, 6,4,3,0,2, 7,6,2,5,1 };
            int d = Math.Min(w/11,h/6);
            for(int row=0; row<3; row++) {
                Text(g,groups[row],Box(r,.02,.15+row*.277,.09,.06),Gold,h/26);
                for(int col=0; col<5; col++) {
                    Rectangle tile = Square(r.X+w*(9+11*col)/100,r.Y+h*(31+row*28)/100,d);
                    using(var b = new SolidBrush(C(0x06111e))) g.FillRectangle(b,tile);
                    using(var p = new Pen(C(0x527485),2)) g.DrawRectangle(p,tile);
                    Icon(g,Icons[grid[row*5+col]],Rectangle.Inflate(tile,-3,-3));
                }
            }
            int medallion = Math.Min(w/5,h/3);
            Jewel(g,"armor",r.X+w*81/100,r.Y+h*42/100,medallion);
            Text(g,"当前装备",Box(r,.64,.65,.34,.1),Gold,h/20,true);
            Text(g,Equipment(player),Box(r,.635,.76,.35,.1),Paper,h/24);
        }

        static string Equipment(Player p) {
            return String.Join(" · ",Array.ConvertAll(p.Items,id => id==1028 ? "红水晶" : id==1031 ? "锁子甲" : id==3084 ? "心之钢" : id==6665 ? "千变者贾修" : "未知装备"));
        }

        public static Bitmap Draw(Scene scene, Size size, float scale) {
            var canvas = new Bitmap(Math.Max(1,size.Width),Math.Max(1,size.Height));
            try {
                using(var g = Graphics.FromImage(canvas)) {
                    Rectangle all = new Rectangle(Point.Empty,canvas.Size);
                    int w=all.Width, h=all.Height;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    Icon(g,"bridge",all);
                    using(var b = new SolidBrush(Color.FromArgb(scene.Phase==Phase.Quiet ? 52 : 105,1,11,28))) g.FillRectangle(b,all);
                    if(w<480 || h<270) return canvas;
                    int d = Math.Min(w/18,h/12);
                    Icon(g,"rell",Square(w/20,h/13,d));
                    Text(g,scene.Player.Champion + "  " + scene.Player.Level + " 级",Box(all,.08,.021,.104,.052),Paper,h/40,true);
                    Text(g,Equipment(scene.Player),Box(all,.08,.073,.104,.044),0xd6eeee,h/52);
                    if(scene.Phase==Phase.Shop) Store(g,Box(all,.13,.18,.52,.60),scene.Player);
                    if(scene.Phase==Phase.Cards || scene.Phase==Phase.Chosen) {
                        bool chosen = scene.Phase==Phase.Chosen;
                        string label = chosen ? "已获得的强化符文" : (scene.Player.ExpectedPicks==0 ? "第一轮" : "第二轮") + "  ·  金色强化";
                        Text(g,label,Box(all,.31,.03,.38,.1),Paper,h/23,true);
                        int count=scene.Labels.Length;
                        for(int i=0; i<count; i++) {
                            Rectangle r = Box(all,.39+(2*i-count+1)*.12,chosen ? .29 : .16,.22,.41);
                            Card(g,r,scene.Labels[i],scene.Remaining,chosen);
                        }
                    }
                }
                return canvas;
            } catch { canvas.Dispose(); throw; }
        }
    }

    // 合成画面约束：哑金、青色、铜色连续外框分别代表候选、已获得、商店。
    // 横向扫描寻找长直边，配对并核对上下边及内部内容。只用当前位图，不预设屏幕位置。
    public static class Detector {
        static Phase Kind(int pixel) {
            int rgb=pixel & 0xffffff;
            return rgb==0xe6bf77 ? Phase.Cards : rgb==0x72dbd9 ? Phase.Chosen : rgb==0xc69b67 ? Phase.Shop : Phase.Quiet;
        }
        static bool Same(Bitmap b, int x, int y, Phase phase) {
            return x>=0 && x<b.Width && y>=0 && y<b.Height && Kind(b.GetPixel(x,y).ToArgb())==phase;
        }

        static List<Rectangle> Panels(Bitmap b, out Phase phase) {
            var result = new List<Rectangle>();
            phase = Phase.Quiet;
            int step = Math.Max(1,b.Height/10);
            var row = new int[b.Width];
            for(int y=step; y<b.Height; y+=step) {
                var bits = b.LockBits(new Rectangle(0,y,b.Width,1),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try { Marshal.Copy(bits.Scan0,row,0,row.Length); } finally { b.UnlockBits(bits); }
                var edges = new List<Rectangle>();
                for(int x=0; x<b.Width; x++) {
                    Phase kind = Kind(row[x]);
                    if(kind==Phase.Quiet) continue;
                    int start = x;
                    while(x+1<b.Width && Kind(row[x+1])==kind) x++;
                    if(x-start>14 || !Same(b,start,y-step/2,kind) || !Same(b,start,y+step/2,kind)) continue;
                    int top=y, bottom=y, center=(start+x)/2;
                    while(Same(b,center,top-1,kind)) top--;
                    while(Same(b,center,bottom+1,kind)) bottom++;
                    if(bottom-top<b.Height/5) continue;
                    foreach(var previous in edges) {
                        if(Math.Abs(previous.Y-top)>10 || Math.Abs(previous.Bottom-1-bottom)>10 || Kind(row[previous.X])!=kind) continue;
                        int width=x+1-previous.X, mid=previous.X+width/2;
                        if(width<b.Width/8 || width>b.Width*3/4) continue;
                        int first=top, last=bottom;
                        while(first>=0 && top-first<width/6 && !Same(b,mid,first,kind)) first--;
                        while(last<b.Height && last-bottom<width/6 && !Same(b,mid,last,kind)) last++;
                        if(!Same(b,mid,first,kind) || !Same(b,mid,last,kind)) continue;
                        while(Same(b,mid,first-1,kind)) first--;
                        while(Same(b,mid,last+1,kind)) last++;
                        Rectangle r = new Rectangle(previous.X,first,width,last-first+1);
                        if(result.Exists(q=>q.IntersectsWith(r))) continue;
                        bool complete=true;
                        for(int i=1;i<=9;i++) {
                            int sx=r.X+i*width/10;
                            if(!Same(b,sx,first,kind) || !Same(b,sx,last,kind)) complete=false;
                        }
                        if(!complete) continue;
                        if(phase!=Phase.Quiet && phase!=kind) return new List<Rectangle>();
                        phase=kind;
                        result.Add(r);
                    }
                    edges.Add(new Rectangle(start,top,x-start+1,bottom-top+1));
                }
            }
            result.Sort((a,c)=>a.X.CompareTo(c.X));
            return result;
        }

        static int Dots(Bitmap b, Rectangle r) {
            int count=0;
            for(int k=0;k<2;k++) {
                int rgb=b.GetPixel(r.X+r.Width*(55+7*k)/100,r.Y+r.Height*89/100).ToArgb() & 0xffffff;
                if(rgb==0x72dbd9 && count==k) count++;
                else if(rgb!=0x30485b) return -1;
            }
            return count;
        }

        static bool HasGrid(Bitmap b, Rectangle r) {
            int d=Math.Min(r.Width/11,r.Height/6), found=0;
            for(int i=0;i<15;i++) {
                int x=r.X+r.Width*(9+11*(i%5))/100-d/2, y=r.Y+r.Height*(31+28*(i/5))/100;
                for(int dx=-2; dx<=2; dx++) {
                    if((b.GetPixel(x+dx,y).ToArgb() & 0xffffff)==0x527485) { found++; break; }
                }
            }
            return found>=13;
        }

        // 只裁亮字所在行，保留边距，避免大画布上过多空白干扰识别。
        static Bitmap TitleBlock(Bitmap pixels, Rectangle crop) {
            var bits=pixels.LockBits(crop,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            int top=crop.Height, bottom=-1, left=crop.Width, right=-1;
            var line=new int[crop.Width];
            try {
                for(int y=0; y<crop.Height; y++) {
                    Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),line,0,line.Length);
                    for(int x=0; x<line.Length; x++) {
                        if(((line[x]>>8)&255)<170) continue;
                        top=Math.Min(top,y); bottom=y; left=Math.Min(left,x); right=Math.Max(right,x);
                    }
                }
            } finally { pixels.UnlockBits(bits); }
            int h=bottom-top+1;
            if(h<8 || right-left<h) return null;
            var ink=new Rectangle(crop.X+left,crop.Y+top,right-left+1,h);
            var image=new Bitmap(Math.Max(9*h,ink.Width+h),h*2);
            using(var g=Graphics.FromImage(image)) {
                g.Clear(pixels.GetPixel(crop.Left,crop.Top));
                g.DrawImage(pixels,new Rectangle((image.Width-ink.Width)/2,h/2,ink.Width,h),ink,GraphicsUnit.Pixel);
            }
            return image;
        }

        public static Frame Detect(Bitmap pixels, TitleReader reader) {
            if(pixels==null || pixels.Width<240 || pixels.Height<135) return new Frame();
            Phase phase;
            var panels=Panels(pixels,out phase);
            if(panels.Count==0) return new Frame();
            if(phase==Phase.Shop) return panels.Count==1 && HasGrid(pixels,panels[0])
                ? new Frame { Phase=phase, Anchors=panels.ToArray() } : new Frame();
            if(reader==null || (phase==Phase.Cards ? panels.Count!=3 : panels.Count>2)) return new Frame();
            var names = new List<string>();
            int remaining = phase==Phase.Cards ? Dots(pixels,panels[0]) : -1;
            foreach(Rectangle r in panels) {
                if(Math.Abs(r.Y-panels[0].Y)>3 || Math.Abs(r.Width-panels[0].Width)>3 || Math.Abs(r.Height-panels[0].Height)>3) return new Frame();
                if(phase==Phase.Cards && remaining!=Dots(pixels,r)) remaining=-1;
                var crop = new Rectangle(r.X+(int)(r.Width*.06),r.Y+(int)(r.Height*.49),(int)(r.Width*.88),(int)(r.Height*.22));
                using(var title=TitleBlock(pixels,crop)) {
                    string name=reader.Read(title);
                    if(String.IsNullOrEmpty(name) || names.Contains(name)) return new Frame();
                    names.Add(name);
                }
            }
            return new Frame { Phase=phase, Anchors=panels.ToArray(), Names=names.ToArray(), Remaining=remaining, Tier="金色",
                CanReroll=phase==Phase.Cards && remaining>=0 ? Enumerable.Repeat(remaining>0,names.Count).ToArray() : null };
        }
    }
}