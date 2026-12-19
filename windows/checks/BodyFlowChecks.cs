using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class BodyFlowChecks {
        // 正文本身已经是合法 JSON，传输尚未结束。必须等到取消关闭流才能退出。
        sealed class Stalled : MemoryStream {
            int waiting, released;
            internal bool Waiting { get { return Volatile.Read(ref waiting)==1; } }
            internal bool Released { get { return Volatile.Read(ref released)==1; } }
            internal Stalled(byte[] bytes) : base(bytes,false) { }
            public override int Read(byte[] bytes,int index,int count) {
                int n=base.Read(bytes,index,Math.Min(3,count));
                if (n!=0) return n;
                Volatile.Write(ref waiting,1);
                lock (this) {
                    if (!Released && !Monitor.Wait(this,2500)) throw new IOException();
                }
                return 0;
            }
            protected override void Dispose(bool disposing) {
                if (disposing) lock (this) { Volatile.Write(ref released,1); Monitor.PulseAll(this); }
                base.Dispose(disposing);
            }
        }

        static void Check(bool ok,string message) {
            if (!ok) throw new InvalidOperationException("正文流："+message);
        }

        internal static void Run() {
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,Bounds=new Rectangle(-24000,-23000,1440,810) })
            using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var owned=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var open=SessionChecks.Compose(owner.ClientSize,shop,owned)) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"必须离屏");
                owner.Show();
                string json=SessionChecks.TimedSample(400,9);
                var old=Encoding.UTF8.GetBytes(json);
                var bought=Encoding.UTF8.GetBytes(json.Replace("\"items\":[]","\"items\":[{\"slot\":0,\"itemID\":3084}]"));
                foreach (string fault in new[]{"长度不符","非成功状态","超长","未结束"}) {
                    int stage=0, completed=0, active=0, overlap=0;
                    var block=new Stalled(old);
                    using (var host=new SessionHost(owner))
                    using (var sampler=new SessionSampler(host,token=>{
                        if (Interlocked.Increment(ref active)!=1) Interlocked.Exchange(ref overlap,1);
                        try {
                            int current=Volatile.Read(ref stage);
                            if (current==1) {
                                if (fault=="未结束") return ResponseBody.Read(block,200,-1,token);
                                if (fault=="超长") return ResponseBody.Read(new MemoryStream(old,false),200,long.MaxValue,token);
                                return ResponseBody.Read(new MemoryStream(old,false),fault=="长度不符" ? 200 : 503,
                                    fault=="长度不符" ? old.Length+1 : old.Length,token);
                            }
                            var bytes=current==0 ? old : bought;
                            string text=ResponseBody.Read(new MemoryStream(bytes,false),200, current==0 ? -1 : bytes.Length,token);
                            if (current==2 && text!=null) Interlocked.Increment(ref completed);
                            return text;
                        } finally { Interlocked.Decrement(ref active); }
                    },()=>(Bitmap)open.Clone(),()=>1f)) {
                        sampler.Start();
                        long start=host.Now;
                        while (true) {
                            Application.DoEvents();
                            Check(host.Now-start<5000 && !owner.ContainsFocus && host.Visible==(host.Current!=null),fault+" 超时或显隐");
                            if (stage==0 && host.Visible) {
                                Check(host.Current.Tips[0].Title=="心之钢",fault+" 首件");
                                Volatile.Write(ref stage,1); start=host.Now;
                            } else if (stage==1 && !host.Visible) {
                                if (fault=="未结束") Check(block.Waiting && host.Now-start<1500,"未打断阻塞");
                                Volatile.Write(ref stage,2);
                            } else if (stage==2 && host.Visible) {
                                Check(completed>=2 && host.Current.Tips[0].Title=="千变者贾修" && overlap==0,fault+" 复用迟到数据");
                                if (fault=="未结束") Check(block.Released,"未关闭挂起流");
                                Console.WriteLine("正文流 {0}：撤回并重新确认，恢复响应={1}，总计={2}ms",fault,completed,host.Now-start);
                                break;
                            }
                            Thread.Sleep(2);
                        }
                    }
                    block.Dispose();
                }
                owner.Close();
            }
        }
    }
}
