using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static partial class SeparateChecks {
        static void Check(bool pass, string label) {
            if (!pass) throw new InvalidOperationException("分栏验证失败 " + label);
        }

        // 1600×1200 的默认、换边及上移背景坐标。候选间距和就绪图案仍来自自绘场景。
        static void SideChanges() {
            var grid=OpeningStream.References();
            var json=AnalysisChecks.Sample("芮尔");
            int shown=0, hidden=0;
            foreach (int n in new[]{3,4}) foreach (int y in new[]{1041,734}) {
                var app=new Analysis(grid);
                long time=0;
                foreach (int x in new[]{124,1213,124})
                using (var canvas=Draw(1600,1200,n,1,"缺名单"))
                using (var icons=GridChecks.Panel(60,OpeningStream.AvailableTile)) {
                    using (var g=Graphics.FromImage(canvas)) g.DrawImageUnscaled(icons,x,y);
                    var box=new Rectangle(x,y,228,159);
                    // 三栏左侧按钮从 x=369 开始，左上移背景到 x=352。其余上移组合均遮住按钮。
                    bool clear=y==1041 || (n==3 && x==124);
                    for (int k=0;k<2;k++) {
                        var input=app.Scan(json,"side",canvas);
                        Check(clear ? input!=null && input.Owned==box : input==null,"换边识别 "+n+"/"+box);
                        Placement layout;
                        var tips=app.Commit(input,time+=100,1,out layout);
                        int want=clear && k==1 ? n : 0;
                        Check(tips.Tips.Length==want && layout.Strips.Length==want,"换边确认 "+n+"/"+box);
                        if (want>0) Check(layout.Strips.All(r=>!r.IntersectsWith(box) &&
                            !input.Panel.Anchors.Any(r.IntersectsWith) && (y==1041 ? r.Top>=779 : r.Bottom<=120)),"换边遮挡");
                    }
                    if (clear) shown++; else hidden++;
                }
            }
            Console.WriteLine("已选栏换边：可见={0} 实际遮挡={1}",shown,hidden);
        }

        internal static void Run() {
            SideChanges();
            var json = AnalysisChecks.Sample("芮尔");
            long t = 0;
            var app = new Analysis();
            int good=0, bad=0;
            Placement layout;
            foreach (var size in new[] { new Size(1280,720), new Size(1920,1080), new Size(2560,1440) })
            foreach (int n in new[] { 3, 4 }) {
                double scale = size.Width==1280 ? .75 : size.Width==1920 ? 1 : 1.25;
                foreach (string fault in new[] { "", "缺次数", "缺名单", "错版", "缺按钮", "缺介绍", "错位", "重名", "残缺", "缺0", "缺1", "缺2", "缺"+(n-1) }.Distinct())
                using (var canvas = Draw(size.Width,size.Height,n,scale,fault)) {
                    string tag = size.Width + "/" + n + "/" + fault;
                    app.Interrupt();
                    for (int i=0; i<2; ++i) {
                        var obs = app.Scan(json,"independent",canvas);
                        bool pass = fault=="" || fault=="缺次数";
                        if (pass) {
                            Check(obs != null && obs.Count==0 && obs.Panel.Names.SequenceEqual(Names.Take(n)),tag+" 卡名");
                            Check(obs.Panel.SlotRemaining==null && obs.Panel.Remaining==-1,tag+" 装饰数字不能代表次数");
                            Check(obs.Panel.CanReroll==null && obs.Panel.Golden==null,tag+" 状态未知");
                        }
                        var advice = app.Commit(obs,t+=100,1f,out layout);
                        int expected = pass && i==1 ? n : 0;
                        Check(advice.Tips.Length==expected && layout.Strips.Length==expected && string.IsNullOrEmpty(advice.Refresh),tag+" 展示 预期="+expected+" 贴条="+layout.Strips.Length+" 建议="+advice.Tips.Length+" 刷新="+advice.Refresh);
                        if (expected>0) {
                            Check(advice.Tips.Select(v => v.Title).SequenceEqual(Names.Take(n)),tag+" 乱序");
                            Check(layout.Strips.All(r => !obs.Panel.Anchors.Any(r.IntersectsWith) && !r.IntersectsWith(obs.Owned)),tag+" 遮挡");
                            good++;
                        } else if (!pass && i==1) bad++;
                    }
                }
            }
            Console.WriteLine("独立卡框通过={0} 反例静默={1}",good,bad);
        }
    }
}
