using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    internal static class SeparateChecks {
        static readonly string[] Names = { "火上浇油", "循环往复", "坦克引擎", "吞噬灵魂" };
        static readonly int[] Counts = { 2, 1, 0, 3 };
        static void Check(bool pass, string label) {
            if (!pass) throw new InvalidOperationException("分栏验证失败 " + label);
        }

        // 按设计图坐标独立绘制，测试端不调用定位器来生成预期值。
        internal static Bitmap Draw(int width, int height, int n, double scale, string fault) {
            var canvas = new Bitmap(width,height);
            Func<int,int> px = x => (int)Math.Round(x*scale);
            using (var g = Graphics.FromImage(canvas))
            using (var title = new Font("Microsoft YaHei",px(24),FontStyle.Regular,GraphicsUnit.Pixel))
            using (var number = new Font("Microsoft YaHei",px(18),FontStyle.Regular,GraphicsUnit.Pixel))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center })
            using (var owned = RegionReaderChecks.Draw(360,80,26,false,"已选强化0")) {
                g.Clear(Color.SlateGray);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                if (fault != "缺名单") g.DrawImageUnscaled(owned,12,height-85);
                int y = height/10;
                for (int i=0; i<n; ++i) {
                    if (fault == "缺" + i) continue;
                    int x = width/2 + px((2*i-n+1)*198 - 182);
                    g.FillRectangle(Brushes.MidnightBlue,x,y,px(364),px(586));
                    g.FillEllipse(Brushes.Teal,x+px(132),y+px(104),px(100),px(100));
                    string name = i != n-1 ? Names[i] : fault == "残缺" ? "未知词" : fault == "重名" ? Names[0] : Names[i];
                    g.DrawString(name,title,Brushes.White,x+px(182),y+px(262),fmt);
                    if (i!=0 || fault!="缺介绍") g.DrawString("连续命中时生效",number,Brushes.White,x+px(182),y+px(383),fmt);
                    if (i==1 && fault=="缺按钮") continue;
                    int by = y+px(611) + (fault=="错位" && i==0 ? 15 : 0);
                    g.FillRectangle(Brushes.DarkSlateGray,x+px(147),by,px(fault=="错版" ? 93 : 78),px(48));
                    if (fault!="缺次数" || i!=0) g.DrawString(Counts[i].ToString(),number,Brushes.White,x+px(200),by+px(12),fmt);
                }
            }
            return canvas;
        }

        internal static void Run() {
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
