using System;
using System.Drawing;

namespace HexAssistant {
    // 两路输入都由自有窗体线程投递。无队列、无原图和原始响应缓存。
    internal sealed class SessionInput : IDisposable {
        SessionHost host;
        Player waiting;
        long received;

        internal SessionInput(SessionHost host) {
            if (host == null) throw new ArgumentNullException("host");
            this.host = host;
            host.Interrupted += Forget;
        }

        void Forget() { waiting = null; }

        internal bool Response(string json,long stamp) {
            if (host == null) return false;
            waiting = host.Receive(json,stamp);
            received = stamp;
            return waiting != null;
        }

        internal bool Frame(Bitmap image,float dpi,long stamp) {
            if (host == null) return false;
            var player = waiting;
            Forget();
            return host.ReceiveFrame(player,received,image,dpi,stamp);
        }

        public void Dispose() {
            if (host == null) return;
            host.Interrupted -= Forget;
            Forget();
            host.RejectInput();
            host = null;
        }
    }
}
