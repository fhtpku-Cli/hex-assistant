using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class RefreshBusyChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("同框刷新：" + message);
        }

        internal static void Run() {
            const string three = "火上浇油|循环往复|坦克引擎";
            const string four = three + "|吞噬灵魂";
            const string slots = "刷新2次|刷新1次|刷新0次|刷新1次";
            const string shared = "可刷新|已刷新|可刷新";
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Bounds = new Rectangle(-24000,-23000,1920,1080) }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "宿主必须离屏");
                owner.Show();
                BeforeLocation(owner);
                PartialFrameChecks.Window(owner);
                DigitInkChecks.Window(owner);
                RapidColumns(owner);
                ColumnBoundaries();
                Scenario(owner,"整块三选换名",true,three,"火上浇油|急救用具|坦克引擎",shared,shared,"剩余刷新2次","剩余刷新2次");
                Scenario(owner,"共享次数",true,three,three,shared,shared,"剩余刷新2次","剩余刷新1次");
                Scenario(owner,"第四栏次数",true,four,four,slots,"刷新2次|刷新1次|刷新0次|刷新0次");
                Scenario(owner,"第一栏升阶",true,four,four,slots,"金色" + slots);
                Scenario(owner,"分立四选换名",true,four,three + "|急救用具");
                Scenario(owner,"分立三选换序",true,three,"坦克引擎|循环往复|火上浇油");
                Scenario(owner,"空闲分立四选换名",false,four,three + "|急救用具");
                Scenario(owner,"空闲整块四选换序",false,four,"吞噬灵魂|循环往复|坦克引擎|火上浇油",slots,slots);
                foreach (bool busy in new[]{true,false}) foreach (int n in new[]{3,4})
                    foreach (string fault in new[]{"错位","缺按钮","残留描边"}) Button(owner,n,fault,busy);
                owner.Close();
            }
            Console.WriteLine("同框刷新：忙时 6 组、空闲 2 组，另有按钮缺失、错位或残留描边 12 组，撤回及两帧恢复通过");
        }

        // 第一次定位时尚无旧边框。让下一次采样早于工作线程提交结果，不等待识别完成。
        static void BeforeLocation(TestOwner owner) {
            using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var one=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","吞噬灵魂"))
            using (var store=SessionChecks.Compose(owner.ClientSize,shop,one))
            using (var closed=SessionChecks.Compose(owner.ClientSize,null,one))
            using (var blank=new Bitmap(owner.ClientSize.Width,owner.ClientSize.Height))
            using (var three=Draw(owner.ClientSize,"火上浇油|循环往复|坦克引擎",null,""))
            using (var four=Draw(owner.ClientSize,"火上浇油|循环往复|坦克引擎|吞噬灵魂",null,""))
            using (var row=Draw(owner.ClientSize,"火上浇油|循环往复|坦克引擎","可刷新|可刷新|可刷新","剩余刷新1次"))
            using (var other=Draw(owner.ClientSize,"火上浇油|急救用具|坦克引擎",null,""))
            foreach (var full in new[]{store,three,four,row})
            foreach (var middle in new[]{blank,closed,other,full}) {
                long now=0;
                using (var host=new SessionHost(owner,null,()=>now)) {
                    var json=SessionChecks.TimedSample(400,9);
                    Func<Bitmap,bool> submit=scene=>{
                        now+=50;
                        return host.SubmitTimed(json,scene,1,now,now);
                    };
                    for (int pass=0;pass<3;pass++) {
                        Check(submit(full),"首次定位未接收 "+pass);
                        Check(!submit(pass==0 ? middle : full) && !submit(full),"忙时未拒绝后到样本");
                        SessionChecks.Drain(host);
                        int want=pass<2 ? 0 : full==store ? 1 : full==four ? 4 : 3;
                        Check((host.Current==null ? 0 : host.Current.Tips.Length)==want && host.Visible==(want>0),
                            "首次定位跨未检查的采样合并或后续连续帧不恢复 "+pass+" 期望 "+want);
                    }
                }
            }
            Console.WriteLine("首次定位插帧：商店、独立三四栏、整块三栏各 4 组，连续忙时恢复通过");
        }

        // 两次带响应的完整读数之间插入独立帧。只允许用未改变的同槽名字排除旧目标。
        static void RapidColumns(TestOwner owner) {
            const string target = "巨像的勇气";
            string json = SessionChecks.TimedSample(400,9);
            int kept=0, rejected=0;
            foreach (int n in new[]{3,4}) foreach (bool detached in new[]{false,true}) {
                string suffix=n==4 ? "|神射法师" : "";
                string buttons=detached ? null : "金色刷新2次|刷新1次|刷新1次"+(n==4 ? "|刷新0次" : "");
                Func<string,Bitmap> scene = names=>Draw(owner.ClientSize,"火上浇油|"+names+suffix,buttons,"");
                using (var first=scene(target+"|超强大脑"))
                using (var changed=scene(target+"|坦克引擎"))
                using (var last=scene("循环往复|坦克引擎"))
                foreach (string test in new[]{"只换第三栏","反复换第三栏","中栏往返","先换中栏","中断","超时","忙时","无池"}) {
                    string tag=n+"栏/"+(detached ? "分立" : "整块")+test;
                    long now=0;
                    int queries=0;
                    Snapshot final=null;
                    int confirmations=0;
                    Func<Snapshot,string[][]> slots=s=>{
                        queries++;
                        if (test=="无池") return null;
                        var pools=new string[n][];
                        pools[0]=new[]{target};
                        return pools;
                    };
                    using (var host=new SessionHost(owner,slots,()=>now,s=>{ queries++; return null; }))
                    using (var input=new SessionInput(host)) {
                        host.CardsConfirmed+=s=>{ confirmations++; final=s; };
                        Action<Bitmap,bool> send=(pic,paired)=>{
                            now+=60;
                            if (paired) Check(input.Response(json,now),tag+"响应未接收");
                            Check(input.Frame(pic,1,now)==paired,tag+"配帧错误");
                        };
                        Action<Bitmap> pending=pic=>{
                            send(pic,true);
                            SessionChecks.Drain(host);
                            Check(!host.Visible && host.Current==null && queries==0 && confirmations==0,tag+"提前查询或展示");
                        };
                        pending(first);
                        if (test=="忙时") send(first,true);
                        if (test=="先换中栏") send(last,false);
                        send(changed,false);
                        if (test=="中栏往返") send(last,false);
                        if (test=="反复换第三栏") send(first,false);
                        send(changed,false);
                        SessionChecks.Drain(host);
                        if (test=="中断") host.Interrupt();
                        if (test=="超时") now+=751;
                        pending(changed);
                        pending(last);
                        send(last,true);
                        SessionChecks.Drain(host);
                        bool expect=test=="只换第三栏" || test=="反复换第三栏" || test=="无池";
                        Check(host.Visible && host.Current!=null && confirmations==1 && queries==(detached ? 0 : 1) && final.Chosen.Length==0 &&
                            final.Current.Seen.Contains(target)==expect && !final.Current.Seen.Contains("超强大脑"),tag+"已见或已选不符");
                        Check((detached || expect) ? host.Current.Refresh=="" : host.Current.Refresh.Contains(target),tag+"目标排除不符");
                        if (expect) kept++; else rejected++;
                    }
                }
            }
            Console.WriteLine("独立换栏：保留同栏={0} 冲突不拼接={1}",kept,rejected);
        }

        static void ColumnBoundaries() {
            int kept=0, rejected=0;
            foreach (int n in new[]{3,4}) for (int col=0; col<n; col++)
            foreach (int gap in new[]{750,751})
            foreach (string test in new[]{"一致","换局","升级","同槽移动","其他槽移动","名单改变","数量改变",
                "首帧无名单","下一帧无名单","只见一次","变回","中断","标记","盒子","名单未确认"}) {
                var tracker=new RoundTracker();
                var player=new Player { Session="本局", Champion="芮尔", Level=9, ExpectedPicks=-1 };
                var held=new Frame { Phase=Phase.Chosen, Names=new[]{"灵巧"} };
                var row=new Frame { Phase=Phase.Cards,
                    Names=new[]{"火上浇油","循环往复","坦克引擎","神射法师"}.Take(n).ToArray(),
                    Anchors=Enumerable.Range(0,n).Select(k=>new Rectangle(1+k*100,10,90,90)).ToArray() };
                int other=(col+1)%n;
                row.Names[col]="巨像的勇气";
                if (test!="名单未确认") {
                    tracker.Follow(new Frame(),held,player,1,10);
                    tracker.Follow(new Frame(),held,player,1,45);
                }
                if (test=="盒子") row.Names[other]="潘朵拉的盒子";
                tracker.Follow(row,test=="首帧无名单" ? null : held,player,1,100);
                var same=Enumerable.Repeat(true,n).ToArray();
                same[other]=false;
                tracker.InterruptColumns(same);
                if (test=="变回") {
                    same[col]=false; tracker.InterruptColumns(same);
                    same[col]=true; tracker.InterruptColumns(same);
                }
                if (test=="中断") tracker.Interrupt();
                if (test=="换局") player.Session="新局";
                if (test=="升级") player.Level++;
                if (test=="同槽移动") row.Anchors[col].Offset(2,0);
                if (test=="其他槽移动") row.Anchors[other].Offset(2,0);
                if (test=="标记") row.HasAvailableSlot=true;
                row.Names[other]="超强大脑";
                if (test=="只见一次") row.Names[col]="家园卫士";
                var record=held;
                if (test=="下一帧无名单") record=null;
                if (test=="名单改变") record=new Frame { Phase=Phase.Chosen, Names=new[]{"急救用具"} };
                if (test=="数量改变") record=new Frame { Phase=Phase.Chosen };
                string tag=n+"栏第"+(col+1)+"栏/"+gap+"/"+test;
                Check(!tracker.Follow(row,record,player,test=="数量改变" ? 0 : 1,100+gap).Ready,tag+"提前展示");
                // 发生冲突时必须找回原来的完整已选，不能把冲突名单当作新构筑。
                row.Names[col]="不动如山";
                tracker.Follow(row,held,player,1,200+gap);
                var result=tracker.Follow(row,held,player,1,300+gap);
                bool expect=gap==750 && (test=="一致" || test=="其他槽移动");
                Check(result.Ready && result.Current.Seen.Contains("巨像的勇气")==expect &&
                    result.Chosen.SequenceEqual(held.Names),tag+"已见或已选错误");
                if (expect) kept++; else rejected++;
            }
            Console.WriteLine("换栏边界：同栏保留={0} 反例拒绝={1}",kept,rejected);
        }

        static void Button(TestOwner owner,int n,string fault,bool busy) {
            string label = n+"栏"+fault+(busy ? "忙时" : "空闲");
            long now=0;
            string json=SessionChecks.TimedSample(400,9);
            using (var full=SeparateChecks.Draw(owner.ClientSize.Width,owner.ClientSize.Height,n,1,""))
            using (var lost=SeparateChecks.Draw(full.Width,full.Height,n,1,fault))
            using (var host=new SessionHost(owner,null,()=>now)) {
                if (fault=="残留描边") {
                    ToneSequenceChecks.Paint(full,n,1,RerollTone.Cool,1);
                    int x=960+(3-n)*198-35;
                    using (var g=Graphics.FromImage(lost)) {
                        g.FillRectangle(Brushes.SlateGray,x,719,78,48);
                        g.DrawRectangle(Pens.Black,x,719,77,47);
                    }
                }
                Func<Bitmap,bool> submit = image => {
                    now+=70;
                    return host.SubmitTimed(json,image,1,now,now);
                };
                Action confirm = () => {
                    for (int i=0;i<2;i++) {
                        Check(submit(full),label+"完整帧未接收");
                        SessionChecks.Drain(host);
                        Check(host.Visible==(i==1),label+"未按两帧确认");
                    }
                };
                confirm();
                Check(submit(full) && host.Visible,label+"原图闪烁");
                if (!busy) SessionChecks.Drain(host);
                Check(host.Visible && host.Busy==busy,label+"重复未保持");
                Check(submit(lost)!=busy && !host.Visible && host.Current==null,label+"未及时撤回");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current==null,label+"恢复了旧建议");
                confirm();
            }
        }

        static Bitmap Draw(Size size, string names, string buttons, string footer) {
            var titles = names.Split('|');
            if (buttons == null) return SeparateChecks.Draw(size.Width,size.Height,titles.Length,1,"",titles);
            using (var panel = RegionReaderChecks.Draw(320*titles.Length,380,32,false,"选择强化",names,buttons,footer))
            using (var owned = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
                return SessionChecks.Compose(size,panel,owned);
        }

        static void Scenario(TestOwner owner, string label, bool busy, string before, string after,
            string oldButtons = null, string newButtons = null, string oldFooter = "", string newFooter = "") {
            long now = 0;
            string json = SessionChecks.TimedSample(400,9);
            using (var old = Draw(owner.ClientSize,before,oldButtons,oldFooter))
            using (var next = Draw(owner.ClientSize,after,newButtons,newFooter))
            using (var host = new SessionHost(owner,null,() => now)) {
                Func<Bitmap,bool> submit = scene => {
                    now += 100;
                    return host.SubmitTimed(json,scene,1f,now,now);
                };
                Action<string> hidden = stage => Check(!host.Visible && host.Current == null,label + stage);
                Action<Bitmap,string> confirm = (scene,names) => {
                    Check(submit(scene),label + "未接收第二帧");
                    SessionChecks.Drain(host);
                    Check(host.Visible && host.Current != null && host.Current.Tips.Select(t => t.Title).SequenceEqual(names.Split('|')),
                        label + "两帧后建议或顺序错误 " + names);
                };
                Check(submit(old),label + "未接收初始帧");
                SessionChecks.Drain(host);
                hidden("首帧提前展示");
                confirm(old,before);
                if (busy) {
                    // 暂不处理 UI 消息，让旧帧一直等待提交。
                    var original = host.Current;
                    Check(submit(old) && host.Busy && host.Visible && host.Current == original,label + "重复帧中断展示");
                    Check(!submit(old) && host.Busy && host.Visible && host.Current == original,label + "忙时同图闪烁");
                }
                Check(submit(next) == !busy,label + "接收状态错误");
                hidden("变化当下未撤下旧建议");
                if (!busy) Check(!submit(next),label + "重复变化帧进入队列");
                SessionChecks.Drain(host);
                hidden(busy ? "旧回调恢复过期建议" : "变化首帧提前展示");
                if (busy) {
                    Check(submit(next),label + "未接收变化首帧");
                    SessionChecks.Drain(host);
                    hidden("被拒帧参与确认");
                }
                confirm(next,after);
                if (busy) {
                    // 同一位置连续反向刷新。两次忙时都夹入冲突帧，不得把隔开的两帧合并。
                    foreach (var current in new[]{next,old}) {
                        Check(submit(current),label + "交替首帧未接收");
                        Check(!submit(current==next ? old : next),label + "中间冲突帧进入队列");
                        SessionChecks.Drain(host);
                        hidden("交替过程中恢复过期建议");
                    }
                    Check(submit(old),label + "交替后首帧未接收");
                    SessionChecks.Drain(host);
                    hidden("跨冲突拼接两帧");
                    confirm(old,before);
                }
            }
        }
    }
}
