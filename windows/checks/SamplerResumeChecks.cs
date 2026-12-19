using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    // 真实消息循环下的隐藏/恢复：立刻清空、旧读取不并发、迟到响应不计入新建议。
    internal static class SamplerResumeChecks {
        static void Check(bool ok,string reason) {
            if (!ok) throw new InvalidOperationException("恢复采样："+reason);
        }
        static void Pump(int ms,Func<bool> hold,string reason) {
            var watch=Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds<ms) {
                Application.DoEvents();
                Check(hold(),reason);
                Thread.Sleep(2);
            }
        }
        static void Until(Func<bool> done,string reason) {
            var watch=Stopwatch.StartNew();
            while (!done()) {
                Application.DoEvents();
                Check(watch.ElapsedMilliseconds<4000,reason);
                Thread.Sleep(2);
            }
        }
        internal static void Run() {
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1440,810) })
            using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var one=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var open=SessionChecks.Compose(owner.ClientSize,shop,one))
            using (var host=new SessionHost(owner)) {
                Check(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"必须离屏");
                owner.Show();
                string json=SessionChecks.TimedSample(400,9);
                int mode=0,active=0,overlap=0,calls=0,frames=0,old=0,second=0;
                var gates=new[]{new SemaphoreSlim(0),new SemaphoreSlim(0)};
                using (var sampler=new SessionSampler(host,token=>{
                    if (Interlocked.Increment(ref active)!=1) Interlocked.Increment(ref overlap);
                    try {
                        Interlocked.Increment(ref calls);
                        int m=Volatile.Read(ref mode);
                        if (m==1) { Interlocked.Increment(ref old); gates[0].Wait(5000); }
                        else if (m==2) Volatile.Write(ref mode,3);
                        else if (m==3) { Interlocked.Increment(ref second); gates[1].Wait(5000); Volatile.Write(ref mode,0); }
                        return json;
                    } finally { Interlocked.Decrement(ref active); }
                },()=>{
                    frames++;
                    return (Bitmap)open.Clone();
                },()=>1f)) {
                    try {
                        sampler.Start();
                        Until(()=>host.Visible && host.Current!=null,"首建议未出现");
                        string title=host.Current.Tips[0].Title;
                        Volatile.Write(ref mode,1);
                        Until(()=>Volatile.Read(ref old)==1,"慢读取未开始");
                        Check(host.Visible && host.Current!=null && active==1 && overlap==0,"慢读取前状态");
                        owner.Hide();
                        Check(!host.Visible && host.Current==null,"隐藏未立即清空");
                        int c=calls,f=frames;
                        Pump(400,()=>!host.Visible && host.Current==null && calls==c && frames==f &&
                            active==1 && Volatile.Read(ref old)==1 && Volatile.Read(ref overlap)==0,"隐藏期间出现读取或取图");
                        owner.Show();
                        Pump(300,()=>!host.Visible && host.Current==null && calls==c && frames==f &&
                            active==1 && Volatile.Read(ref overlap)==0,"旧调用未退出时并发或取图");
                        Volatile.Write(ref mode,2);
                        gates[0].Release();
                        Until(()=>Volatile.Read(ref second)==1,"第二次读取未阻住");
                        Check(!host.Visible && host.Current==null && calls==c+2 && Volatile.Read(ref overlap)==0,"仅第一份新响应却显示");
                        Pump(300,()=>!host.Visible && host.Current==null && Volatile.Read(ref second)==1 &&
                            calls==c+2 && active==1 && Volatile.Read(ref overlap)==0,"第二次读取阻塞时显示");
                        gates[1].Release();
                        Until(()=>host.Visible && host.Current!=null,"恢复未完成");
                        Check(host.Current.Tips[0].Title==title && Volatile.Read(ref overlap)==0,"恢复建议不一致");
                        for (int round=0;round<3;round++) {
                            var stale=host.Current;
                            owner.Hide();
                            Check(!host.Visible && host.Current==null,"重复隐藏未清空");
                            Pump(80,()=>!host.Visible && host.Current==null,"重复隐藏出现旧建议");
                            int seen=calls;
                            owner.Show();
                            var watch=Stopwatch.StartNew();
                            while (true) {
                                Application.DoEvents();
                                Check(host.Visible==(host.Current!=null) && !Object.ReferenceEquals(host.Current,stale),"重复恢复出现旧建议");
                                if (host.Visible && host.Current!=null) {
                                    Check(Volatile.Read(ref calls)-seen>=2,"重复恢复响应不足");
                                    break;
                                }
                                Check(watch.ElapsedMilliseconds<4000,"重复恢复超时");
                                Thread.Sleep(2);
                            }
                            Check(host.Current.Tips[0].Title==title,"重复恢复建议错位");
                        }
                        owner.Hide();
                        Pump(80,()=>!host.Visible && host.Current==null,"末次隐藏残留旧建议");
                        Check(Volatile.Read(ref overlap)==0,"出现并发读取");
                        Console.WriteLine("采样恢复：隐藏清空、迟到旧调用丢弃、双响应恢复、{0} 次隐藏恢复通过，读取={1}",3,calls);
                    } finally {
                        Volatile.Write(ref mode,0);
                        sampler.Dispose();
                        gates[0].Release();
                        gates[1].Release();
                        var stop=Stopwatch.StartNew();
                        while (Volatile.Read(ref active)!=0 && stop.ElapsedMilliseconds<2000) {
                            Application.DoEvents();
                            Thread.Sleep(2);
                        }
                        if (Volatile.Read(ref active)==0) foreach (var gate in gates) gate.Dispose();
                    }
                }
                owner.Close();
            }
        }
    }
}
