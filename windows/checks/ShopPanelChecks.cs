using System;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class ShopPanelChecks {
        // 以 1600×1200 设计稿的原始坐标绘制控件中心，不使用定位器的裁剪函数。
        internal static Bitmap Draw(double scale, bool rim, string fault, out Rectangle panel, string style="", int[] tabs=null) {
            Func<double,int> px = value => (int)Math.Round(value*scale);
            int x = rim ? 261 : 265, y = rim ? 175 : 180;
            panel = new Rectangle(rim ? 32 : 78, rim ? 35 : 16,px(rim ? 1091 : 1080),px(rim ? 784 : 775));
            var image = new Bitmap(panel.Width+530,panel.Height+120);
            using (var gray=new SolidBrush(Color.FromArgb(52,52,138)))
            using (var g=Graphics.FromImage(image))
            using (var font=new Font("Microsoft YaHei",Math.Max(10,px(16)),GraphicsUnit.Pixel))
            using (var fmt=new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center })
            using (var owned=RegionReaderChecks.Draw(320,76,24,false,"已选强化0")) {
                g.Clear(Color.LightSlateGray);
                g.FillRectangle(Brushes.MidnightBlue,panel);
                g.DrawImageUnscaled(owned,panel.Right+55,30);
                g.TranslateTransform(panel.Left,panel.Top);
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                Action<string,int,int> word=(s,cx,cy)=> {
                    if (fault==s) return;
                    Brush ink=s=="附加" && fault=="灰字" ? (Brush)gray : Brushes.Ivory;
                    if (style=="页签"+s) g.FillRectangle(Brushes.SteelBlue,px(cx-x-107),px(cy-y-24),px(215),px(49));
                    if (s=="购买" && style=="禁用") ink=Brushes.SlateGray;
                    if (s=="所有物品" && style=="高亮") ink=Brushes.Gold;
                    if (s=="出售" && style=="悬停") {
                        g.FillRectangle(Brushes.SteelBlue,px(cx-x-54),px(cy-y-21),px(108),px(42));
                    }
                    g.DrawString(s,font,ink,px(cx-x),px(cy-y),fmt);
                };
                if (tabs==null) word("推荐",380,212);
                else {
                    word(fault=="页签错字" ? "取消" : "推荐",265+tabs[0],212);
                    if (fault=="夹缝" || fault=="灰字") word("附加",265+tabs[3],212);
                    if (fault=="末尾") word("附加",265+658,212);
                    word("可合成",1051,218);
                }
                word("所有物品",tabs==null ? 595 : 265+tabs[1],212);
                word(fault=="重名" ? "所有物品" : "配装方案",tabs==null ? 810 : 265+tabs[2],212);
                word(fault=="换位" ? "撤销" : "出售",337,917);
                word(fault=="换位" ? "出售" : "撤销",449,917);
                word(fault=="错字" ? "购入" : "购买",1130,fault=="同排" ? 917 : 641);
                for(int i=0;i<5;i++) for(int j=0;j<6;j++)
                    g.FillEllipse(Brushes.CadetBlue,px(345-x+89*j),px(340-y+94*i),px(42),px(42));
                word("已拥有的装备",1110,815);
            }
            return image;
        }

        static void Check(bool pass,string label) {
            if (!pass) throw new InvalidOperationException("商店切换："+label);
        }

        static void Transitions() {
            int total=0;
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None,Opacity=0,ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(-24000,-23000,1440,810) }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(new Rectangle(-24000,-23000,2800,1750)),"必须离屏");
                owner.Show();
                foreach (double scale in new[]{.7,1,1.5}) foreach (bool rim in new[]{false,true}) {
                    Rectangle shop,ignore;
                    using (var open=Draw(scale,rim,"",out shop))
                    using (var list=(Bitmap)open.Clone()) {
                        using (var g=Graphics.FromImage(list)) {
                            g.FillRectangle(Brushes.DarkSeaGreen,shop.Left+shop.Width/10,shop.Top+shop.Height/5,
                                shop.Width/3,shop.Height/3);
                        }
                        owner.ClientSize=open.Size;
                        Application.DoEvents();
                        long now=0;
                        string json=SessionChecks.TimedSample(400,9);
                        using (var host=new SessionHost(owner,null,()=>now)) {
                            Func<Bitmap,bool> send=b=>{ now+=60; return host.SubmitTimed(json,b,1,now,now); };
                            Action confirm=()=>{
                                for (int i=0;i<2;i++) {
                                    Check(send(open),"未接收完整店面");
                                    SessionChecks.Drain(host);
                                    Check(host.Visible==(i==1),"未按两帧恢复 "+scale+"/"+rim+"/"+total);
                                }
                            };
                            confirm();
                            foreach (bool busy in new[]{false,true})
                            foreach (string fault in new[]{"推荐","所有物品","配装方案","出售","撤销","购买","错字","换位","同排"})
                            using (var lost=Draw(scale,rim,fault,out ignore)) {
                                string label=scale+"/"+rim+"/"+busy+"/"+fault;
                                Check(send(open) && host.Visible,"同图闪烁 "+label);
                                if (!busy) SessionChecks.Drain(host);
                                Check(send(list)!=busy && host.Visible,"浏览商品导致撤回 "+label);
                                if (!busy) SessionChecks.Drain(host);
                                Check(host.Visible && send(lost)!=busy && !host.Visible && host.Current==null,"原位变化残留 "+label);
                                SessionChecks.Drain(host);
                                Check(!host.Visible && host.Current==null,"旧任务回填 "+label);
                                confirm();
                                total++;
                            }
                        }
                    }
                }
                owner.Close();
            }
            Console.WriteLine("店面留框：控件变化立即撤回、列表变更保持、重新确认共 {0} 组",total);
        }

        static void Styles() {
            int ready=0, missing=0;
            foreach (double scale in new[]{.7,.85,1,1.25,1.5,2}) foreach (bool rim in new[]{false,true}) {
                Rectangle shop,ignored;
                var app=new Analysis();
                string sample=SessionChecks.TimedSample(400,9);
                using (var original=Draw(scale,rim,"",out shop)) {
                    var first=new CardChanges(original,PanelLocator.ShopControls(shop),true,shopControls:true);
                    foreach (string style in new[]{"高亮","悬停","禁用"})
                    using (var image=Draw(scale,rim,"",out ignored,style))
                    using (var bad=Draw(scale,rim,style=="禁用" ? "撤销" : "购买",out ignored,style)) {
                        string label=scale+"/"+rim+"/"+style;
                        var reading=app.Scan(sample,"controls",image);
                        var absent=app.Scan(sample,"controls",bad);
                        var current=first.Resample(image);
                        Check(!first.Differs(current) && reading!=null && reading.Panel.Phase==Phase.Shop,
                            "控件换色误撤 "+label);
                        ready++;
                        Check(current.Differs(current.Resample(bad)) && (absent==null || absent.Panel.Phase!=Phase.Shop),
                            "换色掩盖缺键 "+label);
                        missing++;
                    }
                }
            }
            Console.WriteLine("商店控件变色：正常保留={0} 缺字撤下={1}",ready,missing);
        }

        internal static void Run() {
            Styles();
            Transitions();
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