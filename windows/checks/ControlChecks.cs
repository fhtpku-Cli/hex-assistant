using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace HexAssistant {
    internal static class ControlChecks {
        static void SolidEdges() {
            var json=AnalysisChecks.Sample("芮尔");
            var engine=new Analysis();
            foreach (int h in new[]{720,1080,1440}) foreach (int n in new[]{3,4})
            using (var image=SeparateChecks.Draw(h*16/9,h,n,h/1080.0,"")) {
                var initial=engine.Scan(json,"边框",image);
                var r=initial.Buttons[1];
                using (var g=Graphics.FromImage(image))
                using (var fill=new SolidBrush(Color.FromArgb(109,125,138))) g.FillRectangle(fill,r);
                var valid=engine.Scan(json,"边框",image);
                if (valid==null || valid.Panel.Phase!=Phase.Cards || PanelPresence.Missing(image,initial.Buttons,true))
                    throw new Exception("弱对比纯色框误撤 "+h+"/"+n);
                using (var g=Graphics.FromImage(image)) g.FillRectangle(Brushes.White,r.X,r.Top-3,r.Width,1);
                var invalid=engine.Scan(json,"边框",image);
                if ((invalid!=null && invalid.Panel.Phase==Phase.Cards) || !PanelPresence.Missing(image,initial.Buttons,true))
                    throw new Exception("纯色框多一条边仍显示 "+h+"/"+n);
            }
        }

        internal static void Run() {
            SolidEdges();
            var app = new Analysis();
            var json = AnalysisChecks.Sample("芮尔");
            int total = 0, misses = 0, wrong = 0, negatives = 0;
            foreach (int width in new[]{960,1280,1920,2560,3440,3840})
            foreach (int n in new[]{3,4}) {
                int height = width==3440 ? 1440 : width*9/16;
                double scale = Math.Min(width/1700.0, height/1050.0);
                Func<int,int> px = v => (int)Math.Round(v*scale);
                foreach (string fault in new[]{"渐变","混合","偏移","缺失","错位","过宽","断边","仅两侧","仅上下"})
                using (var canvas = SeparateChecks.Draw(width,height,n,scale,"")) {
                    bool valid = fault=="渐变" || fault=="混合" || fault=="偏移";
                    var boxes = new Rectangle[n];
                    using (var g = Graphics.FromImage(canvas)) {
                        for (int i=0; i<n; ++i) {
                            int x = width/2 + px((2*i-n+1)*198-182) + px(147);
                            int y = height/10 + px(611);
                            var r = new Rectangle(x,y,px(78),px(48));
                            boxes[i]=r;
                            if (fault=="混合" && i%2==0) continue;
                            g.FillRectangle(Brushes.SlateGray,r);
                            if (i==1) {
                                if (fault=="缺失") continue;
                                if (fault=="错位") r.Offset(0,9);
                                if (fault=="偏移") r.Offset(1,-1);
                                if (fault=="过宽") r.Width+=9;
                            }
                            boxes[i]=r;
                            using (var fill=new LinearGradientBrush(r,Color.FromArgb(12,25,38),Color.FromArgb(44,48,74),36f))
                                g.FillRectangle(fill,r);
                            if (i!=1) continue;
                            if (fault=="断边") g.FillRectangle(Brushes.SlateGray,x+r.Width/3,y,r.Width/3,5);
                            if (fault=="仅两侧") g.FillRectangle(Brushes.SlateGray,x+4,y,r.Width-8,r.Height);
                            if (fault=="仅上下") g.FillRectangle(Brushes.SlateGray,x,y+4,r.Width,r.Height-8);
                        }
                    }
                    var obs=app.Scan(json,"gradient",canvas);
                    bool read=obs!=null && obs.Panel.Phase==Phase.Cards;
                    if (valid) {
                        total++;
                        if (!read) { misses++; Console.WriteLine("漏读 {0}/{1}/{2}",width,n,fault); }
                        else if (obs.Buttons==null || !boxes.SequenceEqual(obs.Buttons) || PanelPresence.Missing(canvas,obs.Buttons,true) ||
                            obs.Panel.Names.Length!=n || obs.Panel.Remaining!=-1 || obs.Panel.SlotRemaining!=null ||
                            obs.Panel.Anchors.Where((a,i)=>!a.Contains(boxes[i])).Any()) wrong++;
                    } else { negatives++; if (read) { wrong++; Console.WriteLine("误放 {0}/{1}/{2}",width,n,fault); } }
                }
            }
            Console.WriteLine("分栏按钮：有效{0} 漏读{1} 错误{2} 反例{3}",total,misses,wrong,negatives);
            if (misses+wrong!=0) throw new Exception("分栏按钮边缘核对失败");
        }
    }
}