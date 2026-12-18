using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    // 使用宿主真实单调时钟。每次只送当前帧，不因识别慢而补送积压的采样。
    internal static class CadenceChecks {
        internal static int Run() {
            string json=SessionChecks.TimedSample(400,9);
            int failures=0;
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1920,1080) }) {
                if (SystemInformation.VirtualScreen.IntersectsWith(new Rectangle(-24000,-23000,2560,1440)))
                    throw new InvalidOperationException("计时宿主必须离屏");
                owner.Show();
                foreach (bool gradient in new[]{false,true})
                foreach (int period in new[]{50,200}) {
                    var delays=new List<long>();
                    int total=0;
                    foreach (int height in gradient ? new[]{1080,1440} : new[]{1080,720,1440}) {
                        int width=height*16/9;
                        owner.ClientSize=new Size(width,height);
                        Application.DoEvents();
                        double scale=height==720 ? .75 : height==1080 ? 1 : 1.25;
                        OwnedGrid grid=null;
                        foreach (int count in new[]{3,4})
                        using (var image=gradient ? FontSceneChecks.CadenceScene(owner.ClientSize,count,out grid)
                            : SeparateChecks.Draw(width,height,count,scale,""))
                        for (int repeat=0;repeat<4;repeat++)
                        using (var host=new SessionHost(owner,references:grid)) {
                            total++;
                            long start=host.Now, next=start;
                            int samples=0, entered=0;
                            while (host.Now-start<3000 && !host.Visible) {
                                Application.DoEvents();
                                host.Poll();
                                if (host.Visible) break;
                                long time=host.Now;
                                if (time>=next) {
                                    next=time+period;
                                    samples++;
                                    if (host.SubmitTimed(json,image,1,time,time)) entered++;
                                }
                                System.Threading.Thread.Sleep(1);
                            }
                            long elapsed=host.Now-start;
                            bool ok=host.Visible && host.Current!=null && host.Current.Tips.Length==count &&
                                entered>=2 && !owner.ContainsFocus;
                            if (ok) delays.Add(elapsed); else failures++;
                            Console.WriteLine("采样={0} 高={1} 栏={2} 到达={3} 接收={4} 显示={5} 耗时={6}",
                                period,height,count,samples,entered,ok,elapsed);
                            SessionChecks.Drain(host);
                        }
                    }
                    delays.Sort();
                    if (delays.Count>0) Console.WriteLine("{6} 间隔={0}ms 显示={1}/{5} P95={2}ms 最大={3}ms 超过1秒={4}",
                        period,delays.Count,delays[(int)Math.Ceiling(.95*delays.Count)-1],delays.Last(),delays.Count(t=>t>1000),
                        total,gradient ? "渐变图案" : "纯色文字");
                }
                owner.Close();
            }
            return failures==0 ? 0 : 1;
        }
    }
}
