using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexAssistant {
    // 会话只提交客户区坐标。自检使用独立的内存画布，不能创建或显示窗口。
    internal interface ISessionSurface : IDisposable {
        Size ClientSize { get; }
        bool CanShow();
        bool Visible { get; }
        void Present(Placement placement, Advice advice, float scale);
        void Hide();
    }

    // 单个附属分层窗口。只接收宿主自己的事件，不枚举其他窗口。
    public sealed class StripOverlay : NativeWindow, ISessionSurface {
        readonly Form owner;
        Point offset;
        Size canvas;
        bool disposed;
        public bool Visible { get; private set; }

        public StripOverlay(Form owner) {
            if (owner == null) throw new ArgumentNullException("owner");
            this.owner = owner;
            owner.LocationChanged += Follow;
            owner.Resize += CheckSize;
            owner.VisibleChanged += CheckSize;
            owner.Deactivate += Conceal;
            owner.HandleDestroyed += Conceal;
            owner.Disposed += Close;
        }

        Size ISessionSurface.ClientSize { get { return owner.ClientSize; } }
        bool ISessionSurface.CanShow() { return CanShow(); }
        void ISessionSurface.Present(Placement placement, Advice advice, float scale) {
            Update(owner.RectangleToScreen(owner.ClientRectangle),placement,advice,scale);
        }

        internal bool CanShow() {
#if CHECKS
            if (owner is TestOwner && !disposed && !owner.IsDisposed && owner.IsHandleCreated && owner.Visible && owner.Opacity == 0
                && !owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen)) return true;
#endif
            return !disposed && !owner.IsDisposed && owner.IsHandleCreated && owner.Visible
                && owner.WindowState != FormWindowState.Minimized && Form.ActiveForm == owner;
        }

        public void Update(Rectangle screenBounds, Placement placement, Advice advice, float scale) {
            if (!CanShow() || !Valid(placement, advice, scale)) { Hide(); return; }
            Rectangle area = placement.Strips[0];
            foreach (Rectangle r in placement.Strips) area = Rectangle.Union(area, r);
            if (!placement.Summary.IsEmpty) area = Rectangle.Union(area, placement.Summary);
            if (!new Rectangle(Point.Empty, screenBounds.Size).Contains(area)) { Hide(); return; }

            Point location = new Point(screenBounds.X + area.X, screenBounds.Y + area.Y);
            Point origin = owner.PointToScreen(Point.Empty);
            offset = new Point(location.X - origin.X, location.Y - origin.Y);
            canvas = owner.ClientSize;
            if (Handle == IntPtr.Zero) {
                CreateHandle(new CreateParams {
                    Parent = owner.Handle, Style = unchecked((int)0x80000000), // WS_POPUP
                    ExStyle = 0x08000000 | 0x80000 | 0x80 | 0x20, // NOACTIVATE, LAYERED, TOOLWINDOW, TRANSPARENT
                    X = location.X, Y = location.Y, Width = area.Width, Height = area.Height
                });
            }
            // 每次提交完整的预乘透明位图，移动、缩放和切换场景均不复用旧像素。
            using (var image = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb)) {
                using (Graphics g = Graphics.FromImage(image)) {
                    g.TranslateTransform(-area.X, -area.Y);
                    Paint(g, placement, advice, scale);
                }
                if (!Publish(image, location) || !CanShow()) { Hide(); return; }
            }
            if (!Visible) Visible = ShowAt(location);
        }

        bool Publish(Bitmap image, Point location) {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return false;
            IntPtr bitmap = IntPtr.Zero, old = IntPtr.Zero;
            try {
                bitmap = image.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(dc, bitmap);
                if (old == IntPtr.Zero) return false;
                var src = Point.Empty;
                var size = image.Size;
                var blend = new BlendFunction { Alpha = 255, Format = 1 };
                return UpdateLayeredWindow(Handle, IntPtr.Zero, ref location, ref size, dc, ref src, 0, ref blend, 2);
            } finally {
                if (old != IntPtr.Zero) SelectObject(dc, old);
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                DeleteDC(dc);
            }
        }

        bool ShowAt(Point p) {
            // NOSIZE | NOZORDER | NOACTIVATE | SHOWWINDOW | NOOWNERZORDER
            return SetWindowPos(Handle, IntPtr.Zero, p.X, p.Y, 0, 0, 0x255);
        }

        void Follow(object sender, EventArgs e) {
            if (!Visible) return;
            if (!CanShow() || canvas != owner.ClientSize || !ShowAt(owner.PointToScreen(offset))) Hide();
        }
        void CheckSize(object sender, EventArgs e) {
            if (Visible && (!CanShow() || canvas != owner.ClientSize)) Hide();
        }
        void Conceal(object sender, EventArgs e) { Hide(); }
        void Close(object sender, EventArgs e) { Dispose(); }

        public void Hide() {
            Visible = false;
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
        public void Dispose() {
            if (disposed) return;
            disposed = true;
            owner.LocationChanged -= Follow;
            owner.Resize -= CheckSize;
            owner.VisibleChanged -= CheckSize;
            owner.Deactivate -= Conceal;
            owner.HandleDestroyed -= Conceal;
            owner.Disposed -= Close;
            Hide();
        }

        protected override void WndProc(ref Message m) {
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; } // HTTRANSPARENT
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
            if (m.Msg == 0x2E0) return; // DPI 由宿主重算物理像素布局
            base.WndProc(ref m);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BlendFunction { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Point pos, ref Size size,
            IntPtr dc, ref Point src, int key, ref BlendFunction blend, uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

        static readonly Color Jade = Color.FromArgb(121, 255, 224), Gold = Color.FromArgb(255, 211, 148),
            Frost = Color.FromArgb(189, 211, 226);

        static bool Valid(Placement p, Advice a, float scale) {
            if (p == null || a == null || p.Strips == null || a.Tips == null || !(scale > 0) || float.IsInfinity(scale)
                || (p.Strips.Length != 3 && p.Strips.Length != 4 && p.Strips.Length != 1) || p.Strips.Length != a.Tips.Length) return false;
            for (int i = 0; i < p.Strips.Length; i++) {
                Tip t = a.Tips[i];
                if (p.Strips[i].Width < 20 || p.Strips[i].Height < 12 || t == null || string.IsNullOrWhiteSpace(t.Label)
                    || string.IsNullOrWhiteSpace(t.Reason) || (p.Strips.Length == 1 && string.IsNullOrWhiteSpace(t.Title))) return false;
            }
            return true;
        }

        // 在分析之后绘制已确认记录，绝不把文字写回 OCR 的输入。
        public static void PaintHistory(Graphics g, Size size, string[] chosen, float scale) {
            if (chosen==null || chosen.Length==0 || size.Width<700 || size.Height<400) return;
            string value="已选  " + String.Join("  ·  ", chosen);
            float px=Math.Max(12f,Math.Min(16f*scale,Math.Min(size.Width/85f,size.Height/36f)));
            using(var font=new Font("Microsoft YaHei UI",px,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var back=new SolidBrush(Color.FromArgb(205,4,21,35)))
            using(var ink=new SolidBrush(Color.FromArgb(211,244,237)))
            using(var line=new SolidBrush(Color.FromArgb(119,241,213))) {
                float width=g.MeasureString(value,font).Width+px*2;
                if(width>size.Width*.32f) return;
                float x=size.Width-width-px*1.6f, y=px*1.5f;
                g.FillRectangle(back,x,y,width,px*2.4f);
                g.FillRectangle(line,x+width-3,y,3,px*2.4f);
                g.DrawString(value,font,ink,x+px,y+px*.48f);
            }
        }

        public static void Paint(Graphics g, Placement placement, Advice advice, float scale) {
            if (!Valid(placement, advice, scale)) return;
            GraphicsState state = g.Save();
            try {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                bool shop = advice.Tips.Length == 1;
                for (int i = 0; i < advice.Tips.Length; i++) {
                    Tip tip = advice.Tips[i];
                    Color accent = tip.Label == "可刷新" ? Gold : shop || tip.Highlight || tip.Label == "推荐"
                        || tip.Label == "稳健" || tip.Label == "上限" ? Jade : Frost;
                    Draw(g, placement.Strips[i], scale, accent, shop ? tip.Title : tip.Label, tip.Reason, shop);
                }
                if (!shop && placement.Summary.Width >= 20 && placement.Summary.Height >= 12 && !string.IsNullOrWhiteSpace(advice.Refresh))
                    Draw(g, placement.Summary, scale, Gold, advice.Refresh, null, false);
            } finally { g.Restore(state); }
        }

        static void Draw(Graphics g, Rectangle r, float scale, Color accent, string title, string reason, bool shop) {
            GraphicsState state = g.Save();
            try {
                g.SetClip(r, CombineMode.Intersect);
                g.TranslateTransform(r.X, r.Y);
                g.ScaleTransform(scale, scale);
                float w = r.Width / scale, h = r.Height / scale;
                if (w < 60 || h < 24) return;
                bool summary = reason == null, tight = h < 62 || w < 170;
                bool triple = shop && w < 165 && reason.Length > 16;
                float c = Math.Min(9, h * .16f);
                PointF[] edge = { new PointF(c,1), new PointF(w-c,1), new PointF(w-1,c), new PointF(w-1,h-c),
                    new PointF(w-c,h-1), new PointF(c,h-1), new PointF(1,h-c), new PointF(1,c) };
                Color top = accent == Jade ? Color.FromArgb(9, 76, 72) : Color.FromArgb(23, 45, 61);
                using (var glass = new LinearGradientBrush(new RectangleF(0,0,w,h), Color.FromArgb(246,top),
                    Color.FromArgb(248,4,19,31), LinearGradientMode.Vertical))
                using (var rim = new LinearGradientBrush(new RectangleF(0,0,w,h), Color.FromArgb(207,accent),
                    Color.FromArgb(76,accent), LinearGradientMode.Vertical))
                using (var pen = new Pen(rim, 1.2f)) {
                    g.FillPolygon(glass, edge);
                    g.DrawPolygon(pen, edge);
                }
                float y = summary ? h/2 : h * (triple ? .205f : tight ? .27f : .30f);
                float size = summary ? 15 : tight ? 15 : shop ? 20 : 19;
                using (var fmt = new StringFormat(StringFormat.GenericTypographic)) {
                    fmt.Alignment = fmt.LineAlignment = StringAlignment.Center;
                    fmt.FormatFlags |= StringFormatFlags.NoWrap;
                    fmt.Trimming = StringTrimming.EllipsisCharacter;
                    using (Font font = Fit(g, title, FontStyle.Bold, size, w-40, fmt))
                    using (var ink = new SolidBrush(accent)) {
                        float width = Math.Min(w-40, g.MeasureString(title, font, 10000, fmt).Width + 3);
                        float left = (w-width-23)/2;
                        Seal(g, left+8, y, accent, shop);
                        g.DrawString(title,font,ink,new RectangleF(left+23, y-14, width, 28),fmt);
                        if (!summary && left > 36) using (var line = new Pen(Color.FromArgb(85,accent))) {
                            g.DrawLine(line, 16, y, left-10, y);
                            g.DrawLine(line, w-left+10, y, w-16, y);
                        }
                    }
                    if (summary) return;
                    float space = w - (tight ? 12 : 22);
                    float bodySize = tight ? 13 : 15;
                    using (var text = new SolidBrush(Color.FromArgb(230,242,246)))
                    using (Font font = Fit(g, reason, FontStyle.Regular, bodySize, space, fmt)) {
                        float measured = g.MeasureString(reason,font,10000,fmt).Width;
                        bool wrap = measured > space || (font.Size < bodySize-1 && h >= 64);
                        float center = h * (wrap ? .672f : .688f);
                        if (triple) {
                            fmt.FormatFlags &= ~StringFormatFlags.NoWrap;
                            using (var small = new Font("Microsoft YaHei UI",12,GraphicsUnit.Pixel))
                                g.DrawString(reason,small,text,new RectangleF((w-space)/2,27,space,h-30),fmt);
                        }
                        else if (!wrap) g.DrawString(reason,font,text,new RectangleF((w-space)/2,center-13,space,26),fmt);
                        else {
                            int mid = (reason.Length+1)/2;
                            if (mid < reason.Length && "，。；、！：".Contains(reason[mid].ToString())) mid++;
                            string first = reason.Substring(0,mid), second = reason.Substring(mid);
                            float max = Math.Min(bodySize, h*.194f);
                            using (Font small = Fit(g, first, FontStyle.Regular, max, space, fmt)) {
                                float line = small.GetHeight(g);
                                g.DrawString(first,small,text,new RectangleF((w-space)/2,center-line-1,space,line+2),fmt);
                                g.DrawString(second,small,text,new RectangleF((w-space)/2,center-1,space,line+2),fmt);
                            }
                        }
                    }
                }
            } finally { g.Restore(state); }
        }

        static Font Fit(Graphics g, string value, FontStyle style, float size, float width, StringFormat fmt) {
            Font font = new Font("Microsoft YaHei UI",size,style,GraphicsUnit.Pixel);
            float measured = g.MeasureString(value,font,10000,fmt).Width;
            if (measured <= width) return font;
            font.Dispose();
            return new Font("Microsoft YaHei UI",Math.Max(11, size*width/measured),style,GraphicsUnit.Pixel);
        }

        static void Seal(Graphics g, float x, float y, Color accent, bool shop) {
            using (var stroke = new Pen(accent, 1.6f))
            using (var ink = new SolidBrush(accent)) {
                if (accent == Gold) {
                    g.DrawArc(stroke,x-6,y-6,12,12,-35,285);
                    g.FillPolygon(ink,new[] {new PointF(x+1,y-3),new PointF(x+6,y-3),new PointF(x+5,y-8)});
                    return;
                }
                g.DrawPolygon(stroke,new[] {new PointF(x,y-8),new PointF(x+7,y-2),new PointF(x,y+8),new PointF(x-7,y-2)});
                if (shop) g.DrawLine(stroke,x-6,y-2,x+6,y-2);
                else if (accent == Jade) g.FillPolygon(ink,new[] {new PointF(x,y-4),new PointF(x+3,y-1),new PointF(x,y+4),new PointF(x-3,y-1)});
            }
        }
    }
}
