using System;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class LocalRequestChecks {
        const string Ok="HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\n";
        const string Close="Connection: close\r\n\r\n";
        const string Chunk="Transfer-Encoding: chunked\r\n";
        static readonly string Before=SessionChecks.TimedSample(400,9);
        static readonly string After=Before.Replace(@"""items"":[]",@"""items"":[{""slot"":0,""itemID"":3084}]");

        static void Check(bool ok,string message) {
            if (!ok) throw new InvalidOperationException("本机传输："+message);
        }

        static string Length(string text,int delta=0) {
            return "Content-Length: "+(Encoding.UTF8.GetByteCount(text)+delta)+"\r\n";
        }

        static string Block(string text) {
            return Encoding.UTF8.GetByteCount(text).ToString("X")+"\r\n"+text+"\r\n";
        }

        static string Reply(int phase,string fault) {
            if (phase==0) return Ok+Length(Before)+Close+Before;
            if (phase==2) {
                int cut=After.IndexOf("芮尔",StringComparison.Ordinal)+1;
                return Ok+Chunk+Close+Block(After.Substring(0,cut))+Block(After.Substring(cut))+"0\r\n\r\n";
            }
            switch (fault) {
                case "关店时无响应":
                case "无响应头": return null;
                case "空正文停滞": return Ok+Length(Before)+"\r\n";
                case "分块停滞": return Ok+Chunk+"\r\n"+Block(Before);
                case "正文停滞": return Ok+Length(Before,1)+"\r\n"+Before;
                case "过早关闭": return Ok+Length(Before,1)+Close+Before;
                case "缺末块": return Ok+Chunk+Close+Block(Before);
                case "无长度": return Ok+Close+Before;
                case "长度冲突": return Ok+Chunk+Length(Before)+Close+Block(Before)+"0\r\n\r\n";
                case "压缩标记": return Ok+"Content-Encoding: gzip\r\n"+Length(Before)+Close+Before;
                case "重定向": return "HTTP/1.1 302 Found\r\nLocation: /other\r\n"+Length(Before)+Close+Before;
                case "暂不可用": return "HTTP/1.1 503 Unavailable\r\n"+Length(Before)+Close+Before;
                default: throw new ArgumentException();
            }
        }

        static void Flow(TestOwner owner,Bitmap image,Bitmap closed,string fault) {
            int phase=0, active=0, overlap=0, bad=0, good=0, firstFault=0;
            long sent=0, hidden=0, released=0;
            int requestPhase=0, faultSeen=0;
            int closedDuringRead=0, rejected=0;
            using (var host=new SessionHost(owner))
            using (var server=new LocalReplyServer(n=>{
                int step=Volatile.Read(ref requestPhase);
                if (step==1) Volatile.Write(ref faultSeen,1);
                if (step==1 && fault=="关店时无响应") Volatile.Write(ref closedDuringRead,1);
                return Reply(step,fault);
            })) {
                var client=new LocalRequest(server);
                using (var sampler=new SessionSampler(host,token=>{
                    if (Interlocked.Increment(ref active)!=1) Interlocked.Exchange(ref overlap,1);
                    try {
                        int step=Volatile.Read(ref phase);
                        // 即使界面在接收请求前已撤回，也须返回这次发起时的故障。
                        Volatile.Write(ref requestPhase,step);
                        if (step==1 && Interlocked.Exchange(ref firstFault,1)==0) Interlocked.Exchange(ref sent,host.Now);
                        string value=client.Read(token);
                        if (step==1 && Interlocked.Increment(ref rejected)==1) Interlocked.Exchange(ref released,host.Now);
                        if (step==1 && value!=null) Interlocked.Increment(ref bad);
                        if (step==2 && value==After && !token.IsCancellationRequested) Interlocked.Increment(ref good);
                        return value;
                    } finally { Interlocked.Decrement(ref active); }
                },()=>(Bitmap)(phase==1 && Volatile.Read(ref closedDuringRead)==1 ? closed : image).Clone(),()=>1f)) {
                    sampler.Start();
                    long start=host.Now;
                    while (true) {
                        Application.DoEvents();
                        Check(!server.Failed && !owner.ContainsFocus && host.Visible==(host.Current!=null),fault+" 状态冲突");
                        Check(bad==0 && overlap==0,fault+" 读入异常正文="+bad+" 并发="+overlap);
                        Check(host.Now-start<5000,fault+" 超时，阶段="+phase+"，请求="+server.Count);
                        if (phase==0 && host.Visible && active==0 && !host.Busy) {
                            Check(host.Current.Tips[0].Title=="心之钢",fault+" 初始出装");
                            Volatile.Write(ref phase,1);
                        } else if (phase==1 && !host.Visible) {
                            hidden=host.Now;
                            Check(faultSeen==1 && firstFault==1 && hidden-sent<750,fault+" 未及时撤回");
                            if (fault=="关店时无响应") Check(closedDuringRead==1 && hidden-sent<250,"关店等到了超时");
                            Volatile.Write(ref phase,2);
                        } else if (phase==2 && host.Visible) {
                            Check(rejected>0 && released-sent<550 && good>=2 && host.Current.Tips[0].Title=="千变者贾修",fault+" 恢复时沿用旧提示");
                            Console.WriteLine("{0} 请求={1} 撤回={2}ms 恢复={3}ms 读取退出={4}ms",fault,server.Count,hidden-sent,host.Now-hidden,released-sent);
                            return;
                        }
                        Thread.Sleep(2);
                    }
                }
            }
        }

        internal static int Run() {
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,Bounds=new Rectangle(-24000,-23000,1440,810) })
            using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var owned=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var closed=SessionChecks.Compose(owner.ClientSize,null,owned))
            using (var image=SessionChecks.Compose(owner.ClientSize,shop,owned)) {
                Check(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"必须离屏");
                owner.Show();
                foreach (string fault in new[]{"过早关闭","缺末块","无长度","长度冲突","压缩标记","重定向","暂不可用","无响应头","正文停滞","空正文停滞","分块停滞","关店时无响应"})
                    Flow(owner,image,closed,fault);
                owner.Close();
            }
            return 0;
        }
    }
}
