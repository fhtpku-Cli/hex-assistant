using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HexAssistant {
    // 在自有窗体的 UI 线程使用。每次只接受一张已有的内存图，采样方保留原件。
    internal sealed class SessionHost : IDisposable {
        const int LifetimeMs = 750;
        readonly Form owner;
        readonly StripOverlay overlay;
        readonly Analysis analyzer = new Analysis();
        readonly Timer timer = new Timer { Interval = 25 };
        readonly Func<long> clock;
        readonly Func<Snapshot,string[][]> slots;
        Task<Analysis.Observation> pending;
        long sampled, displayed, lastTime = -1;
        string session;
        float scale;
        bool discarded, disposed;

        internal SessionHost(Form owner, Func<Snapshot,string[][]> pools = null, Func<long> now = null) {
            this.owner = owner;
            slots = pools;
            var watch = Stopwatch.StartNew();
            clock = now ?? (() => watch.ElapsedMilliseconds);
            overlay = new StripOverlay(owner);
            owner.Resize += Lost;
            owner.Deactivate += Lost;
            owner.VisibleChanged += Lost;
            owner.HandleDestroyed += Lost;
            owner.Disposed += Closed;
            timer.Tick += Tick;
            timer.Start();
        }

        internal bool Busy { get { return pending != null; } }
        internal bool Visible { get { return overlay.Visible; } }
        internal Advice Current { get; private set; }

        void Lost(object sender, EventArgs args) { Interrupt(); }
        void Closed(object sender, EventArgs args) { Dispose(); }
        void Tick(object sender, EventArgs args) { Poll(); }

        void Clear() {
            overlay.Hide();
            Current = null;
        }

        internal void Interrupt() {
            discarded = true;
            analyzer.Interrupt();
            Clear();
        }

        // 忙时让采样方跳过这一帧，绝不积压图像；换局或丢失数据必须先撤回。
        internal bool Submit(string response, string key, Bitmap canvas, float dpi) {
            if (disposed) return false;
            long now = clock();
            if (String.IsNullOrWhiteSpace(key) || String.IsNullOrEmpty(response) || canvas == null ||
                canvas.Size != owner.ClientSize || !owner.Visible || owner.WindowState == FormWindowState.Minimized ||
                !(dpi > 0 && dpi <= 8) || now < 0) { Interrupt(); return false; }
            if (key != session) {
                Interrupt();
                analyzer.Reset();
                session = key;
            }
            if (scale != dpi || (lastTime >= 0 && now - lastTime > LifetimeMs)) Interrupt();
            if (Busy) return false;
            if (now <= lastTime) { Interrupt(); return false; }
            lastTime = sampled = now;
            scale = dpi;
            discarded = false;
            var copy = (Bitmap)canvas.Clone();
            pending = Task.Run(() => {
                using (copy) {
                    try { return analyzer.Scan(response, key, copy); }
                    catch (Exception) { return null; }
                }
            });
            return true;
        }

        internal void Poll() {
            if (disposed) return;
            long now = clock();
            if (Current != null && (!Visible || now < displayed || now - displayed > LifetimeMs)) Clear();
            if (pending == null || !pending.IsCompleted) return;
            var done = pending;
            pending = null;
            if (discarded || now < sampled || now - sampled > LifetimeMs) { Interrupt(); return; }
            try {
                var input = done.GetAwaiter().GetResult();
                if (input == null || input.Client != owner.ClientSize) { Interrupt(); return; }
                Placement placement;
                var advice = analyzer.Commit(input, sampled, scale, out placement, null, slots);
                if (advice.Tips.Length == 0) { Clear(); return; }
                if (discarded || clock() - sampled > LifetimeMs) { Interrupt(); return; }
                overlay.Update(owner.RectangleToScreen(owner.ClientRectangle), placement, advice, scale);
                if (!overlay.Visible) { Interrupt(); return; }
                Current = advice;
                displayed = sampled;
            } catch (Exception) { Interrupt(); }
        }

        public void Dispose() {
            if (disposed) return;
            disposed = true;
            timer.Dispose();
            owner.Resize -= Lost;
            owner.Deactivate -= Lost;
            owner.VisibleChanged -= Lost;
            owner.HandleDestroyed -= Lost;
            owner.Disposed -= Closed;
            Interrupt();
            overlay.Dispose();
            pending = null;
        }
    }
}
