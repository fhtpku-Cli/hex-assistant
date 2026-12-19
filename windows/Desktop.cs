using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HexAssistant {
    public sealed class Desktop : Form {
        readonly Scene[] scenes = Simulator.Scenes();
        readonly Evidence evidence = new Evidence();
        readonly Timer pulse = new Timer { Interval = 40 };
        readonly Stopwatch clock = new Stopwatch();
        readonly bool selfTest;
        readonly Button previous, play, next, replay;
        readonly Frame[][] history;
        readonly Color gold = Color.FromArgb(230, 191, 119);
        readonly Color frost = Color.FromArgb(114, 219, 217);
        StripOverlay overlay;
        Bitmap canvas;
        string[] confirmed = new string[0];
        Font captionFont;
        TitleReader reader;
        Task<Frame> pending;
        Placement placement;
        Advice advice;
        internal Advice CurrentAdvice { get { return placement == null ? null : advice; } }
        float scale = 1;
        const string MissingOcr = "请安装 Windows 简体中文光学字符识别后重启";
        int generation, pendingGeneration, duration;
        bool started, active;

        // 仅供离线联调读取，帧数指已实际送入证据模块的本幕帧数。
        public int SceneIndex { get; private set; }
        public int SceneCount { get { return scenes.Length; } }
        public int ConfirmedFrames { get; private set; }
        public int ChosenCount { get; private set; }
        public int StripCount { get { return placement == null ? 0 : placement.Strips.Length; } }
        public bool OverlayVisible { get { return overlay != null && overlay.Visible; } }
        public bool IsPlaying { get; private set; }
        public string LastError { get; private set; }
        bool Narrow { get { return ClientSize.Width < Px(850); } }
        public Rectangle CanvasBounds {
            get { return new Rectangle(0, 0, ClientSize.Width, Math.Max(0, ClientSize.Height - Px(Narrow ? 102 : 72))); }
        }

        public Desktop() : this(false) { }

        public Desktop(bool selfTest) {
            this.selfTest = selfTest;
            if (selfTest) { Opacity = 0; ShowInTaskbar = false; }
            Text = "海克斯助手   ·   离线演示";
            ShowIcon = false;
            StartPosition = selfTest ? FormStartPosition.Manual : FormStartPosition.CenterScreen;
            if (selfTest) Location = new Point(-32000, -32000);
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = ResizeRedraw = true;
            BackColor = Color.FromArgb(9, 27, 47);
            history = new Frame[SceneCount][];
            previous = ButtonFor("Previous", "上一幕", delegate { Go(SceneIndex - 1, false); });
            play = ButtonFor("PlayPause", "暂停", delegate { SetPlaying(!IsPlaying); });
            next = ButtonFor("Next", "下一幕", delegate { Go(SceneIndex + 1, false); });
            replay = ButtonFor("Replay", "重播", delegate { Go(0, true); });
            play.BackColor = frost;
            play.ForeColor = BackColor;
            play.FlatAppearance.MouseOverBackColor = Color.FromArgb(148, 235, 228);
            play.FlatAppearance.MouseDownBackColor = Color.FromArgb(82, 187, 188);
            pulse.Tick += Tick;
            using (Graphics g = CreateGraphics()) SetScale(g.DpiX / 96f);
            Size area = Screen.FromControl(this).WorkingArea.Size;
            ClientSize = new Size(Math.Min(Px(1280), area.Width - Px(40)),
                                  Math.Min(Px(792), area.Height - Px(80)));
            Arrange();
        }

        protected override bool ShowWithoutActivation { get { return selfTest; } }

        Button ButtonFor(string name, string text, EventHandler click) {
            Button b = new Button { Name = name, Text = text, FlatStyle = FlatStyle.Flat,
                ForeColor = Color.WhiteSmoke, BackColor = Color.FromArgb(26, 53, 75),
                Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(42, 75, 98);
            b.Click += click;
            Controls.Add(b);
            return b;
        }

        int Px(float value) { return (int)Math.Round(value * scale); }

        void SetScale(float dpiScale) {
            scale = dpiScale;
            Font old = captionFont;
            Font = captionFont = new Font("Microsoft YaHei UI", Px(15), FontStyle.Regular, GraphicsUnit.Pixel);
            if (old != null) old.Dispose();
            Size area = Screen.FromControl(this).WorkingArea.Size;
            MinimumSize = new Size(Math.Min(Px(960), area.Width - 24), Math.Min(Px(600), area.Height - 24));
        }

        void Arrange() {
            int x = ClientSize.Width - Px(Narrow ? 12 : 22);
            foreach (Button b in new[] { replay, next, play, previous }) {
                int width = Narrow ? Math.Min(Px(90), Math.Max(1, (ClientSize.Width - Px(52)) / 4)) : Px(b == replay ? 72 : 90);
                x -= width;
                b.SetBounds(x, CanvasBounds.Bottom + Px(Narrow ? 51 : 18), width, Px(38));
                x -= Px(9);
            }
        }

        protected override void OnShown(EventArgs e) {
            if (!selfTest) overlay = new StripOverlay(this);
            started = true;
            Go(0, true);
            pulse.Start();
            base.OnShown(e);
        }

        bool Available { get { return started && Visible && WindowState != FormWindowState.Minimized; } }

        void SetPlaying(bool playing) {
            IsPlaying = playing;
            play.Enabled = LastError.Length == 0;
            play.Text = playing ? "暂停" : "继续";
            SyncClock();
        }

        void SyncClock() {
            if (IsPlaying && Available && (active || selfTest) && ConfirmedFrames == 2) clock.Start();
            else clock.Stop();
        }

        void Go(int index, bool playing) {
            SceneIndex = index;
            previous.Enabled = index > 0;
            ResetFrame();
            SetPlaying(playing);
        }

        void ResetFrame() {
            next.Enabled = false;
            generation++;
            clock.Reset();
            if (overlay != null) overlay.Hide();
            placement = null;
            advice = null;
            LastError = "";
            play.Enabled = true;
            ConfirmedFrames = ChosenCount = 0;
            confirmed = new string[0];
            if (canvas != null) { canvas.Dispose(); canvas = null; }
            // 回看时只重放更早各幕已实际检测完的像素结果，不把未来的已选带回去。
            evidence.Reset();
            Array.Clear(history, SceneIndex, SceneCount - SceneIndex);
            for (int i = 0; i < SceneIndex; i++) {
                if (history[i] == null || history[i][1] == null) continue;
                foreach (Frame frame in history[i]) ChosenCount = evidence.Step(frame, scenes[i].Player).Chosen.Length;
            }
            history[SceneIndex] = new Frame[2];
            Invalidate();
        }

        void Tick(object sender, EventArgs e) {
            if (!Available) return;
            try {
                if (pending != null && pending.IsCompleted) {
                    Task<Frame> done = pending;
                    pending = null;
                    if (pendingGeneration == generation) Accept(done.GetAwaiter().GetResult());
                    else if (done.IsFaulted) Debug.WriteLine(done.Exception);
                }
                if (LastError.Length != 0) return;
                if (ConfirmedFrames == 2 && clock.ElapsedMilliseconds >= duration && clock.IsRunning)
                    Go((SceneIndex + 1) % SceneCount, true);
                // 前一幕仍在识别时，先显示新画面，不排队积攒过期任务。
                if (canvas == null || (ConfirmedFrames == 1 && pending == null)) {
                    Bitmap fresh = Simulator.Draw(scenes[SceneIndex], CanvasBounds.Size, scale);
                    if (canvas != null) canvas.Dispose();
                    canvas = fresh;
                    Invalidate(CanvasBounds);
                }
                if (ConfirmedFrames < 2 && pending == null) {
                    // 工作线程独占副本，切幕、缩放、关闭均可立刻释放显示中的位图。
                    Bitmap copy = (Bitmap)canvas.Clone();
                    pendingGeneration = generation;
                    pending = Task.Run<Frame>(delegate {
                        using (copy) {
                            if (reader == null) reader = new TitleReader();
                            return Detector.Detect(copy, reader);
                        }
                    });
                }
                if (clock.IsRunning) Invalidate(new Rectangle(0, CanvasBounds.Bottom, ClientSize.Width, Px(4)));
            } catch (Exception ex) {
                LastError = ex.Message;
                placement = null;
                if (overlay != null) overlay.Hide();
                SetPlaying(false);
                Invalidate();
            }
        }

        void Accept(Frame frame) {
            if (!reader.Available) {
                LastError = MissingOcr;
                SetPlaying(false);
                Invalidate();
                return;
            }
            Snapshot state = evidence.Step(frame, scenes[SceneIndex].Player);
            history[SceneIndex][ConfirmedFrames++] = frame;
            ChosenCount = state.Chosen.Length;
            confirmed = state.Chosen;
            if (ConfirmedFrames < 2) return;
            next.Enabled = SceneIndex + 1 < SceneCount;
            Invalidate();
            duration = SceneIndex == 0 || frame.Phase == Phase.Cards ? 9000 : frame.Phase == Phase.Shop ? 7000 : 3500;
            if (state.Ready) {
                advice = Simulator.Recommend(state);
                Placement p = HexAssistant.Layout.Place(CanvasBounds, state.Phase, state.Current.Anchors, scale,
                    !String.IsNullOrWhiteSpace(advice.Refresh));
                if (p.Strips.Length > 0 && p.Strips.Length == advice.Tips.Length) placement = p;
                DisplayStrips();
            }
            SyncClock();
        }

        void DisplayStrips() {
            if (overlay != null && active && Available && placement != null)
                overlay.Update(RectangleToScreen(CanvasBounds), placement, advice, scale);
        }

        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if (previous == null || replay == null) return;
            Arrange();
            if (started) ResetFrame();
        }

        protected override void OnVisibleChanged(EventArgs e) {
            base.OnVisibleChanged(e);
            if (started) ResetFrame();
        }

        protected override void OnActivated(EventArgs e) {
            base.OnActivated(e);
            active = true;
            if (started) { DisplayStrips(); SyncClock(); }
        }

        protected override void OnDeactivate(EventArgs e) {
            active = false;
            if (started) {
                if (overlay != null) overlay.Hide();
                SyncClock();
            }
            base.OnDeactivate(e);
        }

        protected override void WndProc(ref Message m) {
            const int DpiChanged = 0x02E0;
            if (m.Msg == DpiChanged && replay != null) {
                float newScale = (m.WParam.ToInt64() & 65535) / 96f;
                Rectangle r = (Rectangle)m.GetLParam(typeof(Rectangle));
                SetScale(newScale);
                Bounds = Rectangle.FromLTRB(r.X, r.Y, r.Width, r.Height);
                Arrange();
                if (started) ResetFrame();
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            if (!started) return;
            Graphics g = e.Graphics;
            int y = CanvasBounds.Bottom;
            if (canvas != null && e.ClipRectangle.IntersectsWith(CanvasBounds)) {
                g.DrawImageUnscaled(canvas, 0, 0);
                if (placement != null) StripOverlay.PaintHistory(g,CanvasBounds.Size,confirmed,scale);
            }
            int gap = Px(4), h = Px(3);
            using (Brush track = new SolidBrush(Color.FromArgb(42, 66, 86)))
            using (Brush played = new SolidBrush(frost)) {
                for (int i = 0; i < SceneCount; i++) {
                    int x = i * (ClientSize.Width + gap) / SceneCount;
                    int width = (i + 1) * (ClientSize.Width + gap) / SceneCount - x - gap;
                    g.FillRectangle(i < SceneIndex ? played : track, x, y, width, h);
                    if (i == SceneIndex && duration > 0)
                        g.FillRectangle(played, x, y, (int)(width * Math.Min(1d, clock.Elapsed.TotalMilliseconds / duration)), h);
                }
            }
            if (e.ClipRectangle.Bottom <= y + Px(4)) return;
            int line = Px(Narrow ? 45 : 70);
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, String.Format("{0:00} / {1:00}", SceneIndex + 1, SceneCount), Font,
                new Rectangle(Px(22), y + Px(2), Px(79), line), gold, flags);
            string caption = scenes[SceneIndex].Caption;
            if (ConfirmedFrames == 2 && ChosenCount != scenes[SceneIndex].Player.ExpectedPicks)
                caption = "对局中";
            if (LastError.Length != 0) caption = LastError == MissingOcr ? MissingOcr : "未能读取这一幕，请重播";
            TextRenderer.DrawText(g, caption, Font, new Rectangle(Px(106), y + Px(2),
                Math.Max(0, (Narrow ? ClientSize.Width : previous.Left) - Px(118)), line), Color.WhiteSmoke, flags);
        }

        protected override void Dispose(bool disposing) {
            if (disposing && !IsDisposed) {
                started = false;
                pulse.Dispose();
                if (overlay != null) { overlay.Dispose(); overlay = null; }
                if (canvas != null) { canvas.Dispose(); canvas = null; }
            }
            base.Dispose(disposing);
            if (disposing && captionFont != null) { captionFont.Dispose(); captionFont = null; }
        }
    }
}