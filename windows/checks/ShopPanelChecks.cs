using System;
using System.Drawing;
using System.Drawing.Text;

namespace HexAssistant {
    internal static class ShopPanelChecks {
        // 以 1600×1200 设计稿的原始坐标绘制控件中心，不使用定位器的裁剪函数。
        static Bitmap Draw(double scale, bool rim, string fault, out Rectangle panel) {
            Func<double,int> px = value => (int)Math.Round(value*scale);
            int x = rim ? 261 : 265, y = rim ? 175 : 180;
            panel = new Rectangle(rim ? 32 : 78, rim ? 35 : 16,px(rim ? 1091 : 1080),px(rim ? 784 : 775));
            var image = new Bitmap(panel.Width+530,panel.Height+120);
            using (var g=Graphics.FromImage(image))
            using (var font=new Font("Microsoft YaHei",Math.Max(10,px(16)),GraphicsUnit.Pixel))
            using (var fmt=new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center })
            using (var owned=RegionReaderChecks.Draw(320,76,24,false,"已选强化0")) {
                g.Clear(Color.LightSlateGray);
                g.FillRectangle(Brushes.MidnightBlue,panel);
                g.DrawImageUnscaled(owned,panel.Right+55,30);
                g.TranslateTransform(panel.Left,panel.Top);
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                Action<string,int,int> word=(s,cx,cy)=> { if (fault!=s) g.DrawString(s,font,Brushes.Ivory,px(cx-x),px(cy-y),fmt); };
                word("推荐",380,212); word("所有物品",595,212); word("配装方案",810,212);
                word(fault=="换位" ? "撤销" : "出售",337,917);
                word(fault=="换位" ? "出售" : "撤销",449,917);
                word(fault=="错字" ? "购入" : "购买",1130,fault=="同排" ? 917 : 641);
                for(int i=0;i<5;i++) for(int j=0;j<6;j++)
                    g.FillEllipse(Brushes.CadetBlue,px(345-x+89*j),px(340-y+94*i),px(42),px(42));
                word("已拥有的装备",1110,815);
            }
            return image;
        }

        internal static void Run() {
            var reader=new RegionReader();
            int count;
            using (var owned=RegionReaderChecks.Draw(864,620,28,true,"已选强化1","吞噬灵魂"))
            using (var cards=RegionReaderChecks.Draw(864,620,28,true,"选择强化","火上浇油|循环往复|坦克引擎")) {
                if (reader.Read(owned,out count).Phase!=Phase.Chosen || count!=1 || reader.Read(cards,out count).Phase!=Phase.Cards)
                    throw new Exception("同形已选和候选不能被当作商店");
            }
            int hits=0,miss=0,wrong=0,rejected=0;
            string json=AnalysisChecks.Sample("芮尔");
            foreach (double scale in new[]{.7,.85,1,1.25,1.5,2}) foreach (bool rim in new[]{false,true}) {
                var app=new Analysis();
                long time=0;
                foreach (string fault in new[]{"","出售","撤销","购买","推荐","配装方案","所有物品","换位","同排","错字"}) {
                    Rectangle panel;
                    using (var image=Draw(scale,rim,fault,out panel)) {
                        for (int i=0;i<2;i++) {
                            var obs=app.Scan(json,"shop",image);
                            Placement layout;
                            var tips=app.Commit(obs,time+=100,1,out layout);
                            bool open=obs!=null && obs.Panel.Phase==Phase.Shop;
                            if (fault!="") {
                                if (open || tips.Tips.Length!=0 || layout.Strips.Length!=0) { wrong++; Console.WriteLine("误判 {0} {1} {2}",scale,rim,fault); }
                                else if (i==1) rejected++;
                            } else if (!open || obs.Panel.Anchors[0]!=panel || tips.Tips.Length!=i ||
                                (i==1 && layout.Strips[0].IntersectsWith(panel))) {
                                Console.WriteLine("漏读或布局错误 {0} {1} {2}",scale,rim,i); miss++; break;
                            } else if (i==1) hits++;
                        }
                    }
                }
            }
            Console.WriteLine("店面布局 正例{0} 漏读{1} 误判{2} 反例拒绝{3}",hits,miss,wrong,rejected);
            if (miss+wrong!=0 || hits!=12 || rejected!=108) throw new Exception("商店区域验证失败");
        }
    }
}