using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    internal static class ExtraLabelChecks {
        static readonly string[] Names={"战争交响乐","循环往复","坦克引擎","吞噬灵魂"};

        // 左边界取公开记录的四个读数。三栏与另一档四栏取预告素材的宽度和间距比例。
        // 垂直位置、按钮、字体、已选图案均为独立假设。
        static Bitmap Scene(Size size, int n, bool measured, string kind, string bad, bool clearType) {
            int w=size.Width, h=size.Height;
            int width=(int)Math.Round(w*(measured ? .167 : .174));
            Func<double,int> px=d=>(int)Math.Round(d*width/364);
            int y=(int)Math.Round(h*237.0/1200);
            var image=new Bitmap(w,h);
            using (var g=Graphics.FromImage(image))
            using (var title=new Font("Microsoft YaHei",px(kind=="小字"?16:24),GraphicsUnit.Pixel))
            using (var tag=new Font("Microsoft YaHei",px(18),GraphicsUnit.Pixel))
            using (var ink=new SolidBrush(Color.FromArgb(210,230,240)))
            using (var dim=new SolidBrush(Color.FromArgb(145,190,205)))
            using (var fmt=new StringFormat { Alignment=StringAlignment.Center })
            using (var history=GridChecks.Panel(60,OpeningStream.AvailableTile)) {
                g.Clear(Color.SlateGray);
                g.TextRenderingHint=clearType ? TextRenderingHint.ClearTypeGridFit : TextRenderingHint.AntiAliasGridFit;
                g.DrawImageUnscaled(history,8,h-history.Height);
                for (int i=0;i<n;i++) {
                    int x=measured ? (int)Math.Round(new[]{256,642,1026,1410}[i]*w/2000.0)
                        : (int)Math.Round(w*(.5-.087+.2*(i-(n-1)*.5)));
                    int center=x+px(182);
                    g.FillRectangle(Brushes.MidnightBlue,x,y,width,px(586));
                    g.DrawString("命中时生效",title,Brushes.White,center,y+px(372),fmt);
                    g.FillRectangle(Brushes.DarkSlateGray,x+px(147),y+px(611),px(78),px(48));
                    int top=y+px(262);
                    if(kind=="上沿") top=(int)Math.Round(.397*h-.65*title.Size);
                    if(kind=="下沿") top=(int)Math.Round(.416*h-.65*title.Size);
                    string name=Names[i];
                    if(i==0) {
                        if(kind=="标记") {
                            string label=bad=="错字"?"全心！":bad=="缺符号"?"全新":bad=="另一张"?"灵巧":"全新！";
                            g.DrawString(label,tag,dim,x+px(bad=="错位"?182:110),y+px(239),fmt);
                        }
                        if(bad=="缺字") name="战争交响";
                        if(bad=="无名") name="";
                        if(bad=="多字") name+="？";
                        if(bad=="双行") g.DrawString("大力",tag,dim,x+px(230),y+px(239),fmt);
                    }
                    g.DrawString(name,title,ink,center,top,fmt);
                }
            }
            return image;
        }

        internal static void Run(bool clearType=false) {
            string json=AnalysisChecks.Sample("芮尔");
            var app=new Analysis(OpeningStream.References());
            int hit=0, missed=0, wrong=0, rejected=0;
            foreach(int w in new[]{1280,1920,2000,2560}) foreach(int group in new[]{0,3,4}) {
                int n=group==0?4:group;
                foreach(string kind in new[]{"上沿","下沿","小字","标记"})
                foreach(string bad in new[]{"","错字","缺符号","另一张","错位","缺字","无名","多字","双行"}) {
                    if(bad!="" && (group!=0 || (kind!="标记" && bad!="缺字" && bad!="无名" && bad!="多字" && bad!="双行"))) continue;
                    app.Reset();
                    using(var image=Scene(new Size(w,w*9/16),n,group==0,kind,bad,clearType)) {
                        var obs=app.Scan(json,"labels",image);
                        string where=w+" 组"+group+" "+kind+bad;
                        if(obs==null || obs.Panel.Phase!=Phase.Cards) {
                            if(bad=="") { missed++; Console.WriteLine("漏读 "+where); } else rejected++;
                            continue;
                        }
                        if(bad!="" || !obs.Panel.Names.SequenceEqual(Names.Take(n))) {
                            wrong++; Console.WriteLine("误判 "+where+" "+String.Join("/",obs.Panel.Names)); continue;
                        }
                        Placement layout;
                        if(app.Commit(obs,100,1,out layout).Tips.Length!=0) throw new Exception("首帧误显 "+where);
                        var advice=app.Commit(app.Scan(json,"labels",image),200,1,out layout);
                        if(!advice.Tips.Select(t=>t.Title).SequenceEqual(Names.Take(n)) || layout.Strips.Length!=n ||
                            layout.Strips.Any(r=>r.IntersectsWith(obs.Owned) || obs.Panel.Anchors.Any(r.IntersectsWith))) {
                            missed++; Console.WriteLine("未完整显示 "+where);
                        } else hit++;
                    }
                }
            }
            Console.WriteLine("外部卡距与标签 正确={0} 漏读={1} 误判={2} 拒绝={3} ClearType={4}",hit,missed,wrong,rejected,clearType);
            if(hit!=48 || rejected!=80 || wrong+missed>0) throw new Exception("外部卡距与标签");
        }
    }
}
