using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    // 只在本机离屏自绘验证：慢候选池回调不能卡住基础比较，不得重复查询或回填旧结果。
    internal static class SlowPoolChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("慢候选池：" + message);
        }

        static void WaitFor(SessionHost host, Stopwatch watch, long limitMs, Func<bool> done) {
            while (!done() && watch.ElapsedMilliseconds < limitMs) {
                Application.DoEvents();
                host.Poll();
                if (!done()) Thread.Sleep(2);
            }
        }

        static void ExpectBase(SessionHost host, string[] names, string label) {
            Check(host.Visible && host.Current != null, label + " 未显示基础建议");
            Check(host.Current.Tips.Length == 3 &&
                host.Current.Tips.Select(t => t.Title).SequenceEqual(names), label + " 基础三张不符");
            Check(host.Current.Refresh == "" && host.Current.Tips.All(t => t.Label != "可刷新"),
                label + " 不应含追刷");
        }

        static void RunCase(TestOwner owner, string json, Bitmap panel, Bitmap zero, bool separate, string target) {
            string label = separate ? "三栏逐栏" : "三栏共享";
            string[] names = { "火上浇油", "循环往复", "坦克引擎" };
            long now = 0;
            int calls = 0, timedOut = 0;
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var exited = new ManualResetEvent(false)) {
                Action begin = delegate {
                    if (Interlocked.Increment(ref calls) != 1) return;
                    entered.Set();
                    try {
                        if (!release.WaitOne(2000)) Interlocked.Exchange(ref timedOut, 1);
                    } finally {
                        release.Set();
                        exited.Set();
                    }
                };
                Func<Snapshot, string[][]> slots = null;
                Func<Snapshot, string[]> shared = null;
                if (separate) {
                    slots = delegate(Snapshot state) {
                        begin();
                        return new[] { new[] { target }, null, null };
                    };
                } else {
                    shared = delegate(Snapshot state) {
                        begin();
                        return new[] { target };
                    };
                }
                using (var host = new SessionHost(owner, slots, () => now, shared)) {
                    Action<Bitmap> submit = delegate(Bitmap image) {
                        now += 100;
                        using (var scene = SessionChecks.Compose(owner.ClientSize, image, zero)) {
                            Check(host.Submit(json, "slow-pool", scene, 1f, now - 20, now), label + " 帧未接收");
                        }
                    };
                    try {
                        submit(panel);
                        SessionChecks.Drain(host);
                        Check(calls == 0 && !host.Visible && host.Current == null, label + " 首帧提前查询或显示");

                        submit(panel);
                        var first = Stopwatch.StartNew();
                        WaitFor(host, first, 1000, () => entered.WaitOne(0) && host.Current != null && host.Current.Tips.Length == 3);
                        Check(entered.WaitOne(0) && host.Current != null && host.Current.Tips.Length == 3 &&
                            first.ElapsedMilliseconds < 1000, label + " 1秒内未 Poll 到基础三张");
                        ExpectBase(host, names, label);
                        Check(!exited.WaitOne(0) && !release.WaitOne(0), label + " 基础建议出现时回调并未等待");

                        submit(panel);
                        SessionChecks.Drain(host);
                        ExpectBase(host, names, label + " 同图");
                        Check(calls == 1, label + " 等待中又开启了查询");
                        Check(!exited.WaitOne(0) && !release.WaitOne(0), label + " 同图提交后回调被提前释放");
                        Check(timedOut == 0, label + " 回调触发了2秒超时");

                        release.Set();
                        Check(exited.WaitOne(1000), label + " 释放后回调未退出");
                        Check(timedOut == 0, label + " 2秒保护提前触发");
                        SessionChecks.Drain(host);
                        var settle = Stopwatch.StartNew();
                        while (settle.ElapsedMilliseconds < 200) {
                            Application.DoEvents();
                            host.Poll();
                            ExpectBase(host, names, label + " 释放后");
                            Thread.Sleep(2);
                        }
                        ExpectBase(host, names, label + " 释放后");
                        Check(calls == 1, label + " 旧查询返回后自动重试");

                        submit(panel);
                        SessionChecks.Drain(host);
                        Check(calls == 2 && host.Current != null && host.Current.Refresh.Contains(target),
                            label + " 新稳定帧未恢复查询");
                        Check(host.Visible && host.Current.Tips.Length == 3 &&
                            host.Current.Tips.Any(t => t.Label == "可刷新"), label + " 恢复后的追刷未显示");
                    } finally {
                        release.Set();
                        if (entered.WaitOne(0)) exited.WaitOne(2000);
                    }
                }
            }
        }

        // 先让一轮正常追刷出现。下一次查询开始后，输入不能被当成识别中的重复帧。
        static void DuringQuery(TestOwner owner,string json,Bitmap panel,Bitmap zero,string action) {
            long now=0;
            int calls=0;
            using (var scene=SessionChecks.Compose(owner.ClientSize,panel,zero))
            using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var store=SessionChecks.Compose(owner.ClientSize,shop,zero))
            using (var started=new ManualResetEvent(false))
            using (var release=new ManualResetEvent(false))
            using (var ended=new ManualResetEvent(false))
            using (var host=new SessionHost(owner,null,()=>now,s=>{
                if (Interlocked.Increment(ref calls)==2) {
                    started.Set();
                    try { if (!release.WaitOne(2000)) return null; }
                    finally { ended.Set(); }
                }
                return new[]{"不动如山"};
            })) {
                Action<Bitmap> send=image=>{
                    now+=60;
                    Check(host.Submit(json,"switch",image,1,now,now),action+" 漏帧");
                };
                try {
                    send(scene); SessionChecks.Drain(host);
                    send(scene); SessionChecks.Drain(host);
                    Check(host.Visible && host.Current.Refresh.Contains("不动如山"),action+" 初始追刷");
                    send(scene);
                    var wait=Stopwatch.StartNew();
                    while (host.Scanning && wait.ElapsedMilliseconds<1000) { host.Poll(); Thread.Sleep(1); }
                    Check(host.Busy && started.WaitOne(500) && !ended.WaitOne(0),action+" 未进入后台查询");
                    if (action=="商店") {
                        send(store);
                        Check(!host.Visible,action+" 未立即撤下");
                        SessionChecks.Drain(host);
                        Check(!host.Visible,action+" 首帧提前显示");
                        send(store); SessionChecks.Drain(host);
                        Check(host.Visible && host.Current.Tips.Length==1,action+" 第二帧未显示");
                    } else if (action=="原排") {
                        send(scene); SessionChecks.Drain(host);
                        Check(host.Visible && host.Current.Refresh=="" && host.Current.Tips.Length==3,"重复帧未独立处理");
                    } else {
                        if (action=="到期") { now+=751; host.Poll(); }
                        if (action=="中断") host.Interrupt();
                        if (action=="销毁") host.Dispose();
                        if (action=="独立关窗") host.ReceiveFrame(null,0,store,1,++now);
                        Check(!host.Visible && host.Current==null,action+" 未立即撤回");
                    }
                    var current=host.Current;
                    Check(calls==2 && !ended.WaitOne(0),action+" 重叠查询或回调等待超时");
                    release.Set();
                    Check(ended.WaitOne(1000),action+" 未结束");
                    wait.Restart();
                    while (wait.ElapsedMilliseconds<110) {
                        host.Poll();
                        Check(current==host.Current && host.Visible==(current!=null),action+" 回填了旧结果");
                        Thread.Sleep(2);
                    }
                } finally {
                    release.Set();
                    if (started.WaitOne(0)) ended.WaitOne(2000);
                }
            }
        }

        // 用系统时钟和自动采样器跑完整切店。直到装备建议可见才允许查询返回。
        static void SwitchToShop(TestOwner owner,Bitmap cards,Bitmap shop) {
            string json=SessionChecks.TimedSample(400,9);
            int calls=0, ui=Thread.CurrentThread.ManagedThreadId;
            long open=-1, hide=-1, display=-1;
            using (var release=new ManualResetEvent(false))
            using (var finished=new ManualResetEvent(false))
            using (var host=new SessionHost(owner,null,null,state=>{
                if (Thread.CurrentThread.ManagedThreadId==ui) return null;
                Interlocked.Increment(ref calls);
                try { return release.WaitOne(4000) ? new[]{"不动如山"} : null; }
                finally { finished.Set(); }
            }))
            using (var sampler=new SessionSampler(host,token=>json,
                ()=>(Bitmap)(open<0 ? cards : shop).Clone(),()=>1f)) {
                try {
                    sampler.Start();
                    while (host.Now<4500) {
                        Application.DoEvents();
                        Check(!owner.ContainsFocus && host.Visible==(host.Current!=null),"自动切店焦点或显隐错误");
                        if (host.Visible) {
                            Check(host.Current.Refresh=="","刷新目标残留");
                            if (open<0) {
                                ExpectBase(host,new[]{"火上浇油","循环往复","坦克引擎"},"自动切店");
                                Check(Volatile.Read(ref calls)==1,"基础建议未经过后台查询");
                                open=host.Now;
                            } else if (host.Current.Tips.Length==1) {
                                Check(host.Current.Tips[0].Title=="心之钢","商店目标错误");
                                display=host.Now;
                                break;
                            } else Check(hide<0,"重新显示旧牌");
                        } else if (open>=0 && hide<0) hide=host.Now;
                        Thread.Sleep(2);
                    }
                    Check(display>=0 && hide>=0 && !finished.WaitOne(0) && calls==1,"查询阻塞切店或重叠");
                    release.Set();
                    Check(finished.WaitOne(1000),"商店显示后未释放查询");
                    while (host.Now-display<220) {
                        Application.DoEvents();
                        Check(host.Visible && host.Current.Tips.Length==1 && host.Current.Tips[0].Title=="心之钢" &&
                            host.Current.Refresh=="","释放后覆盖了商店建议");
                        Thread.Sleep(2);
                    }
                    Console.WriteLine("查询等待中 自动采样首排={0}ms 撤回={1}ms 装备={2}ms",open,hide-open,display-open);
                } finally {
                    release.Set();
                    if (Volatile.Read(ref calls)>0) finished.WaitOne(1000);
                }
            }
        }

        internal static void Run() {
            string json = AnalysisChecks.Sample("芮尔");
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
                Bounds = new Rectangle(-24000, -23000, 1440, 810) })
            using (var cards = RegionReaderChecks.Draw(960, 380, 32, false, "选择强化",
                "火上浇油|循环往复|坦克引擎", "金色刷新2次|刷新0次|刷新0次", ""))
            using (var sharedCards = RegionReaderChecks.Draw(960, 380, 32, false, "选择强化",
                "火上浇油|循环往复|坦克引擎", "可刷新|已刷新|可刷新", "剩余刷新2次"))
            using (var zero = RegionReaderChecks.Draw(640, 120, 32, false, "已选强化0")) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "宿主必须离屏");
                owner.Show();
                RunCase(owner, json, cards, zero, true, "巨像的勇气");
                RunCase(owner, json, sharedCards, zero, false, "不动如山");
                foreach (var action in new[]{"原排","商店","独立关窗","到期","中断","销毁"})
                    DuringQuery(owner,json,sharedCards,zero,action);
                using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
                using (var row=SessionChecks.Compose(owner.ClientSize,sharedCards,zero))
                using (var store=SessionChecks.Compose(owner.ClientSize,shop,zero))
                    SwitchToShop(owner,row,store);
                owner.Close();
            }
            Console.WriteLine("慢候选池查询：三栏逐栏与共享均先显示基础三张，等待中不重复查询，旧结果不回填，新稳定帧恢复查询，另测等待期间六种转场");
        }
    }
}
