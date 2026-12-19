using System;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    // 两个独立计时器。使用原生消息循环，既不手动轮询识别结果，也不等待单帧完成。
    internal static class InputLoopChecks {
        static void Check(bool ok,string message) {
            if (!ok) throw new InvalidOperationException("双路采样："+message);
        }

        internal static void CheckLoading() {
            long now=0;
            using(var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-23000,-24000,1440,810) })
            using(var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using(var one=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using(var open=SessionChecks.Compose(owner.ClientSize,shop,one))
            using(var host=new SessionHost(owner,null,()=>now))
            using(var input=new SessionInput(host)) {
                Check(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"测试必须离屏");
                owner.Show();
                string old=SessionChecks.TimedSample(400,9), loading=SessionChecks.TimedSample(.02,1);
                Action<string> pair=json=>{
                    input.Response(json,now+=100);
                    Check(input.Frame(open,1,now+=30),"新样本未进入识别 "+now);
                    SessionChecks.Drain(host);
                };
                pair(old); pair(old);
                Check(host.Visible,"未建立上一局");
                now+=3000;
                for (int i=0;i<2;i++) {
                    input.Response(loading,now+=100);
                    Check(!input.Frame(null,0,now) && !host.Visible && !host.Busy,"加载期不显示");
                }
                var playing=SessionChecks.TimedSample(.12,3);
                pair(playing);
                Check(!host.Visible,"不得复用上一局建议");
                pair(playing);
                Check(host.Visible,"缺图不应阻断开局");
                input.Response(playing,now+=50);
                owner.ClientSize=new Size(1420,810);
                owner.ClientSize=open.Size;
                Check(!input.Frame(open,1,now+=20) && !host.Visible,"缩放后复用旧响应");
                input.Response(playing,now+=100);
                Check(input.Frame(open,1,now+=10),"重开时未进入识别");
                input.Dispose();
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current==null && !input.Frame(open,1,now+=1),"退出后重新显示");
                owner.Close();
            }
            Console.WriteLine("分离输入：加载缺图、换局、缩放后清空、识别中停止均通过");
        }

        internal static int Run() {
            var size=new Size(1440,810);
            const string a="火上浇油|循环往复|坦克引擎", b="火上浇油|急救用具|坦克引擎";
            var json=SessionChecks.TimedSample(400,9);
            var bought=json.Replace("\"items\":[]","\"items\":[{\"slot\":0,\"itemID\":3084}]");
            using(var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(new Point(-24000,-23000),size) })
            using(var first=SeparateChecks.Draw(size.Width,size.Height,3,.85,"",a.Split('|')))
            using(var second=SeparateChecks.Draw(size.Width,size.Height,3,.85,"",b.Split('|')))
            using(var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using(var one=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using(var open=SessionChecks.Compose(size,shop,one))
            using(var closed=SessionChecks.Compose(size,null,one))
            using(var host=new SessionHost(owner))
            using(var input=new SessionInput(host))
            using(var data=new Timer { Interval=201 })
            using(var images=new Timer { Interval=37 }) {
                Check(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"必须离屏");
                int stage=0, responses=0, frames=0, accepted=0, showing=0, withdrawals=0;
                long since=host.Now, lastImage=-1;
                Bitmap change=null;
                double maxHide=0;
                Exception fault=null;
                Action<int> advance=n=>{stage=n; since=host.Now; accepted=0;};
                Action end=()=>{data.Stop(); images.Stop(); owner.Close();};
                data.Tick+=(s,e)=>{
                    try {
                        if (change!=null || stage==5 || stage==7) return;
                        var timer=Stopwatch.StartNew();
                        input.Response(stage>=3 ? bought : json,host.Now);
                        responses++;
                        if (stage==3) {
                            Check(!host.Visible && host.Current==null,"购买后须先撤回旧目标");
                            maxHide=Math.Max(maxHide,timer.Elapsed.TotalMilliseconds);
                            withdrawals++; advance(4);
                        }
                    } catch(Exception ex) { fault=ex; end(); }
                };
                images.Tick+=(s,e)=>{
                    try {
                        long now=host.Now;
                        if (now<=lastImage) return;
                        lastImage=now;
                        Check(now-since<5000,"阶段超时 "+stage+"，接收 "+accepted);
                        Check(!owner.ContainsFocus,"抢焦点");
                        if (stage==7) {
                            Check(!host.Visible && host.Current==null,"退出后回填");
                            if (!host.Busy) {advance(8); end();}
                            return;
                        }
                        if (stage==3) return;
                        if (change!=null) {
                            var timer=Stopwatch.StartNew();
                            Check(!input.Frame(change,1,now) && !host.Visible && host.Current==null,"新画面没有同步撤回 "+stage);
                            maxHide=Math.Max(maxHide,timer.Elapsed.TotalMilliseconds);
                            change=null; frames++; withdrawals++; advance(stage+1);
                            return;
                        }
                        var canvas=stage==0 ? first : stage==1 ? second : stage==5 ? closed : open;
                        if(input.Frame(canvas,1,now)) accepted++;
                        frames++;
                        if (stage==5) {
                            Check(!host.Visible && host.Current==null,"关店残留");
                            if (now-since>=300) advance(6);
                            return;
                        }
                        if (!host.Visible) return;
                        string expected=stage==0 ? a : stage==1 ? b : stage==2 ? "心之钢" : "千变者贾修";
                        string actual=String.Join("|",host.Current.Tips.Select(t=>t.Title));
                        Check(actual==expected && accepted>=2,"阶段 "+stage+"，显示 "+actual+"，接收 "+accepted);
                        Console.WriteLine("阶段={0} 首显观察={1}ms 独立样本={2}",stage,now-since,accepted);
                        showing++;
                        if(stage==2) { advance(3); return; }
                        if(stage==6) { input.Dispose(); Check(!host.Visible,"停止输入未撤回"); advance(7); return; }
                        // 下一张画面刻意不投递接口响应，验证只靠画面能否撤回。
                        change=stage==0 ? second : stage==1 ? open : closed;
                    } catch(Exception ex) { fault=ex; end(); }
                };
                owner.Shown+=(s,e)=>{data.Start(); images.Start();};
                Application.Run(owner);
                if (fault!=null) throw fault;
                Check(stage==8 && showing==5 && withdrawals==4 && frames>responses,"未走完整窗口流程");
                Console.WriteLine("双路消息循环 响应={0} 画面={1} 显示={2} 撤回={3} 最慢撤回={4:F2}ms",responses,frames,showing,withdrawals,maxHide);
                return 0;
            }
        }
    }
}
