using System;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;

namespace HexAssistant {
    // 固定输入，不读取用户文件、窗口或标准输入。只用进程退出码报告首次不符的阶段。
    internal static class OfflineDiagnostic {
        static string Response(bool bought) {
            const string id="自检#1";
            object[] items=bought ? new object[]{new {slot=0,itemID=3084}} : new object[0];
            return new JavaScriptSerializer().Serialize(new {
                gameData=new { gameMode="KIWI", mapNumber=12, gameTime=400 },
                activePlayer=new { riotId=id, currentGold=500 },
                allPlayers=new[]{new { riotId=id, championName="芮尔", level=9, items }}
            });
        }

        static bool Paint(Size size, Placement layout, Advice advice) {
            if (layout.Strips.Length!=advice.Tips.Length) return false;
            using (var pixels=new Bitmap(size.Width,size.Height)) {
                using (var g=Graphics.FromImage(pixels)) StripOverlay.Paint(g,layout,advice,1);
                return layout.Strips.All(r=>new Rectangle(Point.Empty,size).Contains(r) &&
                    pixels.GetPixel(r.Left+r.Width/2,r.Top+r.Height/2).A!=0);
            }
        }

        internal static int Run() {
            const string names="钢化你心|火上浇油|循环往复";
            var analysis=new Analysis();
            string before=Response(false), after=Response(true);
            long time=0;
            using (var canvas=new Bitmap(1440,810))
            using (var cards=OfflinePanel.Draw(960,380,32,false,"选择强化",names,"刷新2次|刷新1次|刷新0次",""))
            using (var zero=OfflinePanel.Draw(640,120,32,false,"已选强化0"))
            using (var one=OfflinePanel.Draw(640,210,32,false,"已选强化1","钢化你心"))
            using (var shop=OfflinePanel.Draw(720,300,32,true,"装备商店","","出售|购买")) {
                for (int stage=0;stage<5;stage++) {
                    Bitmap panel=stage==0 ? cards : stage==2 || stage==3 ? shop : null;
                    Bitmap history=stage==0 ? zero : one;
                    using (var g=Graphics.FromImage(canvas)) {
                        g.Clear(Color.SlateGray);
                        if (panel!=null) g.DrawImageUnscaled(panel,(canvas.Width-panel.Width)/2,20);
                        g.DrawImageUnscaled(history,25,canvas.Height-history.Height-8);
                    }
                    for (int frame=0;frame<2;frame++) {
                        var observation=analysis.Scan(stage<3 ? before : after,"offline",canvas);
                        if (observation==null || observation.History==null || observation.Count!=(stage==0 ? 0 : 1) ||
                            (stage!=0 && observation.History.Names[0]!="钢化你心")) return 10+stage;
                        Placement layout;
                        var advice=analysis.Commit(observation,time+=150,1,out layout);
                        if (frame==0 || panel==null) {
                            if (advice.Tips.Length!=0 || layout.Strips.Length!=0) return 20+stage;
                        } else if (stage==0) {
                            if (!advice.Tips.Select(t=>t.Title).SequenceEqual(names.Split('|')) ||
                                !advice.Tips.Any(t=>t.Highlight) || !String.IsNullOrEmpty(advice.Refresh)) return 30;
                        } else if (advice.Tips.Length!=1 || advice.Tips[0].Title!=(stage==2 ? "心之钢" : "千变者贾修"))
                            return 30+stage;
                        if (advice.Tips.Length>0 && !Paint(canvas.Size,layout,advice)) return 40+stage;
                    }
                }
            }
            return 0;
        }
    }
}
