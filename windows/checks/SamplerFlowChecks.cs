using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class SamplerFlowChecks {
        const string First="火上浇油|循环往复|坦克引擎", Second="火上浇油|急救用具|坦克引擎";

        // 只平移前后两局的间隔。新局的后台读取、超时和取图均走系统计时器。
        static void Restart(TestOwner owner, Bitmap first, string failure) {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            long shift=0;
            int reads=0, firstImage=0, cancelled=0;
            string loading=SessionChecks.TimedSample(.02,1), playing=SessionChecks.TimedSample(.5,3);
            using (var host=new SessionHost(owner,null,()=>shift+watch.ElapsedMilliseconds)) {
                host.SubmitTimed(SessionChecks.TimedSample(400,9),null,0,host.Now,-1);
                shift=3000;
                using (var sampler=new SessionSampler(host,token=>{
                    int number=Interlocked.Increment(ref reads);
                    if (number==2) {
                        if (failure=="超时") {
                            if (token.WaitHandle.WaitOne(1000)) Interlocked.Exchange(ref cancelled,1);
                            return loading;
                        }
                        return failure=="空串" ? "" : "{}";
                    }
                    return number<=4 ? loading : playing;
                },()=>{
                    int count=Volatile.Read(ref reads);
                    if (firstImage==0) firstImage=count;
                    // 加载期没有选卡画面。
                    return count<=4 ? null : (Bitmap)first.Clone();
                },()=>1f)) {
                    sampler.Start();
                    while (!host.Visible && host.Now-shift<5000) {
                        Application.DoEvents();
                        Thread.Sleep(2);
                    }
                    if ((failure=="超时" && Volatile.Read(ref cancelled)!=1) ||
                        firstImage!=4 || reads<6 || !host.Visible || owner.ContainsFocus ||
                        String.Join("|",host.Current.Tips.Select(t=>t.Title))!=First)
                        throw new Exception("换局自动采样失败 "+failure+" 初次取图="+firstImage+" 响应="+reads);
                    Console.WriteLine("换局自动采样 {0} 初次取图={1} 首次展示时已发起={2} 耗时={3}ms",failure,firstImage,reads,host.Now-shift);
                }
            }
        }

        // 只平移旧局间隔。出兵后的模拟进度按真实时钟推进，不能用两条相近读数提前换局。
        static void Wave(TestOwner owner, Bitmap first) {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            long shift=0, firstImage=-1, origin=0;
            int reads=0, before=0;
            const string events="\"Events\":[{\"EventID\":0,\"EventName\":\"GameStart\",\"EventTime\":0.021},{\"EventID\":1,\"EventName\":\"MinionsSpawning\",\"EventTime\":50.049}]";
            using (var host=new SessionHost(owner,null,()=>shift+watch.ElapsedMilliseconds)) {
                host.SubmitTimed(SessionChecks.TimedSample(400,9),null,0,host.Now,-1);
                shift=120000;
                using (var sampler=new SessionSampler(host,token=>{
                    Interlocked.Increment(ref reads);
                    double progress=50.2+(watch.ElapsedMilliseconds-origin)/1000.0;
                    return SessionChecks.TimedSample(progress,3).Replace("\"Events\":[]",events);
                },()=>{
                    if (firstImage<0) {
                        firstImage=watch.ElapsedMilliseconds-origin;
                        before=Volatile.Read(ref reads);
                    }
                    return (Bitmap)first.Clone();
                },()=>1f)) {
                    origin=watch.ElapsedMilliseconds;
                    sampler.Start();
                    while (!host.Visible && watch.ElapsedMilliseconds-origin<5000) {
                        Application.DoEvents();
                        Thread.Sleep(2);
                    }
                    if (firstImage<500 || before<3 || reads<=before || !host.Visible || owner.ContainsFocus ||
                        String.Join("|",host.Current.Tips.Select(t=>t.Title))!=First)
                        throw new Exception("出兵后接续失败，取图="+firstImage+" 读取="+reads);
                    Console.WriteLine("出兵后接续 首次取图={0}ms 第{1}份 首次显示={2}ms",firstImage,before,watch.ElapsedMilliseconds-origin);
                }
            }
        }

        // 同进程连跑十次，记录每次首次显示。与会抢占识别资源的压力测试分开运行。
        internal static int MeasureWave() {
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1440,810) })
            using (var first=SeparateChecks.Draw(1440,810,3,.85,"",First.Split('|'))) {
                if (owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen)) throw new Exception("必须离屏");
                owner.Show();
                for (int i=0;i<10;i++) Wave(owner,first);
                owner.Close();
            }
            return 0;
        }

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
                foreach (var failure in new[]{"空串","残缺","超时"}) Restart(owner,first,failure);
                Wave(owner,first);
                ConfirmTimingChecks.Run(owner,first,second,open,closed);
                owner.Close();
            }
        }
    }
}
