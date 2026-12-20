using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    // 选牌、开店和关店按真实时间切换。请求开始时拍下背包状态，返回时画面可能已跨幕。
    internal static class ShopTimingChecks {
        static readonly string[] First = {"吵闹鬼","急救用具","防护面纱"};
        static readonly string[] Next = {"吞噬灵魂","循环往复","坦克引擎"};

        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("独立计时：" + message);
        }

        static bool RunOne(TestOwner owner, OwnedGrid grid, int delay, int offset, int duration, int slot,
                           Bitmap open, Bitmap mark, Bitmap quiet, Bitmap shop, Bitmap later) {
            string json=SessionChecks.TimedSample(400,9), bought=json.Replace("\"items\":[]","\"items\":[{\"slot\":0,\"itemID\":3084}]");
            long click=-1, buy=-1, close=-1, hide=-1, opened=-1, updated=-1, gone=-1, withdrawn=-1;
            int active=0, overlap=0, samples=0, marked=0;
            Snapshot seen=null;
            using (var host=new SessionHost(owner,null,null,null,grid))
            using (var sampler=new SessionSampler(host,token=>{
                if (Interlocked.Increment(ref active)!=1) Interlocked.Increment(ref overlap);
                try {
                    bool changed=Interlocked.Read(ref buy)>=0;
                    if (delay>0) token.WaitHandle.WaitOne(delay);
                    return changed ? bought : json;
                } finally { Interlocked.Decrement(ref active); }
            },()=>{
                long now=host.Now;
                Bitmap image=click<0 || now<click ? open : now-click<duration ? mark :
                    close<0 ? shop : now-close<210 ? quiet : later;
                samples++;
                if (image==mark) marked++;
                return (Bitmap)image.Clone();
            },()=>1f)) {
                host.CardsConfirmed += s=>{seen=s;};
                sampler.Start();
                while (host.Now<6500) {
                    Application.DoEvents();
                    long now=host.Now;
                    Check(host.Visible==(host.Current!=null) && !owner.ContainsFocus,"显隐或焦点");
                    string title=host.Visible ? host.Current.Tips[0].Title : "";
                    if (click<0 && host.Visible) {
                        Check(host.Current.Tips.Select(t=>t.Title).SequenceEqual(First),"首排卡名");
                        click=now+offset; seen=null;
                    }
                    if (click>=0 && now>=click) {
                        if (hide<0 && !host.Visible) hide=now-click;
                        if (hide>=0 && host.Visible) {
                            Check(duration>0,"缺少两帧选中标记却沿用了同图名称");
                            Check(title!=First[0],"旧排重新出现");
                        }
                        if (buy<0 && title=="心之钢") {
                            Check(hide>=0 && now>=click+duration && host.Current.Tips.Length==1,"商店提前出现");
                            opened=now-click-duration;
                            Interlocked.Exchange(ref buy,now);
                        }
                        if (buy>=0 && withdrawn<0 && !host.Visible) withdrawn=now-buy;
                        if (withdrawn>=0) Check(title!="心之钢","购买后旧建议重新出现");
                        if (buy>=0 && title=="千变者贾修" && close<0) {
                            Check(withdrawn>=0 && host.Current.Tips.Length==1,"背包更新时未先撤下");
                            updated=now-buy; close=now;
                        }
                        if (close>=0 && gone<0 && !host.Visible) gone=now-close;
                        if (gone>=0 && host.Visible) {
                            Check(now>=close+210 && host.Current.Tips.Select(t=>t.Title).SequenceEqual(Next),"关店后残留");
                            break;
                        }
                        if (buy<0 && now-click>2050) break;
                    }
                    Thread.Sleep(2);
                }
                Check(Volatile.Read(ref overlap)==0,"出现并发请求");
                bool ok=duration==0 ? hide>=0 && marked==0 && !host.Visible && seen==null :
                    gone>=0 && host.Visible && seen!=null && seen.FirstPickObserved &&
                    seen.Chosen.SequenceEqual(new[]{First[slot]}) && seen.Player.Items.Contains(3084) &&
                    host.Current.Tips[0].Reason.Contains("300生命");
                Console.WriteLine("延迟={0} 偏移={1} 标记={2} 槽={3} 取图={4} 动画帧={5} 撤卡={6} 开店={7} 撤旧装={8} 新装={9} 关店={10} 通过={11}",
                    delay,offset,duration,slot+1,samples,marked,hide,opened,withdrawn,updated,gone,ok);
                return ok;
            }
        }

        // 保留真实消息循环，单独固定时间。独立标记、第一份完整名单都不能代替第二份确认。
        static void Boundaries(TestOwner owner, OwnedGrid grid, Bitmap open) {
            string json=SessionChecks.TimedSample(400,9);
            using (var leading=SharedFlowChecks.Scene(First,0,false))
            using (var mark=SharedFlowChecks.Scene(First,0,false,First[0]))
            using (var shop=SharedFlowChecks.Scene(null,-1,true,First[0]))
            foreach (bool complete in new[]{false,true}) {
                long now=1000, image=-1;
                int calls=0;
                Bitmap scene=open;
                using (var host=new SessionHost(owner,null,()=>now,null,grid))
                using (var sampler=new SessionSampler(host,t=>{Interlocked.Increment(ref calls);return json;},
                    ()=>{ image=now;return (Bitmap)scene.Clone(); },()=>1f)) {
                    Action<int,int,bool,bool> step=(stamp,count,receive,visible)=>{
                        now=stamp;
                        var wait=System.Diagnostics.Stopwatch.StartNew();
                        do {
                            Application.DoEvents();
                            if (receive ? image==now && !host.Busy : wait.ElapsedMilliseconds>=65) break;
                            Thread.Sleep(2);
                        } while (wait.ElapsedMilliseconds<2500);
                        Check((!receive || (image==now && !host.Busy)) && Volatile.Read(ref calls)==count &&
                            host.Visible==visible,"时刻="+stamp+" 调用="+calls+" 图="+image+" 显示="+host.Visible);
                    };
                    sampler.Start();
                    step(1000,1,true,false); step(1080,2,true,true);
                    scene=leading; step(1125,2,true,false);
                    step(1159,2,false,false); step(1160,3,true,false);
                    scene=mark; step(1239,3,false,false); step(1240,4,true,false);
                    Check(host.AwaitingPick,"一份完整名单就确认了同图选中");
                    step(1384,4,false,false);
                    if (!complete) scene=shop;
                    step(1385,5,true,false);
                    Check(!host.AwaitingPick,"切换后持续提前取图");
                    scene=shop; step(1530,6,true,false); step(1705,7,true,complete);
                    if (complete) Check(host.Current.Tips[0].Title=="心之钢","商店建议");
                }
            }
            Console.WriteLine("选中标记：79/80 毫秒边界、两次上限、单帧拒绝及完整商店确认通过");
        }

        internal static int Run() {
            var grid=OpeningStream.References();
            int all=0, passed=0;
            using (var owner=new TestOwner { Opacity=0, ShowInTaskbar=false, FormBorderStyle=FormBorderStyle.None,
                StartPosition=FormStartPosition.Manual, Bounds=new Rectangle(-24000,-23000,1920,1080) })
            using (var open=SharedFlowChecks.Scene(First,-1,false)) {
                Check(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"必须离屏");
                owner.Show();
                foreach (int slot in new[]{0,2}) {
                    string name=First[slot];
                    using (var mark=SharedFlowChecks.Scene(First,slot,false,name))
                    using (var quiet=SharedFlowChecks.Scene(null,-1,false,name))
                    using (var shop=SharedFlowChecks.Scene(null,-1,true,name))
                    using (var later=SharedFlowChecks.Scene(Next,-1,false,name)) {
                        foreach (int delay in new[]{0,80,130,175}) foreach (int offset in new[]{0,45}) {
                            all++;
                            if (RunOne(owner,grid,delay,offset,400,slot,open,mark,quiet,shop,later)) passed++;
                        }
                        all++;
                        if (RunOne(owner,grid,0,0,270,slot,open,mark,quiet,shop,later)) passed++;
                        all++;
                        if (RunOne(owner,grid,80,0,0,slot,open,mark,quiet,shop,later)) passed++;
                    }
                }
                Boundaries(owner,grid,open);
                owner.Close();
            }
            Console.WriteLine("独立计时选牌至买装 通过={0}/{1}",passed,all);
            return passed==all ? 0 : 1;
        }
    }
}
