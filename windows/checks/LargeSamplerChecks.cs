using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    internal static partial class FontSceneChecks {
        // 大于本机桌面的画布不创建窗口。实际画出贴条，不调用系统的分层窗口发布。
        sealed class DrawingSurface : ISessionSurface {
            public Size ClientSize { get; private set; }
            public bool Visible { get; private set; }
            internal int Shows, Hides;
            internal bool Failed;
            internal DrawingSurface(Size size) { ClientSize=size; }
            public bool CanShow() { return true; }
            public void Dispose() { Hide(); }
            public void Hide() { if (Visible) Hides++; Visible=false; }
            public void Present(Placement layout,Advice advice,float scale) {
                Shows++;
                Failed=true;
                if (layout.Strips.Length!=4 || !advice.Tips.Select(t=>t.Title).SequenceEqual(Titles)) return;
                var area=layout.Strips.Aggregate(Rectangle.Union);
                if (!new Rectangle(Point.Empty,ClientSize).Contains(area)) return;
                using (var painted=new Bitmap(area.Width,area.Height)) {
                    using (var g=Graphics.FromImage(painted)) {
                        g.TranslateTransform(-area.Left,-area.Top);
                        StripOverlay.Paint(g,layout,advice,scale);
                    }
                    foreach (var r in layout.Strips)
                        if (painted.GetPixel(r.X-area.Left+r.Width/2,r.Y-area.Top+r.Height/2).A==0) return;
                }
                Failed=false;
                Visible=true;
            }
        }

        internal static int LargeSampler() {
            var faces=ResolveFaces();
            var grid=BuildGrid();
            var json=SessionChecks.TimedSample(400,9);
            string icon=GameData.Augments[ChosenName].SmallIcon;
            foreach (int height in new[]{1440,1800,2160}) {
                var size=new Size(height*16/9,height);
                var draw=new DrawingSurface(size);
                var delays=new List<long>();
                var hides=new List<long>();
                var busy=new List<double>();
                int frames=0;
                using (var wrong=Draw(size,4,Defect.FirstTitleTypo,faces,icon,true))
                using (var normal=Draw(size,4,Defect.None,faces,icon,true))
                using (var lost=Draw(size,4,Defect.MissingButton,faces,icon,true))
                using (var host=new SessionHost(draw,references:grid)) {
                    Stripes(wrong,1);
                    Stripes(normal,1);
                    Stripes(lost,1);
                    Bitmap current=wrong;
                    using (var sampler=new SessionSampler(host,token=>json,()=>{
                        frames++; return (Bitmap)current.Clone();
                    },()=>1f)) {
                        Action<Func<bool>> wait=done=>{
                            long start=host.Now;
                            while (!done()) {
                                long stamp=Stopwatch.GetTimestamp();
                                int before=frames;
                                Application.DoEvents();
                                if (before!=frames) busy.Add((Stopwatch.GetTimestamp()-stamp)*1000.0/Stopwatch.Frequency);
                                Expect(!draw.Failed && host.Now-start<5000,"大画布自动采样超时或绘制错误，高="+height+" 帧="+frames+" 完成="+host.CompletedFrames+" 显示="+draw.Shows);
                                System.Threading.Thread.Sleep(1);
                            }
                        };
                        sampler.Start();
                        wait(()=>host.CompletedFrames>=1);
                        Expect(draw.Shows==0,"错字帧出现贴条");
                        for (int round=0;round<5;round++) {
                            int before=host.CompletedFrames;
                            long start=host.Now;
                            current=normal;
                            wait(()=>host.Visible);
                            delays.Add(host.Now-start);
                            Expect(host.CompletedFrames-before>=2 && host.Current!=null,"不足两帧显示");
                            int shows=draw.Shows;
                            wait(()=>draw.Shows>shows);
                            Expect(draw.Hides==round,"稳定画面误撤");
                            start=host.Now;
                            current=lost;
                            wait(()=>!host.Visible);
                            hides.Add(host.Now-start);
                            shows=draw.Shows;
                            // 残缺画面可能直接被拒绝，不计入完成帧。连续观察两个以上读取周期。
                            long hidden=host.Now;
                            int taken=frames;
                            wait(()=>host.Now-hidden>=400 && frames>=taken+2 && !host.Busy);
                            Expect(draw.Shows==shows && draw.Hides==round+1 && host.Current==null,"按钮缺失仍显示");
                        }
                        busy.Sort();
                        Console.WriteLine("自动采样 高={0} 画面={1} 完成={2} 换回毫秒={3} 撤回毫秒={4} 取图所在消息批次P95={5:F2}ms",
                            height,frames,host.CompletedFrames,String.Join(",",delays),String.Join(",",hides),busy[(int)Math.Ceiling(.95*busy.Count)-1]);
                    }
                }
            }
            return 0;
        }
    }
}
