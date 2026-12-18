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
        readonly Analysis analyzer;
        readonly MatchSequence sequence = new MatchSequence();
        readonly Timer timer = new Timer { Interval = 25 };
        readonly Func<long> clock;
        readonly Func<Snapshot,string[][]> slots;
        readonly Func<Snapshot,string[]> shared;
        Task<Analysis.Observation> pending;
        long sampled, displayed, lastTime = -1, lastResponse = -1, submitted;
        Player submittedPlayer;
        Rectangle[] regions;
        CardChanges cards;
        string session;
        float scale;
        bool discarded, disposed, committing;

        internal SessionHost(Form owner, Func<Snapshot,string[][]> pools = null, Func<long> now = null,
            Func<Snapshot,string[]> sharedPool = null, OwnedGrid references = null) {
            analyzer = new Analysis(references);
            this.owner = owner;
            slots = pools;
            shared = sharedPool;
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

        internal bool Busy { get { return pending != null || committing; } }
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
            regions = null;
            cards = null;
            Discard();
        }

        void Discard() {
            discarded = true;
            analyzer.Interrupt();
            Clear();
        }

        // 两个时间戳共用宿主单调时钟，不能把旧响应当成刚采到的数据。
        internal long Now { get { return clock(); } }

        // 忙时仍检查撤回条件和加载证据，返回 false 表示未接收图像，不积压。
        internal bool Submit(string response, string key, Bitmap canvas, float dpi, long responseMs, long imageMs) {
            return SubmitCore(response,key,canvas,dpi,responseMs,imageMs,false);
        }

        internal bool SubmitTimed(string response, Bitmap canvas, float dpi, long responseMs, long imageMs) {
            return SubmitCore(response,null,canvas,dpi,responseMs,imageMs,true);
        }

        bool SubmitCore(string response, string key, Bitmap canvas, float dpi, long responseMs, long imageMs, bool timed) {
            if (disposed) return false;
            long now = clock();
            if ((!timed && String.IsNullOrWhiteSpace(key)) || String.IsNullOrEmpty(response) || canvas == null ||
                canvas.Size != owner.ClientSize || !overlay.CanShow() ||
                imageMs < 0 || responseMs < 0 || imageMs > now || responseMs > now ||
                now - Math.Min(imageMs,responseMs) > LifetimeMs || Math.Abs(imageMs - responseMs) > 250 ||
                !(dpi > 0 && dpi <= 8) || now < 0) { Interrupt(); return false; }
            // 先检查输入顺序，再允许切局。迟到的旧局不能清空当前已选下限。
            if (imageMs < lastTime || responseMs < lastResponse || (imageMs == lastTime && !Busy)) {
                Interrupt(); return false;
            }
            lastTime = imageMs;
            lastResponse = responseMs;
            Player parsed = timed ? sequence.Read(response,responseMs) : PlayerParser.Parse(response,key,true);
            if (parsed == null) { Interrupt(); return false; }
            key = parsed.Session;
            if (key != session) {
                Interrupt();
                if (Busy) return false;
                analyzer.Reset();
                session = key;
            }
            if (scale != dpi || (submittedPlayer != null && now - sampled > LifetimeMs)) Interrupt();
            // 旧框消失或本人构筑变化时，先撤掉贴条。正常切换须保留连续选卡证据。
            bool missing = regions != null && PanelPresence.Missing(canvas,regions);
            var next = missing || cards == null ? null : new CardChanges(canvas,regions);
            bool changed = next != null && cards.Differs(next);
            if (missing || changed || !RoundTracker.SameBuild(parsed,submittedPlayer)) {
                // 同框连续换卡时，保留定位与撤回用的比较基准。拒绝的帧绝不进入确认。
                if (Busy && changed) Discard();
                else if (Busy) Interrupt();
                else {
                    Clear();
                    if (missing) regions = null;
                    // 忙时比较的基准必须是正在识别的这帧，而非已撤下的前一排。
                    cards = next;
                }
            }
            if (Busy) return false;
            submittedPlayer = parsed;
            submitted = imageMs;
            sampled = Math.Min(responseMs, imageMs);
            scale = dpi;
            discarded = false;
            var copy = (Bitmap)canvas.Clone();
            pending = Task.Run(() => {
                using (copy) {
                    try {
                        var result = analyzer.Scan(parsed, copy);
                        if (result != null && result.Panel.Phase == Phase.Cards)
                            result.Changes = new CardChanges(copy,result.Regions);
                        return result;
                    }
                    catch (Exception) { return null; }
                }
            });
            return true;
        }

        internal void Poll() {
            if (disposed) return;
            long now = clock();
            if (Current != null && (!Visible || !overlay.CanShow() || now < displayed)) Interrupt();
            else if (Current != null && now - displayed > LifetimeMs) {
                // 新样本已按时进入识别时只撤下旧贴条。没有新输入时，停止复用旧名单。
                if (Busy && now - sampled <= LifetimeMs) Clear();
                else Interrupt();
            }
            if (pending == null || !pending.IsCompleted) return;
            var done = pending;
            pending = null;
            if (!overlay.CanShow() || now < sampled || now - sampled > LifetimeMs) { Interrupt(); return; }
            if (discarded) return;
            try {
                committing = true;
                var input = done.GetAwaiter().GetResult();
                if (input == null || input.Client != owner.ClientSize) { Interrupt(); return; }
                Placement placement;
                regions = input.Regions;
                cards = input.Changes;
                var advice = analyzer.Commit(input, submitted, scale, out placement, null, slots, shared);
                if (advice.Tips.Length == 0) { Clear(); return; }
                if (discarded || clock() - sampled > LifetimeMs) { Interrupt(); return; }
                overlay.Update(owner.RectangleToScreen(owner.ClientRectangle), placement, advice, scale);
                if (!overlay.Visible) { Interrupt(); return; }
                Current = advice;
                displayed = sampled;
            } catch (Exception) { Interrupt(); }
            finally { committing = false; }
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
