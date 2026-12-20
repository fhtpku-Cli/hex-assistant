using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class SamplerPickChecks {
        internal static void Run() {
            var grid = OpeningStream.References();
            var row = new[]{"吵闹鬼","急救用具","防护面纱"};
            var next = new[]{"吞噬灵魂","循环往复","坦克引擎"};
            string json = SessionChecks.TimedSample(400,9);
            int icon = GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct().ToList()
                .IndexOf(GameData.Augments[row[1]].SmallIcon)+1;
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1920,1080) })
            using (var opening=PickChecks.Draw(row,0,-1,PickChecks.Case.First,false))
            using (var marked=PickChecks.Draw(row,0,1,PickChecks.Case.First,false))
            using (var later=PickChecks.Draw(next,icon,-1,PickChecks.Case.First,false)) {
                if (owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen)) throw new Exception("必须离屏");
                owner.Show();
                foreach (int advance in new[]{0,50,100,150}) foreach (int duration in new[]{0,400}) {
                    long click=-1, hide=-1;
                    Snapshot seen=null;
                    int frames=0, marks=0;
                    using (var host=new SessionHost(owner,null,null,null,grid))
                    using (var sampler=new SessionSampler(host,t=>json,()=>{
                        long now=host.Now;
                        frames++;
                        if (click<0 || now<click) return (Bitmap)opening.Clone();
                        if (now-click<duration) { marks++; return (Bitmap)marked.Clone(); }
                        return (Bitmap)later.Clone();
                    },()=>1f)) {
                        host.CardsConfirmed += s=>{ seen=s; };
                        sampler.Start();
                        while (host.Now<5000) {
                            Application.DoEvents();
                            if (click<0 && host.Visible) {
                                if (host.Current.Tips[0].Title!=row[0]) throw new Exception("初始候选错位");
                                click=host.Now+advance; seen=null;
                            }
                            if (click>=0 && host.Now>=click) {
                                if (hide<0 && !host.Visible) hide=host.Now-click;
                                if (hide>=0 && host.Visible) break;
                            }
                            System.Threading.Thread.Sleep(2);
                        }
                        bool ok=hide>=0 && host.Visible && seen!=null && seen.Chosen.SequenceEqual(new[]{row[1]}) &&
                            host.Current.Tips[0].Title==next[0] && !owner.ContainsFocus;
                        bool bonus=ok && host.Current.Tips[0].Reason.Contains("300生命");
                        Console.WriteLine("自动采样 起点={0} 标记时长={1} 取图={2} 标记={3} 撤回={4}ms 已选={5} 二选={6}",
                            advance,duration,frames,marks,hide,ok,bonus);
                        if (!ok || bonus!=(duration>0)) throw new Exception("选中证据错误");
                    }
                }
                owner.Close();
            }
        }
    }
}
