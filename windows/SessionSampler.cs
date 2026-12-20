using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Timer = System.Windows.Forms.Timer;

namespace HexAssistant {
    // 自有窗口的消息循环驱动。读取者在后台执行，取图在窗体线程执行并转交位图所有权。
    // 输入源由宿主提供，不在这里定位外部窗口或访问网络。
    internal sealed class SessionSampler : IDisposable {
        const int Period = 175, SelectionPeriod = 145, ConfirmPeriod = 80, ProbePeriod = 45, Deadline = 250;
        readonly Timer timer = new Timer { Interval = 15 };
        readonly SessionHost host;
        readonly SessionInput input;
        readonly Func<CancellationToken,string> read;
        readonly Func<Bitmap> frame;
        readonly Func<float> dpi;
        Task<string> request;
        CancellationTokenSource cancel;
        Task draining;
        long started, nextRead, nextFrame;
        int confirmations, pickReads;
        bool stopped, interrupted, ticking;

        internal SessionSampler(SessionHost host, Func<CancellationToken,string> read, Func<Bitmap> frame, Func<float> dpi) {
            if (host == null || read == null || frame == null || dpi == null) throw new ArgumentNullException();
            this.host = host;
            this.read = read;
            this.frame = frame;
            this.dpi = dpi;
            input = new SessionInput(host);
            host.Interrupted += Invalidate;
            timer.Tick += Tick;
        }

        internal void Start() {
            if (stopped || host.Stopped) throw new ObjectDisposedException("SessionSampler");
            if (timer.Enabled) return;
            timer.Start();
            Tick(null,EventArgs.Empty);
        }

        void Invalidate() {
            interrupted = true;
            confirmations = pickReads = 0;
            if (request == null) return;
            var source = cancel;
            // 取消通知可能执行读取方注册的回调。让它在后台完成，立即解除对原响应的引用。
            var cancelled = Task.Run(() => { try { source.Cancel(); } catch (AggregateException) { } });
            draining = Task.WhenAll(request,cancelled).ContinueWith(done => source.Dispose(),TaskScheduler.Default);
            request = null;
            cancel = null;
        }

        bool Begin(long now) {
            if (request != null || (draining != null && !draining.IsCompleted)) return false;
            draining = null;
            started = now;
            nextRead = now + (host.Selecting ? SelectionPeriod : Period);
            cancel = new CancellationTokenSource(Deadline);
            var token = cancel.Token;
            var source = read;
            request = Task.Run(() => {
                try {
                    token.ThrowIfCancellationRequested();
                    string value = source(token);
                    return token.IsCancellationRequested ? null : value;
                } catch (Exception) { return null; }
            });
            return true;
        }

        void Capture(long responseStamp = -1) {
            if (stopped || !host.CanSample) return;
            // 取图回调可能处理窗体消息。即使回调结束时尺寸和可见性已恢复，也要丢掉跨过中断的图。
            interrupted = false;
            long stamp = host.Now;
            nextFrame = stamp + ProbePeriod;
            using (var image = frame()) {
                if (stopped || interrupted || !host.CanSample) return;
                float scale = image == null ? 0 : dpi();
                if (stopped || interrupted) return;
                // 取图和 DPI 读取也可能阻塞，过期后不能把读图前的时刻当作完成时间。
                if (!host.CanSample || host.Now-(responseStamp < 0 ? stamp : responseStamp) > Deadline) {
                    host.RejectInput();
                    return;
                }
                input.Frame(image,scale,stamp);
            }
        }

        void Tick(object sender, EventArgs args) {
            if (stopped || ticking) return;
            if (host.Stopped) { Dispose(); return; }
            if (!host.CanSample) { Invalidate(); return; }
            ticking = true;
            try {
                long now = host.Now;
                if (request != null) {
                    if (now < started || now-started > Deadline || cancel.IsCancellationRequested) {
                        host.RejectInput();
                        return;
                    }
                    if (request.IsCompleted) {
                        string body = request.Result;
                        request = null;
                        cancel.Dispose();
                        cancel = null;
                        if (String.IsNullOrEmpty(body)) { host.RejectInput(); return; }
                        // 从开始读取计时，后台排队和读取耗时也计入新鲜度。
                        if (input.Response(body,started)) {
                            Capture(started);
                            // 若读取已用完一个周期，取图结束后直接启动下一次。仍只允许一份在途响应。
                            long finished = host.Now;
                            if (!stopped && !interrupted && host.CanSample && finished >= nextRead) Begin(finished);
                        }
                        return;
                    }
                }
                // 首次定位后加快确认。若首图期间又来过画面，仍需两次全新响应。
                // 没有可用建议时也只提前两次，显示后恢复常规周期。
                bool confirm = host.Confirming && !host.Scanning && confirmations < 2 && now-started >= ConfirmPeriod;
                // 选中标记可能很短。看到标记后至多提前两次，独立帧仍不能充当选中依据。
                bool waiting = host.AwaitingPick;
                if (!waiting) pickReads = 0;
                bool pick = waiting && !host.Scanning && pickReads < 2 && now-started >= ConfirmPeriod;
                if (request == null && (confirm || pick || now >= nextRead)) {
                    if (!Begin(now)) return;
                    if (confirm) confirmations++;
                    if (pick) pickReads++;
                }
                // 两次读取之间只检查撤回，独立画面不生成推荐、不延长上一次显示。
                // 第一份有效画面和下一份响应之间也检查变化，防止换回原牌时误认连续。
                // 在发起读取的同一时刻避免占用即将配给该响应的画面时间戳。
                if (host.Now >= nextFrame && (host.Visible || host.Busy || (host.Confirming && now > started))) Capture();
            } catch (Exception) {
                if (!stopped) host.RejectInput();
            } finally { ticking = false; }
        }

        public void Dispose() {
            if (stopped) return;
            stopped = true;
            timer.Dispose();
            host.Interrupted -= Invalidate;
            Invalidate();
            input.Dispose();
        }
    }
}
