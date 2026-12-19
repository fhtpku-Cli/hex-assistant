using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    internal static class InkChecks {
        static Bitmap Image(string name, int px, FontFamily family, FontStyle style, int shift, bool body, bool flat, int height=0) {
            Func<int,int> u=d=>(int)Math.Round(height==0 ? d*px/24.0 : d*height/1200.0);
            var card=new Bitmap(u(364),u(586));
            using(var g=Graphics.FromImage(card))
            using(var title=new Font(family,px,style,GraphicsUnit.Pixel))
            using(var details=new Font(family,u(20),FontStyle.Regular,GraphicsUnit.Pixel))
            using(var gold=new SolidBrush(Color.FromArgb(242,213,149)))
            using(var fill=new LinearGradientBrush(new Rectangle(Point.Empty,card.Size),Color.FromArgb(16,23,49),Color.FromArgb(39,50,71),28f))
            using(var grain=new HatchBrush(HatchStyle.Percent10,Color.FromArgb(7,Color.White),Color.Transparent))
            using(var fmt=new StringFormat { Alignment=StringAlignment.Center }) {
                g.Clear(Color.MidnightBlue);
                if (!flat) { g.FillRectangle(fill,0,0,card.Width,card.Height); g.FillRectangle(grain,0,0,card.Width,card.Height); }
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.DrawString(name,title,gold,u(182),u(262+shift),fmt);
                if(body) g.DrawString("连续命中时生效",details,Brushes.Ivory,u(182),u(386),fmt);
            }
            return card;
        }

        internal static void Run() {
            var reader=new RegionReader();
            string[] positive={"火上浇油","循环往复","坦克引擎","吞噬灵魂","急救用具","大力","不动如山","珠光护手","全心为你","潘朵拉的盒子","灵巧","回归基本功"};
            string[] invalid={"吞噬灵","循环往复？","火上涂油","坦克引擎！","珠光护乎","大刀","太力","珠光护手+","全心为","没法力","火上浇由","","灵七","急救用其","不动入山"};
            int errors=0;
            foreach (var font in new[]{"Microsoft YaHei","DengXian","SimHei","Microsoft YaHei Bold"})
            using (var family=new FontFamily(font.Replace(" Bold",""))) {
                var style=font.EndsWith(" Bold") ? FontStyle.Bold : FontStyle.Regular;
                int full=0, raised=0, wrong=0, negative=0, control=0;
                foreach (int px in new[]{16,22,29}) foreach (int dy in new[]{0,-22}) {
                    foreach (string word in positive.Concat(invalid)) {
                        bool ok=positive.Contains(word);
                        using (var img=Image(word,px,family,style,dy,true,false)) {
                            var seen=reader.ReadSeparate(img,new[]{new Rectangle(Point.Empty,img.Size)}).Names.SingleOrDefault();
                            if(!ok) negative++;
                            if (seen!=null) {
                                if(!ok || seen!=word) { Console.WriteLine("错认 "+font+" "+px+" "+dy+" "+word+" => "+seen); wrong++; }
                                else if (dy==0) full++; else raised++;
                            }
                        }
                    }
                    // 标题旁边还有一段颜色较暗的文字，不能只保留高亮部分。
                    foreach (var color in new[]{Color.FromArgb(145,138,126),Color.FromArgb(94,87,80)})
                    using (var img=Image(positive[0],px,family,style,dy,true,false)) {
                        using (var g=Graphics.FromImage(img))
                        using (var pen=new Font(family,px,style,GraphicsUnit.Pixel))
                        using (var dim=new SolidBrush(color)) {
                            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                            g.DrawString("？",pen,dim,img.Width/2+px*3,(int)Math.Round((262+dy)*px/24.0));
                        }
                        negative++;
                        if (reader.ReadSeparate(img,new[]{new Rectangle(Point.Empty,img.Size)}).Names.Length>0) wrong++;
                    }
                    foreach (bool flat in new[]{true,false}) using(var img=Image(positive[0],px,family,style,dy,flat,flat)) {
                        var seen=reader.ReadSeparate(img,new[]{new Rectangle(Point.Empty,img.Size)}).Names.SingleOrDefault();
                        if (flat && seen==positive[0]) control++;
                        if (!flat) { negative++; if (seen!=null) wrong++; }
                    }
                }
                if (full!=36 || raised!=36 || control!=6 || negative!=108) errors++;
                errors+=wrong;
                Console.WriteLine("字体 {0} {1} 原位={2}/36 上移={3}/36 纯底对照={4}/6 无效={5} 错认={6}",family.Name,style,full,raised,control,negative,wrong);
            }
            if(errors>0) throw new Exception("渐变卡面漏读或误报");
        }

        // 卡框随画面高度缩放，字号却按设计值分别取整；取整后的整词仍须读对。
        internal static void Rounding() {
            var reader=new RegionReader();
            string[] positive={"火上浇油","循环往复","坦克引擎","吞噬灵魂","大力","灵巧"};
            string[] invalid={"火上涂油","全心为","循环往复？"};
            int hit=0, total=0, raisedHit=0, raisedTotal=0, negatives=0, wrong=0;
            foreach (var font in new[]{"Microsoft YaHei","DengXian"})
            using (var family=new FontFamily(font))
            foreach (int design in new[]{22,24})
            foreach (int height in new[]{768,900,1080,1440}) {
                double exact=design*height/1200.0;
                foreach (int px in new[]{(int)Math.Floor(exact),(int)Math.Ceiling(exact)}.Distinct())
                foreach (int shift in new[]{0,-22}) {
                    foreach (string word in positive.Concat(invalid)) {
                        bool ok=positive.Contains(word);
                        using (var img=Image(word,px,family,FontStyle.Regular,shift,true,false,height)) {
                            var seen=reader.ReadSeparate(img,new[]{new Rectangle(Point.Empty,img.Size)}).Names.SingleOrDefault();
                            if (ok) {
                                total++;
                                if (shift!=0) raisedTotal++;
                                if (seen==word) { hit++; if (shift!=0) raisedHit++; }
                                else Console.WriteLine("字号取整漏读 {0} 设计{1} 字{2} 高{3} 移{4}: {5} => {6}",font,design,px,height,shift,word,seen??"无");
                            } else {
                                negatives++;
                                if (seen!=null) {
                                    wrong++;
                                    Console.WriteLine("字号取整错认 {0} 设计{1} 字{2} 高{3} 移{4}: {5} => {6}",font,design,px,height,shift,word,seen);
                                }
                            }
                        }
                    }
                }
            }
            Console.WriteLine("字号取整 正例={0}/{1} 上移={2}/{3} 反例={4} 错认={5}",hit,total,raisedHit,raisedTotal,negatives,wrong);
            if (total!=360 || raisedTotal!=180 || negatives!=180 || hit!=total || raisedHit!=raisedTotal || wrong>0) throw new Exception("字号取整漏读或误报");
        }
    }
}
