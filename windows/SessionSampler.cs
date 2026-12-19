using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Timer = System.Windows.Forms.Timer;

namespace HexAssistant {
    // 自有窗口的消息循环驱动。读取者在后台执行，取图在窗体线程执行并转交位图所有权。
    // 输入源由宿主提供，不在这里定位外部窗口或访问网络。
    internal sealed class SessionSampler : IDisposable {
        const int Period = 175, SelectionPeriod = 145, ProbePeriod = 45, Deadline = 250;
        readonly Timer timer = new Timer { Interval = 15 };
        readonly SessionHost host;
        readonly SessionInput input;
        readonly Func<CancellationToken,string> read;
        readonly Func<Bitmap> frame;
        readonly Func<float> dpi;
        Task<string> request;
        CancellationTokenSource cancel;
        long started, nextRead, nextFrame;
        bool stopped, invalid, ticking;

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
            if (request != null) invalid = true;
        }

        void Begin(long now) {
            invalid = false;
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
        }

        void Capture(long responseStamp = -1) {
            long stamp = host.Now;
            nextFrame = stamp + ProbePeriod;
            using (var image = frame()) {
                if (stopped) return;
                float scale = image == null ? 0 : dpi();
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
                bool captured = false;
                if (request != null) {
                    // 超时立即撤回，旧调用退出前绝不并发重试。窗口变化也会使途中响应失效。
                    if (!invalid && (now < started || now-started > Deadline || cancel.IsCancellationRequested)) {
                        invalid = true;
                        host.RejectInput();
                    }
                    if (request.IsCompleted) {
                        string body = request.Result;
                        request = null;
                        cancel.Dispose();
                        cancel = null;
                        if (!invalid) {
                            if (String.IsNullOrEmpty(body)) host.RejectInput();
                            else {
                                // 从开始读取计时，后台排队和读取耗时也计入新鲜度。
                                input.Response(body,started);
                                captured = true;
                                Capture(started);
                            }
                        }
                    }
                }
                if (!stopped && request == null && host.Now >= nextRead) Begin(host.Now);
                // 两次读取之间只检查撤回，独立画面不生成推荐、不延长上一次显示。
                if (!stopped && !captured && host.Now >= nextFrame && (host.Visible || host.Busy)) Capture();
            } catch (Exception) {
                if (!stopped) host.RejectInput();
            } finally { ticking = false; }
        }

        public void Dispose() {
            if (stopped) return;
            stopped = true;
            timer.Dispose();
            host.Interrupted -= Invalidate;
            input.Dispose();
            if (request != null) {
                var source = cancel;
                // 取消回调由读取方提供，不让它拖住窗体线程。
                var cancelled = Task.Run(() => { try { source.Cancel(); } catch (AggregateException) { } });
                Task.WhenAll(request,cancelled).ContinueWith(done => source.Dispose(),TaskScheduler.Default);
                request = null;
                cancel = null;
            }
        }
    }
}
