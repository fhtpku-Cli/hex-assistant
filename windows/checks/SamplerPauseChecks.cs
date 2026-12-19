using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    // 模拟取图或读取缩放比例的回调处理了窗口消息。回调返回时窗口可能已经恢复。
    internal static class SamplerPauseChecks {
        static void Check(bool ok,string message) {
            if (!ok) throw new InvalidOperationException("窗口中断："+message);
        }

        internal static void Run() {
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1440,810) }) {
                Check(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"测试须离屏");
                owner.Show();
                string json=SessionChecks.TimedSample(400,9);
                foreach (string change in new[]{"隐藏","缩放时隐藏","隐藏再显示","来回缩放","关停"}) {
                    long now=100;
                    int reads=0, frames=0, scales=0;
                    using (var host=new SessionHost(owner,null,()=>now))
                    using (var sampler=new SessionSampler(host,t=>{Interlocked.Increment(ref reads);return json;},()=>{
                        frames++;
                        // 进入取图时上一次读取仍有效，返回时下一次也到点了。
                        now+=190;
                        if (change=="隐藏") owner.Hide();
                        if (change=="隐藏再显示") { owner.Hide(); owner.Show(); }
                        if (change=="来回缩放") { owner.Width-=20; owner.Width+=20; }
                        if (change=="关停") host.Dispose();
                        return new Bitmap(1440,810);
                    },()=>{scales++; if (change=="缩放时隐藏") owner.Hide();return 1;})) {
                        var watch=Stopwatch.StartNew();
                        sampler.Start();
                        while (frames==0 && watch.ElapsedMilliseconds<1500) { Application.DoEvents(); Thread.Sleep(2); }
                        Check(frames==1 && scales==(change=="缩放时隐藏" ? 1 : 0),change+"继续使用了旧图");
                        if (!host.CanSample) {
                            watch.Restart();
                            while (watch.ElapsedMilliseconds<100) { Application.DoEvents(); Thread.Sleep(2); }
                            Check(Volatile.Read(ref reads)==1 && frames==1,change+"后继续读取");
                        }
                        Check(!host.Busy && !host.Visible && host.Current==null,change+"后结果仍有效");
                    }
                    owner.Show();
                }
                int calls=0,framesAfterInvalid=0;
                using (var host=new SessionHost(owner))
                using (var sampler=new SessionSampler(host,token=>Interlocked.Increment(ref calls)<=4 ? "{}" : json,()=>{
                    framesAfterInvalid++;
                    return null;
                },()=>1f)) {
                    sampler.Start();
                    while (host.Now<2500 && framesAfterInvalid==0) { Application.DoEvents(); Thread.Sleep(2); }
                    Check(Volatile.Read(ref calls)==5 && framesAfterInvalid==1,"无效响应取图或恢复失败");
                }
                // 暂停时即使消息循环尚未继续，读取者也能收到取消信号。
                using (var host=new SessionHost(owner))
                using (var entered=new ManualResetEventSlim())
                using (var notified=new ManualResetEventSlim())
                using (var sampler=new SessionSampler(host,t=>{
                    using (t.Register(()=>notified.Set())) { entered.Set(); notified.Wait(1500); }
                    return json;
                },()=>null,()=>1)) {
                    sampler.Start();
                    Check(entered.Wait(1500),"未进入读取");
                    var watch=Stopwatch.StartNew();
                    owner.Hide();
                    Check(notified.Wait(180),"仅依靠超时取消");
                    Console.WriteLine("取图和缩放时的窗口中断=5，隐藏后通知取消={0}ms",watch.ElapsedMilliseconds);
                }
                owner.Close();
            }
        }
    }
}
