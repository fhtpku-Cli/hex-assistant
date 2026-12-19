using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace HexAssistant {
    // 仅在独立测试命令中绑定回环地址。串行处理，故障响应也不记录请求和正文。
    internal sealed class LocalReplyServer : IDisposable {
        readonly TcpListener listener=new TcpListener(IPAddress.Loopback,0);
        readonly Func<int,string> reply;
        readonly Thread worker;
        readonly object gate=new object();
        TcpClient active;
        int count;
        volatile bool failed, stopping;
        internal int Port { get; private set; }
        internal int Count { get { return Volatile.Read(ref count); } }
        internal bool Failed { get { return failed; } }

        internal LocalReplyServer(Func<int,string> response) {
            reply=response;
            try {
                listener.Start();
                Port=((IPEndPoint)listener.LocalEndpoint).Port;
                worker=new Thread(Run) { IsBackground=true };
                worker.Start();
            } catch { listener.Stop(); throw; }
        }

        void Run() {
            try {
                while (!stopping) using (var client=listener.AcceptTcpClient()) {
                    lock (gate) {
                        if (stopping) return;
                        active=client;
                    }
                    try { Handle(client.GetStream()); }
                    catch (IOException) { /* 对端取消时连接可能已关闭。 */ }
                    finally { lock (gate) active=null; }
                }
            } catch (Exception) { if (!stopping) failed=true; }
        }

        void Handle(NetworkStream stream) {
            stream.WriteTimeout=2000;
            var watch=Stopwatch.StartNew();
            byte[] bytes=new byte[8192];
            int size=0;
            while (true) {
                long left=2000-watch.ElapsedMilliseconds;
                if (left<=0 || size==bytes.Length) { failed=true; return; }
                stream.ReadTimeout=(int)left;
                int n=stream.Read(bytes,size,bytes.Length-size);
                if (n==0) return;
                size+=n;
                if (size>=4 && bytes[size-4]==13 && bytes[size-3]==10 && bytes[size-2]==13 && bytes[size-1]==10) break;
            }
            var lines=Encoding.ASCII.GetString(bytes,0,size-4).Split(new[]{"\r\n"},StringSplitOptions.None);
            if (lines[0]!="GET /sample HTTP/1.1" || lines.Length>65 || lines.Skip(1).Any(Forbidden)) {
                failed=true; return;
            }
            string text=reply(Interlocked.Increment(ref count));
            if (text!=null) {
                var data=Encoding.UTF8.GetBytes(text);
                stream.Write(data,0,data.Length);
                if (text.Contains("\r\nConnection: close\r\n")) return;
            }
            // 未发完整响应时等待对端关闭。超过两秒不能继续占住串行服务。
            stream.ReadTimeout=2000;
            if (stream.ReadByte()!=-1) failed=true;
        }

        static bool Forbidden(string line) {
            int end=line.IndexOf(':');
            if (end<=0 || line.Take(end).Any(Char.IsWhiteSpace)) return true;
            string name=line.Substring(0,end).ToLowerInvariant();
            return name=="cookie" || name=="cookie2" || name=="authorization" || name=="via" ||
                name=="forwarded" || name.StartsWith("proxy-") || name.StartsWith("x-forwarded-");
        }

        public void Dispose() {
            stopping=true;
            listener.Stop();
            lock (gate) if (active!=null) active.Close();
            if (!worker.Join(5000) || failed) throw new InvalidOperationException("本机响应服务异常");
        }
    }
}
