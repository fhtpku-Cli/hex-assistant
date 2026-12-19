using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace HexAssistant {
    // 固定输入，不读取用户文件、窗口或标准输入。只用进程退出码报告首次不符的阶段。
    internal static class OfflineDiagnostic {
        static string Response(bool bought,int level=9) {
            const string id="自检#1";
            object[] items=bought ? new object[]{new {slot=0,itemID=3084}} : new object[0];
            return new JavaScriptSerializer().Serialize(new {
                gameData=new { gameMode="KIWI", mapNumber=12, gameTime=400 },
                activePlayer=new { riotId=id, currentGold=500 },
                allPlayers=new[]{new { riotId=id, championName="芮尔", level, items }}
            });
        }

        static bool Paint(Size size, Placement layout, Advice advice) {
            if (layout.Strips.Length!=advice.Tips.Length) return false;
            using (var pixels=new Bitmap(size.Width,size.Height)) {
                using (var g=Graphics.FromImage(pixels)) StripOverlay.Paint(g,layout,advice,1);
                return layout.Strips.All(r=>new Rectangle(Point.Empty,size).Contains(r) &&
                    pixels.GetPixel(r.Left+r.Width/2,r.Top+r.Height/2).A!=0);
            }
        }

        // 与桌面共用识别、时钟和提交路径。这里只允许绘制到内存，不创建窗体。
        sealed class Canvas : ISessionSurface {
            public Size ClientSize { get { return new Size(1440,810); } }
            public bool Visible { get; private set; }
            internal int Hides, Shows;
            internal bool Failed;
            public bool CanShow() { return true; }
            public void Present(Placement layout, Advice advice, float scale) {
                Failed |= scale!=1 || !Paint(ClientSize,layout,advice);
                Shows++;
                Visible=true;
            }
            public void Hide() { if (Visible) Hides++; Visible=false; }
            public void Dispose() { Hide(); }
        }

        enum Step { Baseline, Cards, Picked, Fault, Recovered, Bought, Closed, Missing, Restored }

        static int Timed(Bitmap cards, Bitmap zero, Bitmap one, Bitmap shop) {
            var surface=new Canvas();
            var bytes=Encoding.UTF8.GetBytes(Response(false,11));
            var bought=Encoding.UTF8.GetBytes(Response(true,11));
            int stage=0, faults=0, result=1;
            int ui=Thread.CurrentThread.ManagedThreadId;
            Func<CancellationToken,string> read=token=>{
                if (Thread.CurrentThread.ManagedThreadId==ui) return null;
                var step=(Step)Volatile.Read(ref stage);
                var data=step>=Step.Bought ? bought : bytes;
                bool fault=step==Step.Fault;
                var body=new MemoryStream(data,false);
                string text=ResponseBody.Read(body,200,data.Length+(fault ? 1 : 0),token);
                if (fault && text==null && !token.IsCancellationRequested) Interlocked.Increment(ref faults);
                return text;
            };
            Func<Bitmap> frame=()=>{
                var step=(Step)stage;
                Bitmap panel=step==Step.Cards ? cards : step==Step.Closed ? null : shop;
                Bitmap history=step<=Step.Cards || step==Step.Missing ? zero : one;
                var image=new Bitmap(surface.ClientSize.Width,surface.ClientSize.Height);
                Draw(image,panel,history);
                return image;
            };
            using (var loop=new ApplicationContext())
            using (var host=new SessionHost(surface))
            using (var sampler=new SessionSampler(host,read,frame,()=>1f))
            using (var monitor=new System.Windows.Forms.Timer { Interval=10 }) {
                long since=host.Now;
                int frames=0, hides=0, shows=0;
                bool rejected=false;
                host.Interrupted+=delegate {
                    if ((Step)stage==Step.Fault && Volatile.Read(ref faults)>0) rejected=true;
                };
                monitor.Tick+=delegate {
                    var step=(Step)stage;
                    bool hidden=step==Step.Closed || step==Step.Missing || step==Step.Fault;
                    bool needsHide=step==Step.Cards || step==Step.Picked || step==Step.Fault ||
                        step==Step.Bought || step==Step.Closed;
                    int completed=host.CompletedFrames-frames;
                    if (host.Now-since>4000) result=50+stage;
                    else if (surface.Failed || host.Visible!=(host.Current!=null)) result=60+stage;
                    else if (hidden && surface.Shows!=shows) result=70+stage;
                    else if (host.Busy || (needsHide && surface.Hides==hides)) return;
                    else if (hidden) {
                        if (host.Visible || (step==Step.Fault ? !rejected : completed<2)) return;
                        result=0;
                    } else {
                        if (!host.Visible) return;
                        var tips=host.Current.Tips;
                        string name=step==Step.Baseline ? "基克的聚合" : step>=Step.Bought ? "千变者贾修" : "心之钢";
                        bool match=step==Step.Cards ? tips.Select(t=>t.Title).SequenceEqual(Names.Split('|')) :
                            tips.Length==1 && tips[0].Title==name;
                        result=match && completed>=2 && tips.Any(t=>t.Highlight) ? 0 : 80+stage;
                    }
                    if (result!=0 || step==Step.Restored) { loop.ExitThread(); return; }
                    result=1; // 消息循环若在下一步确认前退出，自检仍算失败。
                    frames=host.CompletedFrames; hides=surface.Hides; shows=surface.Shows;
                    since=host.Now;
                    Volatile.Write(ref stage,stage+1);
                };
                sampler.Start();
                monitor.Start();
                Application.Run(loop);
            }
            return result;
        }

        static void Draw(Bitmap canvas, Bitmap panel, Bitmap history) {
            using (var g=Graphics.FromImage(canvas)) {
                g.Clear(Color.SlateGray);
                if (panel!=null) g.DrawImageUnscaled(panel,(canvas.Width-panel.Width)/2,20);
                g.DrawImageUnscaled(history,25,canvas.Height-history.Height-8);
            }
        }

        const string Names="钢化你心|火上浇油|循环往复";
        internal static int Run() {
            var analysis=new Analysis();
            string before=Response(false), after=Response(true);
            long time=0;
            using (var canvas=new Bitmap(1440,810))
            using (var cards=OfflinePanel.Draw(960,380,32,false,"选择强化",Names,"刷新2次|刷新1次|刷新0次",""))
            using (var zero=OfflinePanel.Draw(640,120,32,false,"已选强化0"))
            using (var one=OfflinePanel.Draw(640,210,32,false,"已选强化1","钢化你心"))
            using (var shop=OfflinePanel.Draw(720,300,32,true,"装备商店","","出售|购买")) {
                for (int stage=0;stage<5;stage++) {
                    Bitmap panel=stage==0 ? cards : stage==2 || stage==3 ? shop : null;
                    Bitmap history=stage==0 ? zero : one;
                    Draw(canvas,panel,history);
                    for (int frame=0;frame<2;frame++) {
                        var observation=analysis.Scan(stage<3 ? before : after,"offline",canvas);
                        if (observation==null || observation.History==null || observation.Count!=(stage==0 ? 0 : 1) ||
                            (stage!=0 && observation.History.Names[0]!="钢化你心")) return 10+stage;
                        Placement layout;
                        var advice=analysis.Commit(observation,time+=150,1,out layout);
                        if (frame==0 || panel==null) {
                            if (advice.Tips.Length!=0 || layout.Strips.Length!=0) return 20+stage;
                        } else if (stage==0) {
                            if (!advice.Tips.Select(t=>t.Title).SequenceEqual(Names.Split('|')) ||
                                !advice.Tips.Any(t=>t.Highlight) || !String.IsNullOrEmpty(advice.Refresh)) return 30;
                        } else if (advice.Tips.Length!=1 || advice.Tips[0].Title!=(stage==2 ? "心之钢" : "千变者贾修"))
                            return 30+stage;
                        if (advice.Tips.Length>0 && !Paint(canvas.Size,layout,advice)) return 40+stage;
                    }
                }
                return Timed(cards,zero,one,shop);
            }
        }
    }
}
