using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    // 按公开 16:9 测量值直接画四格。外框另由版本定义推算，测试不调用生产代码算坐标。
    internal static class CompactGridChecks {
        static readonly string[] Picks = { "钢化你心", "升级：献祭", "黎明使者的坚决", "吞噬灵魂" };
        static readonly string[] Keys = GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct().ToArray();
        static int Icon(string name) { return Array.IndexOf(Keys,GameData.Augments[name].SmallIcon)+1; }
        static void Check(bool ok, string tag) { if (!ok) throw new Exception("双列已选："+tag); }

        internal static Bitmap Scene(int width, int count, string fault="", int cards=0, bool gradient=false) {
            int height=(int)Math.Round(width*9.0/16);
            double s=height/1200.0;
            int x=(int)Math.Round(width*.5-676*s), y=height-(int)Math.Round(159*s);
            int side=(int)Math.Round(Math.Min(width*.0281,height*.05));
            var canvas=cards>0 ? SeparateChecks.Draw(width,height,cards,width/1920.0,"缺名单") : new Bitmap(width,height);
            using (var g=Graphics.FromImage(canvas)) {
                if (cards==0) {
                    g.Clear(Color.SlateGray);
                    if (fault!="单独") using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
                        g.DrawImageUnscaled(shop,width/2-360,50);
                }
                var box=new Rectangle(x,y,(int)Math.Round(228*s),height-y);
                if (gradient) using (var brush=new System.Drawing.Drawing2D.LinearGradientBrush(box,Color.Ivory,Color.Tan,90f))
                    g.FillRectangle(brush,box);
                else g.FillRectangle(Brushes.Ivory,box);
                for (int i=0;i<4;i++) {
                    if (fault=="缺"+i) continue;
                    int left=(int)Math.Round(((i%2==0 ? .2219 : .2539)+.01405)*width-.5*side);
                    int top=(int)Math.Round(((i<2 ? .8799 : .9368)+.025)*height-.5*side);
                    int key=i<count ? Icon(Picks[i]) : 0;
                    if (i==count && cards>0) key=OpeningStream.AvailableTile;
                    if (i==1 && fault=="重名") key=Icon(Picks[0]);
                    if (i==1 && fault=="冲突") key=Icon("吵闹鬼");
                    if (i==1 && fault=="断开") key=0;
                    if (i==1 && fault=="未知") key=1357;
                    if (i==3 && fault=="右下遮挡") key=1357;
                    using (var tile=GridChecks.Tile(key,60,true)) g.DrawImage(tile,left,top,side,side);
                }
                if (fault=="额外" || fault=="下方额外") using (var tile=GridChecks.Tile(Icon("不动如山"),60,true))
                    g.DrawImage(tile,x+(int)(15*s),y+(int)((fault=="额外" ? 12 : 81)*s),side,side);
                if (fault=="微弱") g.FillRectangle(Brushes.Beige,x+(int)(15*s),y+(int)(12*s),side,side);
            }
            return canvas;
        }

        internal static void Matrix() {
            var engine=new Analysis(OpeningStream.References());
            string json=AnalysisChecks.Sample("芮尔");
            int missed=0, wrong=0, tested=0, negatives=0;
            foreach (bool gradient in new[]{false,true})
            foreach (int w in new[]{1280,1366,1440,1600,1920,2048,2560,3200,3840}) {
                for (int count=0;count<=4;count++) using (var image=Scene(w,count,"单独",0,gradient)) {
                    var seen=engine.Scan(json,"双列",image);
                    tested++;
                    if (seen==null || seen.History==null) { Console.WriteLine("漏读宽度 "+w+" 数量 "+count); missed++; continue; }
                    if (!seen.Compact || !seen.History.Names.SequenceEqual(Picks.Take(count)) || seen.Count!=count) wrong++;
                }
                foreach (var fault in new[]{"缺0","缺1","缺2","缺3","重名","断开","额外","下方额外","微弱","未知","右下遮挡","冲突"})
                using (var image=Scene(w,4,fault,0,gradient)) {
                    negatives++;
                    var seen=engine.Scan(json,"反例",image);
                    if (seen!=null && (fault!="冲突" || seen.History!=null)) { wrong++; Console.WriteLine(w+fault); }
                }
            }
            Console.WriteLine("双列贴底 正例={0} 漏读={1} 反例={2} 误认={3}",tested,missed,negatives,wrong);
            Check(missed+wrong==0,"顺序或完整性");
        }

        internal static void Run() {
            var grid=OpeningStream.References();
            int transitions=0;
            foreach (int w in new[]{1280,1920}) foreach (int n in new[]{3,4}) {
                var engine=new Analysis(grid);
                long time=0;
                string json=AnalysisChecks.Sample("芮尔");
                using (var cards=Scene(w,0,"",n))
                using (var shop=Scene(w,1))
                using (var closed=Scene(w,1,"单独")) {
                    Action<Bitmap,int> step=(img,expected)=>{
                        var seen=engine.Scan(json,"首轮",img);
                        Check(seen!=null && seen.Compact && seen.Count==(img==cards ? 0 : 1),"开局名单 "+w+"/"+n);
                        Check(seen.Panel.HasAvailableSlot==(img==cards),"就绪状态");
                        Placement layout;
                        var tips=engine.Commit(seen,time+=100,1,out layout);
                        Check(tips.Tips.Length==expected && layout.Strips.Length==expected &&
                            !layout.Strips.Any(r=>r.IntersectsWith(seen.Owned)),"贴条 "+w+"/"+n+"/"+time+" 实际 "+tips.Tips.Length);
                    };
                    step(cards,0); step(cards,n); step(shop,0); step(shop,1); step(closed,0);
                    transitions++;
                }
            }
            long now=0;
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1920,1080) }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"仅离屏");
                owner.Show();
                using (var shop=Scene(1920,4))
                using (var other=Scene(1920,4,"右下遮挡"))
                using (var extra=Scene(1920,4,"微弱"))
                using (var host=new SessionHost(owner,null,()=>now,null,grid)) {
                    Func<Bitmap,bool> submit=img=>{ now+=100; return host.SubmitTimed(SessionChecks.TimedSample(400,9),img,1,now,now); };
                    foreach (var bad in new[]{other,extra}) {
                        for (int i=0;i<2;i++) {
                            Check(submit(shop),"无法送入"); SessionChecks.Drain(host);
                            Check(host.Visible==(i==1),"稳定展示 "+now);
                        }
                        Check(submit(shop) && host.Visible && !submit(shop) && host.Visible,"同图闪烁");
                        Check(!submit(bad) && !host.Visible,"识别忙时未撤回");
                        SessionChecks.Drain(host); Check(!host.Visible,"旧建议复活");
                    }
                }
                owner.Close();
            }
            Console.WriteLine("双列贴底 首轮至关店={0} 忙时撤回=2",transitions);
        }
    }
}
