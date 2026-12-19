using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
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
                Advice[] wanted=ExpectedAdvice(scenes);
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
                    string adviceError=AdviceDifference(wanted[next],host.CurrentAdvice);
                    if(adviceError!=null){failure="desktop advice index="+next+" "+adviceError;host.Close();return;}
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

        // 只用脚本作后验对照。独立重建每幕之前的已选和本局已见，交给主引擎比较。
        static Advice[] ExpectedAdvice(Scene[] scenes) {
            var pool=scenes.SelectMany(s=>s.Labels).Distinct().ToArray();
            var seen=new List<string>();
            var chosen=new string[0];
            var wanted=new Advice[scenes.Length];
            for (int i=0; i<scenes.Length; i++) {
                var scene=scenes[i];
                if (scene.Phase==Phase.Chosen) chosen=scene.Labels;
                if (scene.Phase!=Phase.Cards && scene.Phase!=Phase.Shop) { wanted[i]=new Advice(); continue; }
                if (scene.Phase==Phase.Cards) seen.AddRange(scene.Labels);
                var frame=new Frame { Phase=scene.Phase, Names=scene.Labels, Remaining=scene.Remaining,
                    Seen=seen.Distinct().ToArray(), Tier="金色",
                    CanReroll=Enumerable.Repeat(scene.Remaining>0,scene.Labels.Length).ToArray() };
                // 商店必须有一个明确可见的区域，只有阶段名时出装引擎会保持静默。
                if (scene.Phase==Phase.Shop) frame.Anchors=new[]{new Rectangle(120,120,520,360)};
                var s=new Snapshot { Phase=scene.Phase, Player=scene.Player, Chosen=chosen, Current=frame, Ready=true };
                wanted[i]=scene.Phase==Phase.Shop ? ItemPlan.Shop(s) : OfferPlan.Cards(s,pool);
            }
            return wanted;
        }

        static string ShowTip(Tip t) {
            if(t==null) return "null";
            return t.Title+" | "+t.Label+" | "+(t.Highlight?"highlight":"normal")+" | "+t.Reason;
        }

        static string AdviceDifference(Advice wanted,Advice actual) {
            if(wanted==null) wanted=new Advice();
            if(actual==null) actual=new Advice();
            Tip[] want=wanted.Tips??new Tip[0], got=actual.Tips??new Tip[0];
            if(want.Length!=got.Length) return "tips="+got.Length+" expected="+want.Length;
            for(int i=0;i<want.Length;i++) {
                Tip w=want[i], g=got[i];
                if(g==null || w==null || w.Title!=g.Title || w.Highlight!=g.Highlight || w.Reason!=g.Reason || w.Label!=g.Label)
                    return "tip["+i+"]="+ShowTip(g)+" expected="+ShowTip(w);
            }
            string wr=wanted.Refresh??"", gr=actual.Refresh??"";
            if(wr!=gr) return "refresh="+gr+" expected="+wr;
            return null;
        }
    }
}
