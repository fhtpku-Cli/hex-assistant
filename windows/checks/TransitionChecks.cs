using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    // 连续提交自绘画面。只在整组结束时等待工作线程，不在每帧之间等待。
    internal sealed class TransitionChecks {
        readonly List<long> show=new List<long>();
        readonly List<double> hide=new List<double>();
        int submitted, accepted;
        long next;

        static void Check(bool ok,string label) {
            if (!ok) throw new InvalidOperationException("连续切换："+label);
        }

        void Stage(SessionHost host,int period,string label,Bitmap image,string json,string expected,int pulses=0) {
            long start=-1, first=-1;
            int arrived=0, entered=0, after=0;
            bool changed=false;
            Action observe=()=>{
                if (changed) {
                    Check(host.Visible==(host.Current!=null),label+" 残留建议");
                    if (host.Visible) {
                        string actual=String.Join("|",host.Current.Tips.Select(tip=>tip.Title));
                        Check(entered>=2 && expected==actual,label+" 错误显示 "+actual+" 接收="+entered);
                        if (first<0) { first=host.Now-start; show.Add(first); }
                    } else Check(first<0,label+" 稳定期闪烁");
                }
            };
            while (true) {
                Application.DoEvents();
                host.Poll();
                long t=host.Now;
                if (start>=0) Check(t-start<3500,label+" 超时 到达="+arrived+" 接收="+entered);
                observe();
                if (t>=next) {
                    if (pulses>0 ? arrived>=pulses : after>=2) break;
                    if (start<0) start=t;
                    bool previous=host.Visible;
                    var watch=Stopwatch.StartNew();
                    if (host.SubmitTimed(json,image,1,t,t)) { entered++; accepted++; }
                    watch.Stop();
                    submitted++; arrived++; next=t+period;
                    if (!changed && previous) {
                        Check(!host.Visible && host.Current==null,label+" 首次变化未撤旧提示");
                        hide.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    changed=true;
                    if (first>=0) after++;
                }
                observe();
                System.Threading.Thread.Sleep(1);
            }
            Console.WriteLine("{0} 到达={1} 接收={2} 首显毫秒={3}",label,arrived,entered,first);
        }

        void Series(TestOwner owner,int period,int height) {
            var size=new Size(height*16/9,height);
            owner.ClientSize=size;
            Application.DoEvents();
            next=0;
            double scale=height==720 ? .75 : height==1080 ? 1 : 1.25;
            string sample=SessionChecks.TimedSample(400,9);
            var bought = sample.Replace("\"items\":[]", "\"items\":[{\"slot\":0,\"itemID\":3084}]");
            const string a="火上浇油|循环往复|坦克引擎", b="火上浇油|急救用具|坦克引擎", c=b+"|吞噬灵魂";
            using (var first=SeparateChecks.Draw(size.Width,height,3,scale,"",a.Split('|')))
            using (var second=SeparateChecks.Draw(size.Width,height,3,scale,"",b.Split('|')))
            using (var fourth=SeparateChecks.Draw(size.Width,height,4,scale,"",c.Split('|')))
            using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var empty=RegionReaderChecks.Draw(720,300,32,true,"","",""))
            using (var one=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var open=SessionChecks.Compose(size,shop,one))
            using (var border=SessionChecks.Compose(size,empty,one))
            using (var closed=SessionChecks.Compose(size,null,one))
            using (var host=new SessionHost(owner)) {
                Console.WriteLine("连续场景 高={0} 间隔={1}",height,period);
                Stage(host,period,"首轮",first,sample,a);
                Stage(host,period,"同槽换牌",second,sample,b);
                Stage(host,period,"瞬时换牌",first,sample,null,1);
                Stage(host,period,"快速切回",second,sample,b);
                Stage(host,period,"四栏",fourth,sample,c);
                Stage(host,period,"选择后未开店",closed,sample,null,3);
                Stage(host,period,"开店",open,sample,"心之钢");
                Stage(host,period,"购买后",open,bought,"千变者贾修");
                Stage(host,period,"关店留框",border,bought,null,1);
                Stage(host,period,"重开",open,bought,"千变者贾修");
                Stage(host,period,"关店",closed,bought,null,3);
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current==null && !owner.ContainsFocus,"关店后重现或抢焦点");
            }
        }

        internal static int Run() {
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,2560,1440) }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"必须离屏");
                owner.Show();
                foreach (int period in new[]{50,200}) {
                    var test=new TransitionChecks();
                    foreach (int height in new[]{720,1080,1440}) test.Series(owner,period,height);
                    test.show.Sort(); test.hide.Sort();
                    Check(test.show.Count==21 && test.hide.Count==21,"显示或撤回次数不符");
                    Console.WriteLine("间隔={0} 到达={1} 接收={2} 首显21次 P95={3}ms 最大={4}ms 撤回21次 P95={5:F2}ms 最大={6:F2}ms",
                        period,test.submitted,test.accepted,test.show[19],test.show.Last(),test.hide[19],test.hide.Last());
                }
                owner.Close();
            }
            return 0;
        }
    }
}
