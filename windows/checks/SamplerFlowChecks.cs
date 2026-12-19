using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class SamplerFlowChecks {
        const string First="火上浇油|循环往复|坦克引擎", Second="火上浇油|急救用具|坦克引擎";

        internal static void Run() {
            var size=new Size(1440,810);
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(new Point(-24000,-23000),size) })
            using (var first=SeparateChecks.Draw(size.Width,size.Height,3,.85,"",First.Split('|')))
            using (var second=SeparateChecks.Draw(size.Width,size.Height,3,.85,"",Second.Split('|')))
            using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var one=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var open=SessionChecks.Compose(size,shop,one))
            using (var closed=SessionChecks.Compose(size,null,one))
            using (var host=new SessionHost(owner)) {
                if (owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen)) throw new Exception("必须离屏");
                owner.Show();
                var scenes=new[]{first,second,open,open,closed,open};
                var wanted=new[]{First,Second,"心之钢","千变者贾修",null,"千变者贾修"};
                var returned=new int[scenes.Length];
                string json=SessionChecks.TimedSample(400,9);
                string bought=json.Replace("\"items\":[]","\"items\":[{\"slot\":0,\"itemID\":3084}]");
                int ui=Thread.CurrentThread.ManagedThreadId, stage=0, reading=0, overlap=0, frames=0, withdrawals=0;
                int wrongThread=0, requested=0;
                using (var sampler=new SessionSampler(host,token=>{
                    if (Thread.CurrentThread.ManagedThreadId==ui) Interlocked.Increment(ref wrongThread);
                    int current=Volatile.Read(ref requested);
                    Volatile.Write(ref stage,current);
                    Volatile.Write(ref reading,1);
                    Thread.Sleep(80);
                    Volatile.Write(ref reading,0);
                    Interlocked.Increment(ref returned[current]);
                    return current>=3 ? bought : json;
                },()=>{
                    if (Thread.CurrentThread.ManagedThreadId!=ui) Interlocked.Increment(ref wrongThread);
                    if (Volatile.Read(ref reading)==1) overlap++;
                    frames++;
                    return (Bitmap)scenes[Volatile.Read(ref stage)].Clone();
                },()=>1f)) {
                    sampler.Start();
                    for (int i=0;i<scenes.Length;i++) {
                        // 在下一份响应开始时才切画面，避免把途中请求算到上一幕。
                        Volatile.Write(ref requested,i);
                        bool hidden=!host.Visible;
                        long start=host.Now;
                        while (true) {
                            Application.DoEvents();
                            if (host.Now-start>5000 || owner.ContainsFocus || host.Visible!=(host.Current!=null))
                                throw new Exception("自动采样超时、抢焦点或显隐异常，阶段 "+i);
                            int count=Volatile.Read(ref returned[i]);
                            if (!host.Visible) {
                                if (!hidden) withdrawals++;
                                hidden=true;
                                if (wanted[i]==null && count>=2) break;
                            } else {
                                string title=String.Join("|",host.Current.Tips.Select(t=>t.Title));
                                if (title==wanted[i]) {
                                    if (!hidden || count<2) throw new Exception("旧建议未撤回或响应不足，阶段 "+i+" 计数 "+count+" 已撤回 "+hidden);
                                    break;
                                }
                                if (hidden) throw new Exception("撤回后重新出现旧建议，阶段 "+i);
                            }
                            Thread.Sleep(2);
                        }
                    }
                }
                if (wrongThread!=0 || overlap==0 || withdrawals!=4 || host.Visible || host.Current!=null)
                    throw new Exception("自动采样线程、独立取图或撤回异常");
                Console.WriteLine("自动采样三栏、换栏、开店、购买、关店、再开店 响应={0} 取图={1} 读取中取图={2} 转场撤回={3}",
                    String.Join("/",returned),frames,overlap,withdrawals);
                owner.Close();
            }
        }
    }
}
