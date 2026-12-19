using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    // 保持真实窗体消息循环，仅固定采样时钟，核对额外读取的上下界。
    internal static class ConfirmTimingChecks {
        static void Check(bool ok,string why) {
            if (!ok) throw new InvalidOperationException("首次确认："+why);
        }

        static void Pump(Func<bool> done) {
            var watch=Stopwatch.StartNew();
            do {
                Application.DoEvents();
                if (done()) return;
                Check(watch.ElapsedMilliseconds<4000,"未按时完成识别");
                Thread.Sleep(2);
            } while (true);
        }

        internal static void Run(TestOwner owner, Bitmap first, Bitmap second, Bitmap shop, Bitmap closed) {
            var json=SessionChecks.TimedSample(400,9);
            foreach (var mode in new[]{"稳定","换牌","关店","未定位","短暂换回"}) {
                long now=1000;
                int reads=0, images=0;
                long captured=-1;
                Bitmap current=mode=="关店" ? shop : mode=="未定位" ? closed : first;
                using (var host=new SessionHost(owner,null,()=>now))
                using (var sampler=new SessionSampler(host,t=>{Interlocked.Increment(ref reads); return json;},
                    ()=>{images++; captured=now; return (Bitmap)current.Clone();},()=>1f)) {
                    Action<int,bool> completed=(count,visible)=>{
                        Pump(()=>captured==now && Volatile.Read(ref reads)==count && !host.Busy);
                        Check(Volatile.Read(ref reads)==count && host.Visible==visible && (host.Current!=null)==visible,
                            mode+" 读取或显隐错误，第"+count+"次，时刻"+now);
                    };
                    Action<int> unchanged=count=>{
                        var watch=Stopwatch.StartNew();
                        Pump(()=>watch.ElapsedMilliseconds>=60);
                        Check(Volatile.Read(ref reads)==count,mode+" 过早发起读取，时刻"+now);
                    };
                    sampler.Start();
                    completed(1,false);
                    if (mode=="短暂换回") {
                        current=second; now=1045; unchanged(1);
                        current=first; now=1080;
                        // 若漏看中途换牌，这时第一份和第三份相同画面会触发错误展示。
                        var watch=Stopwatch.StartNew();
                        Pump(()=>watch.ElapsedMilliseconds>=180 && !host.Busy);
                        Check(!host.Visible && host.Current==null,"跨中间变化误认连续两帧");
                        Check(images>=2 && captured==1045,"未在两份响应之间核对画面");
                        now=1175; completed(2,false);
                        now=1255; completed(3,true);
                        continue;
                    }
                    now=1079; unchanged(1);
                    if (mode=="未定位") {
                        now=1174; unchanged(1);
                        now=1175; completed(2,false);
                        continue;
                    }
                    if (mode=="关店") current=closed;
                    if (mode=="换牌") current=second;
                    now=1080; completed(2,mode=="稳定");
                    if (mode=="换牌") {
                        now=1159; unchanged(2);
                        current=first;
                        now=1160; completed(3,false);
                        now=1334; unchanged(3);
                        now=1335; completed(4,true);
                        Check(host.Current.Tips[1].Title=="循环往复","显示了被换下的牌");
                    } else {
                        now=1254; unchanged(2);
                        Check(host.Visible==(mode=="稳定"),mode+" 等待期间显隐错误");
                        if (mode=="稳定") {
                            current=second; now=1255;
                            Pump(()=>Volatile.Read(ref reads)==3 && !host.Visible && !host.Busy);
                            Check(host.Current==null,"换牌后仍有旧建议");
                        } else {
                            current=shop; now=1255; completed(3,false);
                            now=1335; completed(4,true);
                            Check(host.Current.Tips.Length==1,"重开商店未独立确认");
                        }
                    }
                }
            }
            Console.WriteLine("首轮确认：79/80 毫秒边界、未定位、两次上限、选卡撤回与关店恢复通过");
        }
    }
}
