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
                if (layout.Summary.IsEmpty!=String.IsNullOrEmpty(advice.Refresh)) return false;
                var areas=layout.Summary.IsEmpty ? layout.Strips : layout.Strips.Concat(new[]{layout.Summary});
                return areas.All(r=>new Rectangle(Point.Empty,size).Contains(r) &&
                    pixels.GetPixel(r.Left+r.Width/2,r.Top+r.Height/2).A!=0);
            }
        }

        // 与桌面共用识别、时钟和提交路径。这里只允许绘制到内存，不创建窗体。
        sealed class Canvas : ISessionSurface {
            public Size ClientSize { get { return new Size(1440,810); } }
            public bool Visible { get; private set; }
            internal int Hides, Shows;
            internal bool Failed;
            internal Action<Advice> Presented;
            public bool CanShow() { return true; }
            public void Present(Placement layout, Advice advice, float scale) {
                Failed |= scale!=1 || !Paint(ClientSize,layout,advice);
                Presented(advice);
                Shows++;
                Visible=true;
            }
            public void Hide() { if (Visible) Hides++; Visible=false; }
            public void Dispose() { Hide(); }
        }

        const string Opening="穿针引线|升级：耀光|易损";
        const string Swapped="穿针引线|钢化你心|易损";
        const string Second="物理转魔法|升级：献祭|灵巧";

        // 只有这组自绘输入提供事先指定的可刷范围。换牌后不沿用旧池。
        static string[][] Pools(Snapshot s) {
            if (!s.Current.Names.SequenceEqual(Opening.Split('|'))) return null;
            return new string[][] { null, new[]{"钢化你心","不动如山","坦克引擎"}, null };
        }

        sealed class Step {
            internal readonly Bitmap Panel, History;
            internal readonly string Titles, Best, Refresh;
            internal readonly bool Fault, Bought;
            internal Step(Bitmap panel, Bitmap history, string titles=null, string best=null,
                string refresh="", bool bought=false, bool fault=false) {
                Panel=panel; History=history; Titles=titles; Best=best??titles;
                Refresh=refresh; Bought=bought; Fault=fault;
            }
            internal bool Matches(Advice advice) {
                return Titles!=null && advice.Tips.Select(t=>t.Title).SequenceEqual(Titles.Split('|')) &&
                    advice.Tips.Where(t=>t.Highlight).Select(t=>t.Title).SequenceEqual(new[]{Best}) &&
                    advice.Refresh==Refresh && (Refresh.Length==0 || advice.Tips[1].Label=="可刷新");
            }
        }

        static int Timed(Bitmap zero, Bitmap one, Bitmap shop) {
            using (var opening=OfflinePanel.Draw(960,380,32,false,"选择强化",Opening,"刷新0次|刷新2次|刷新0次",""))
            using (var swapped=OfflinePanel.Draw(960,380,32,false,"选择强化",Swapped,"刷新0次|刷新1次|刷新0次",""))
            using (var second=OfflinePanel.Draw(960,380,32,false,"选择强化",Second,"刷新0次|刷新1次|刷新0次",""))
            using (var two=OfflinePanel.Draw(640,210,32,false,"已选强化2","钢化你心|升级：献祭")) {
                return Play(new[]{
                    new Step(shop,zero,"基克的聚合"),
                    new Step(opening,zero,Opening,"穿针引线","中栏刷新找不动如山，余2次"),
                    new Step(swapped,zero,Swapped,"钢化你心"),
                    new Step(shop,one,"心之钢"),
                    new Step(shop,one,fault:true),
                    new Step(shop,one,"心之钢"),
                    new Step(shop,one,"千变者贾修",bought:true),
                    new Step(null,one,bought:true),
                    new Step(second,one,Second,"升级：献祭",bought:true),
                    new Step(shop,two,"日炎圣盾",bought:true),
                    new Step(shop,one,bought:true),
                    new Step(shop,two,"日炎圣盾",bought:true),
                    new Step(null,two,bought:true)
                });
            }
        }

        static int Play(Step[] steps) {
            var surface=new Canvas();
            var bytes=Encoding.UTF8.GetBytes(Response(false,11));
            var bought=Encoding.UTF8.GetBytes(Response(true,11));
            int stage=0, faults=0, result=1;
            int ui=Thread.CurrentThread.ManagedThreadId;
            Func<CancellationToken,string> read=token=>{
                if (Thread.CurrentThread.ManagedThreadId==ui) return null;
                var step=steps[Volatile.Read(ref stage)];
                var data=step.Bought ? bought : bytes;
                bool fault=step.Fault;
                var body=new MemoryStream(data,false);
                string text=ResponseBody.Read(body,200,data.Length+(fault ? 1 : 0),token);
                if (fault && text==null && !token.IsCancellationRequested) Interlocked.Increment(ref faults);
                return text;
            };
            Func<Bitmap> frame=()=>{
                var step=steps[stage];
                var image=new Bitmap(surface.ClientSize.Width,surface.ClientSize.Height);
                Draw(image,step.Panel,step.History);
                return image;
            };
            using (var loop=new ApplicationContext())
            using (var host=new SessionHost(surface,Pools))
            using (var sampler=new SessionSampler(host,read,frame,()=>1f))
            using (var monitor=new System.Windows.Forms.Timer { Interval=10 }) {
                long since=host.Now;
                int frames=0, hides=0, shows=0;
                bool rejected=false, wrong=false;
                // 首次显示就必须是新结果。过渡中漏撤、单帧提前显示都不能靠下一帧覆盖。
                surface.Presented=advice=>{
                    var expected=steps[stage];
                    wrong |= host.CompletedFrames-frames<2 || !expected.Matches(advice) ||
                        (stage>0 && steps[stage-1].Titles!=null && surface.Hides==hides);
                };
                host.Interrupted+=delegate {
                    if (steps[stage].Fault && Volatile.Read(ref faults)>0) rejected=true;
                };
                monitor.Tick+=delegate {
                    var step=steps[stage];
                    int completed=host.CompletedFrames-frames;
                    if (host.Now-since>4000) result=100+stage;
                    else if (surface.Failed || host.Visible!=(host.Current!=null)) result=120+stage;
                    else if (wrong) result=140+stage;
                    else if (host.Busy) return;
                    else if (step.Titles==null) {
                        if (host.Visible || (step.Fault ? !rejected : completed<2)) return;
                        result=0;
                    } else {
                        if (!host.Visible || surface.Shows==shows) return;
                        result=step.Matches(host.Current) && completed>=2 ? 0 : 160+stage;
                    }
                    if (result!=0 || stage==steps.Length-1) { loop.ExitThread(); return; }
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

        // 使用默认桌面的素材、系统 OCR 与同一回放入口。字幕和场景标签不参与推荐。
        static int DesktopPlayback() {
            var reader=new TitleReader();
            if (!reader.Available) return 50;
            var evidence=new Evidence();
            var scenes=Simulator.Scenes();
            var size=new Size(1440,810);
            string[] best={"吞噬灵魂","吞噬灵魂|星界躯体","","","坦克引擎","面包和黄油","","千变者贾修","","基克的聚合",""};
            if (scenes.Length!=best.Length) return 51;
            for (int i=0; i<scenes.Length; i++) {
                var scene=scenes[i];
                for (int pass=0; pass<2; pass++) {
                    using (var image=Simulator.Draw(scene,size,1)) {
                        var frame=Detector.Detect(image,reader);
                        var state=evidence.Step(frame,scene.Player);
                        if (frame.Phase!=scene.Phase || !frame.Names.SequenceEqual(scene.Labels) ||
                            frame.Remaining!=scene.Remaining) return 60+i;
                        if (pass==0) {
                            if (state.Ready) return 80+i;
                            continue;
                        }
                        var advice=Simulator.Recommend(state);
                        if (state.Chosen.Length!=scene.Player.ExpectedPicks || advice.Refresh!=(i==0 ? "暂不刷新" : "") ||
                            String.Join("|",advice.Tips.Where(t=>t.Highlight).Select(t=>t.Title))!=best[i] ||
                            (advice.Tips.Length==0)!=(best[i].Length==0)) return 80+i;
                        if (advice.Tips.Length==0) continue;
                        var layout=Layout.Place(new Rectangle(Point.Empty,size),frame.Phase,frame.Anchors,1,
                            !String.IsNullOrEmpty(advice.Refresh));
                        if (!Paint(size,layout,advice)) return 80+i;
                    }
                }
            }
            return 0;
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
                int result=System.Threading.Tasks.Task.Run(() => DesktopPlayback()).GetAwaiter().GetResult();
                return result==0 ? Timed(zero,one,shop) : result;
            }
        }
    }
}
