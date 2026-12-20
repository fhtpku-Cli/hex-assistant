using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    // 标准输入仅含历史接口。上一局和首次可见的三张候选均由测试注入，时间差沿用历史采样。
    internal static partial class OpeningStream {
        static void Expect(bool condition, string reason) {
            if (!condition) throw new InvalidOperationException("加载回放："+reason);
        }

        internal static void CheckTransitions() {
            var grid = References();
            var json=AnalysisChecks.Sample("芮尔");
            int trials=0;
            foreach (int width in new[]{960,1280,1920,2560}) foreach(int n in new[]{3,4}) {
                var size=new Size(width,width*9/16);
                using(var pending=Pending(size,n))
                using(var empty=Pending(size,n,0)) {
                    var app=new Analysis(grid);
                    long time=0;
                    foreach(var scene in new[]{pending,empty,pending,pending,empty,empty}) {
                        var input=app.Scan(json,"first",scene);
                        Placement layout;
                        var tips=app.Commit(input,time+=100,1,out layout);
                        if(input==null || input.Count!=0 || input.Panel.HasAvailableSlot!=(scene==pending) || tips.Tips.Length!=(time==400 || time==600 ? n : 0)) throw new Exception("待选与空槽 "+width+"/"+n+"/"+time);
                    }
                    trials++;
                }
            }
            Console.WriteLine("待选与空槽不能混合确认："+trials+" 组");
            int shared=GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct().ToList()
                .IndexOf(GameData.Augments["吵闹鬼"].SmallIcon)+1;
            foreach (int n in new[]{3,4}) {
                var row=new[]{"吵闹鬼","急救用具","防护面纱","海洋龙魂"}.Take(n).ToArray();
                var next=new[]{"火上浇油","循环往复","坦克引擎"};
                using (var mixed=PickChecks.Draw(row,AvailableTile,0,PickChecks.Case.First,false))
                using (var pending=PickChecks.Draw(row,AvailableTile,-1,PickChecks.Case.First,false))
                using (var marked=PickChecks.Draw(row,shared,0,PickChecks.Case.First,false))
                using (var swapped=PickChecks.Draw(row,shared,2,PickChecks.Case.First,false))
                using (var second=PickChecks.Draw(next,shared,-1,PickChecks.Case.First,false)) {
                    using (var g=Graphics.FromImage(second))
                    using (var icons=GridChecks.Panel(60,shared,AvailableTile)) g.DrawImageUnscaled(icons,20,900);
                    foreach (var test in new[]{"连续","换栏","少一帧","超时"}) {
                        var app=new Analysis(grid);
                        long time=0;
                        Snapshot state=null;
                        app.CardsConfirmed += s=>{state=s;};
                        Action<Bitmap,int> step=(scene,expected)=>{
                            Placement layout; state=null;
                            var input=app.Scan(json,"transition",scene);
                            var advice=app.Commit(input,time+=100,1,out layout);
                            Expect(advice.Tips.Length==expected && layout.Strips.Length==expected,test+" 过渡帧 "+time);
                            if (scene==second && expected>0)
                                Expect(state!=null && state.FirstPickObserved && state.Chosen.SequenceEqual(new[]{row[0]}),"共用图案跨轮误认或漏记首选");
                        };
                        step(pending,0); step(pending,n); step(mixed,0);
                        if (test=="超时") time+=551;
                        var chosen=test=="换栏" ? swapped : marked;
                        step(chosen,0);
                        if (test!="少一帧") step(chosen,0);
                        step(second,0); step(second,test=="连续" ? 3 : 0);
                    }
                }
            }
            Console.WriteLine("同帧就绪和选中：三四栏连续、换栏、少一帧与超时共 8 组");
        }

        internal enum Dock { Default, Flipped, Scaled }
        internal static int Run(bool pending=false, bool compact=false, int withheld=0, bool split=false, Dock dock=Dock.Default) {
            bool flipped=dock==Dock.Flipped, scaled=dock==Dock.Scaled;
            Console.InputEncoding=new System.Text.UTF8Encoding(false);
            const string names="火上浇油|循环往复|坦克引擎";
            long now=0, origin=-1, first=-1, shown=-1;
            int loadingCount=0, frames=0, accepted=0;
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=flipped || scaled ? new Rectangle(-24000,-23000,scaled ? 1920 : 1728,1080) : new Rectangle(-24000,-23000,1280,720) })
            using (var cards=RegionReaderChecks.Draw(960,380,32,false,"选择强化",names,"刷新2次|刷新1次|刷新0次",""))
            using (var zero=RegionReaderChecks.Draw(360,100,24,false,"已选强化0"))
            using (var one=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","吞噬灵魂"))
            using (var previous=SessionChecks.Compose(owner.ClientSize,cards,one))
            using (var opening=scaled ? HudWindowChecks.Frame(720) : flipped ? CompactGridChecks.View(1728,true,3,true) :
                compact ? CompactGridChecks.Scene(1280,0,"",3) : pending ? Pending(owner.ClientSize,3) : SessionChecks.Compose(owner.ClientSize,cards,zero)) {
                Expect(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"只允许离屏验证");
                owner.Show();
                using (var host=new SessionHost(owner,null,()=>now,references:pending ? References() : null))
                using (var input=split ? new SessionInput(host) : null) {
                    for (int i=0;i<2;i++) {
                        now+=100;
                        Expect(host.SubmitTimed(SessionChecks.TimedSample(400,9),previous,1,now,now),"前局初始化");
                        SessionChecks.Drain(host);
                    }
                    Expect(host.Visible,"前局需已展示");
                    string line;
                    while ((line=Console.ReadLine())!=null) {
                        int cut=line.IndexOf((char)9);
                        long t;
                        if (cut<1 || !long.TryParse(line.Substring(0,cut),out t) || t<0) return 1;
                        if (origin<0) origin=t;
                        now=(withheld==2 ? 120200 : 45200)+(t-origin);
                        string json=line.Substring(cut+1);
                        bool loading; double seconds;
                        var p=PlayerParser.Parse(json,"history",true,out seconds,out loading);
                        Expect(p!=null && seconds>=0,"响应无效");
                        if (split) input.Response(json,now);
                        if (loading && frames==0) {
                            loadingCount++;
                            bool queued=split ? input.Frame(null,0,now) : host.SubmitTimed(json,null,0,now,-1);
                            Expect(!queued && !host.Visible && host.Current==null && !host.Busy,
                                "无画面时不得显示或排队");
                            continue;
                        }
                        if (first<0) first=now;
                        frames++;
                        bool took=split ? input.Frame(opening,1,now) : host.SubmitTimed(json,opening,1,now,now);
                        if (withheld>0) Expect(took==(frames>withheld),"新局确认之前须撤回，确认后应接收新画面");
                        if (took) accepted++;
                        SessionChecks.Drain(host);
                        if (host.Visible) {
                            Expect(frames>=withheld+2 && host.Current!=null && host.Current.Tips.Select(tip=>tip.Title).SequenceEqual(names.Split('|')),
                                "提前显示或候选错位");
                            if (shown<0) shown=now;
                        }
                    }
                }
                owner.Close();
            }
            Console.Write(scaled ? "双列独立缩放 " : flipped ? "双列右侧就绪 " : compact ? "双列就绪 " : pending ? "就绪图案 " : "文字零选 ");
            Console.WriteLine("加载期无画面={0} 合成选卡帧={1} 接收={2} 首次展示的样本间隔毫秒={3}",
                loadingCount,frames,accepted,shown<0 ? -1 : shown-first);
            if (withheld>0) return loadingCount<2 && accepted==frames-withheld && shown>=0 ? 0 : 1;
            return loadingCount>=2 && accepted==frames && shown>=0 ? 0 : 1;
        }
    }
}
