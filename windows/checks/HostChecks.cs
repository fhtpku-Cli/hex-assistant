using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace HexAssistant {
    // 只操作测试进程中构造的透明测试窗，不读桌面且不发送系统输入。
    internal static class HostChecks {
        public static void Run() {
            using (var host = new Desktop(true))
            using (var tick = new Timer { Interval=25 }) {
                host.StartPosition=FormStartPosition.Manual;
                host.Location=new Point(-28000,-28000);
                var watch=Stopwatch.StartNew();
                int next=0, step=0;
                string failure=null;
                var scenes=Simulator.Scenes();
                tick.Tick += delegate {
                    if(watch.ElapsedMilliseconds>15000 || !string.IsNullOrEmpty(host.LastError)) {
                        failure="desktop timeout: "+host.SceneIndex+" "+host.LastError; host.Close(); return;
                    }
                    if(host.ConfirmedFrames<2 || host.SceneIndex!=next) return;
                    Phase phase=scenes[next].Phase;
                    int expected=phase==Phase.Cards?3:phase==Phase.Shop?1:0;
                    if(host.OverlayVisible || host.StripCount!=expected || host.ChosenCount!=scenes[next].Player.ExpectedPicks) {
                        failure="desktop index="+next+" expected="+expected+" strips="+host.StripCount+" chosen="+host.ChosenCount+" size="+host.CanvasBounds;
                        host.Close();return;
                    }
                    watch.Restart();
                    if(step==2 && next==7) {
                        next=6;step=4;((Button)host.Controls["Previous"]).PerformClick();
                        if(host.StripCount!=0){failure="back retained shop";host.Close();}
                        return;
                    }
                    if (step==0) {
                        ((Button)host.Controls["PlayPause"]).PerformClick();
                        if(host.IsPlaying){failure="pause";host.Close();return;}
                        host.ClientSize=new Size(1440,882);step++;return;
                    }
                    if (step==1) {
                        host.ClientSize=new Size(1280,792);step++;return;
                    }
                    if(step==3) {
                        Console.WriteLine("desktop: {0} scenes, two resizes, pause, next, previous and replay passed",scenes.Length);
                        host.Close();return;
                    }
                    if(++next==scenes.Length){
                        next=0;step=3;((Button)host.Controls["Replay"]).PerformClick();
                    } else ((Button)host.Controls["Next"]).PerformClick();
                    if(host.StripCount!=0){failure="stale overlay";host.Close();}
                };
                tick.Start(); Application.Run(host);tick.Stop();
                if(failure!=null)throw new InvalidOperationException(failure);
                if(step!=3)throw new InvalidOperationException("desktop check incomplete");
            }
        }
    }
}
