using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class SamplerFaultChecks {
        static void Check(bool ok,string message) {
            if (!ok) throw new InvalidOperationException("采样故障："+message);
        }

        static void Until(Func<bool> done,string reason,SessionHost hidden=null) {
            var watch=Stopwatch.StartNew();
            do {
                Application.DoEvents();
                if (hidden!=null) Check(!hidden.Visible && hidden.Current==null,reason);
                if (done()) return;
                Check(watch.ElapsedMilliseconds<4000,reason);
                Thread.Sleep(2);
            } while (true);
        }

        internal static void Run() {
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1440,810) })
            using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var one=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var open=SessionChecks.Compose(owner.ClientSize,shop,one))
            using (var closed=SessionChecks.Compose(owner.ClientSize,null,one))
            using (var host=new SessionHost(owner)) {
                Check(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"必须离屏");
                owner.Show();
                string json=SessionChecks.TimedSample(400,9);
                int mode=0, active=0, concurrent=0, calls=0, entered=0, cancelled=0;
                var frames=new List<Bitmap>();
                bool shopping=true;
                var slowRead=new Stopwatch();
                // 各次阻塞独立放行，即使取消后读取者仍可返回看似正常的旧数据。
                var gates=new[]{null,new ManualResetEventSlim(),new ManualResetEventSlim(),new ManualResetEventSlim()};
                using (var sampler=new SessionSampler(host,token=>{
                    if (Interlocked.Increment(ref active)!=1) Interlocked.Increment(ref concurrent);
                    try {
                        Interlocked.Increment(ref calls);
                        int current=Volatile.Read(ref mode);
                        if (current==-1) { Volatile.Write(ref mode,2); return json; }
                        if (current==-2) { Volatile.Write(ref mode,0); throw new InvalidOperationException(); }
                        if (current>0) {
                            if (current==1) slowRead.Start();
                            using (token.Register(()=>Volatile.Write(ref cancelled,current))) {
                                Volatile.Write(ref entered,current);
                                gates[current].Wait(5000);
                            }
                        }
                        return json;
                    } finally { Interlocked.Decrement(ref active); }
                },()=>{
                    var image=(Bitmap)(shopping ? open : closed).Clone();
                    frames.Add(image);
                    return image;
                },()=>1f)) {
                    try {
                        sampler.Start();
                        Until(()=>host.Visible && !host.Busy,"首店未显示");
                        Volatile.Write(ref mode,1);
                        Until(()=>Volatile.Read(ref entered)==1,"慢读取未开始");
                        Check(host.Visible,"慢读取前已撤回");
                        shopping=false;
                        int count=calls, before=frames.Count;
                        Until(()=>!host.Visible && host.Current==null,"关店未撤回");
                        // 关店本身也会取消读取。用实际耗时判断撤回是否早于超时。
                        Check(frames.Count>before && slowRead.ElapsedMilliseconds<220,"关店依赖超时");
                        Until(()=>Volatile.Read(ref cancelled)==1,"关店未取消慢读取",host);
                        Check(count==calls && active==1,"旧调用未退出就重试");

                        // 先只给一份有效新响应，再卡住一份，期间不能用过期响应凑够两帧。
                        shopping=true;
                        Volatile.Write(ref mode,-1);
                        gates[1].Set();
                        Until(()=>Volatile.Read(ref entered)==2,"复用超时响应或未重试",host);
                        Until(()=>Volatile.Read(ref cancelled)==2,"超时响应被当作第二帧",host);
                        Volatile.Write(ref mode,-2);
                        gates[2].Set();
                        Until(()=>host.Visible && !host.Busy,"超时和读取异常后未恢复");
                        Volatile.Write(ref mode,3);
                        Until(()=>Volatile.Read(ref entered)==3,"末次读取未开始");
                        Check(host.Visible && !owner.ContainsFocus,"停用前不可见或抢焦点");
                        count=calls; before=frames.Count;
                        sampler.Dispose();
                        Check(!host.Visible && host.Current==null,"停用未同步撤回");
                        Until(()=>Volatile.Read(ref cancelled)==3,"未取消读取",host);
                        gates[3].Set();
                        long end=host.Now+800;
                        Until(()=>host.Now>end && active==0 && !host.Busy,"停用后回填",host);
                        Check(count==calls && before==frames.Count && concurrent==0,"停用后继续采样或并发读取");
                        foreach (var image in frames) {
                            try { using (Graphics.FromImage(image)) { } }
                            catch (ArgumentException) { continue; }
                            throw new Exception("取图位图未释放");
                        }
                        Console.WriteLine("采样故障：关店先于超时、拒绝迟到响应、异常恢复、停用取消通过，读取={0} 已释放={1}",calls,frames.Count);
                    } finally {
                        sampler.Dispose();
                        for (int i=1;i<gates.Length;i++) gates[i].Set();
                        if (active==0) for (int i=1;i<gates.Length;i++) gates[i].Dispose();
                    }
                }
                owner.Close();
            }
        }
    }
}
