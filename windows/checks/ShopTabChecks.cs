using System;
using System.Drawing;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class ShopTabChecks {
        // 输入区内三个文字中心和一个干扰位置。最后一组按公开模板宽度模拟三个相邻页签。
        static readonly int[][] Tabs = {
            new[]{80,220,380,300}, new[]{95,270,460,365}, new[]{100,255,515,380},
            new[]{72,171,268,510}, new[]{115,330,545,225}
        };
        static readonly string[] Titles = { "推荐", "所有物品", "配装方案" };
        static readonly string[] Faults = { "推荐", "所有物品", "配装方案", "重名", "页签错字", "夹缝", "灰字", "末尾" };

        static void Check(bool pass, string label) {
            if (!pass) throw new InvalidOperationException("商店页签："+label);
        }

        internal static void Run() {
            int hits=0, rejected=0, hovered=0, withdrawn=0;
            string json=SessionChecks.TimedSample(400,9);
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0, ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual, Bounds=new Rectangle(-24000,-23000,1440,810) }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(new Rectangle(-24000,-23000,2800,1750)),"必须离屏");
                owner.Show();
                foreach (var tabs in Tabs)
                foreach (double scale in new[]{.7,.85,1,1.25,1.5,2})
                foreach (bool rim in new[]{false,true}) {
                    string tag=tabs[0]+"/"+scale+"/"+rim;
                    Rectangle shop,ignored;
                    using (var open=ShopPanelChecks.Draw(scale,rim,"",out shop,"",tabs)) {
                        var app=new Analysis();
                        var first=new CardChanges(open,PanelLocator.ShopControls(shop),true,shopControls:true);
                        if (tabs[0]==115) foreach (var title in Titles)
                        using (var highlight=ShopPanelChecks.Draw(scale,rim,"",out ignored,"页签"+title,tabs)) {
                            var obs=app.Scan(json,"shop",highlight);
                            Check(obs!=null && obs.Panel.Phase==Phase.Shop && !first.Differs(first.Resample(highlight)),"悬停 "+title+tag);
                            hovered++;
                        }
                        owner.ClientSize=open.Size;
                        Application.DoEvents();
                        long now=0;
                        using (var host=new SessionHost(owner,null,()=>now)) {
                            Func<Bitmap,bool> send=b=>{ now+=60; return host.SubmitTimed(json,b,1,now,now); };
                            Action confirm=()=>{
                                for (int i=0;i<2;i++) {
                                    Check(send(open),"完整画面 "+tag);
                                    SessionChecks.Drain(host);
                                    Check(host.Visible==(i==1) && (i==0 ? host.Current==null : host.Current.Tips.Length==1),"双帧确认 "+tag);
                                }
                            };
                            confirm();
                            hits++;
                            foreach (string fault in Faults)
                            using (var bad=ShopPanelChecks.Draw(scale,rim,fault,out ignored,"",tabs)) {
                                string label=tag+"/"+fault;
                                Check(first.Differs(first.Resample(bad)),"未发现变化 "+label);
                                var obs=app.Scan(json,"shop",bad);
                                Check(obs==null || obs.Panel.Phase!=Phase.Shop,"整窗误判 "+label);
                                rejected++;
                                if (scale!=1 || (fault!="灰字" && fault!="末尾" && fault!="所有物品")) continue;
                                // 旧任务还在识别、空闲、只有新画面三条路径均须立即撤回。
                                for (int mode=0;mode<3;mode++) {
                                    if (mode==0) Check(send(open) && host.Visible,"原图闪烁 "+label);
                                    if (mode==2) { now+=45; host.ReceiveFrame(null,0,bad,1,now); }
                                    else Check(send(bad)==(mode==1),"接收状态 "+label);
                                    Check(!host.Visible && host.Current==null,"未立即撤回 "+label);
                                    SessionChecks.Drain(host);
                                    Check(!host.Visible && host.Current==null,"旧任务回填 "+label);
                                    confirm();
                                    withdrawn++;
                                }
                            }
                        }
                    }
                }
                owner.Close();
            }
            Console.WriteLine("商店页签 双帧显示 {0} 整窗及快速拒绝 {1} 悬停保持 {2} 撤回与重开 {3}",hits,rejected,hovered,withdrawn);
        }
    }
}
