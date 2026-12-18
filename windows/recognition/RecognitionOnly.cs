using System;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;

namespace HexAssistant {
    internal static class RecognitionOnly {
        // 仅在独立的识别检查程序中编译。无窗口、联网、截图、导出或外部输入。
        [STAThread]
        public static int Main() {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            var app = new Analysis();
            var data = new JavaScriptSerializer().Serialize(new {
                gameData = new { gameMode = "KIWI", mapNumber = 12 },
                activePlayer = new { riotId = "测试#样本", currentGold = 1000 },
                allPlayers = new[] { new { riotId = "测试#样本", championName="芮尔", level=9,
                    items = new[]{new { slot=0, itemID=3084 }} } }
            });
            var names = GameData.Augments.Keys.OrderBy(n=>n,StringComparer.Ordinal).ToArray();
            int read=0,miss=0,wrong=0,invalid=0;
            foreach (int n in new[]{3,4}) {
                for (int index=0; index<names.Length; index+=n) {
                    var words = Enumerable.Range(index,n).Select(i=>names[i%names.Length]).ToArray();
                    using (var canvas=SeparateChecks.Draw(1920,1080,n,1,"",words)) {
                        var result = app.Scan(data,"local",canvas);
                        if (result==null || result.Panel.Phase!=Phase.Cards) miss++;
                        else if (!result.Panel.Names.SequenceEqual(words) || result.Count!=0 ||
                            result.Player.Champion!="芮尔" || !result.Player.Items.SequenceEqual(new[]{3084})) wrong++;
                        else read++;
                    }
                }
                foreach (var fault in new[]{"缺0","缺1","缺按钮","缺名单","错版","重名","残缺"})
                using (var canvas=SeparateChecks.Draw(1920,1080,n,1,fault)) {
                    var result=app.Scan(data,"local",canvas);
                    if (result!=null && result.Panel.Phase==Phase.Cards) wrong++; else invalid++;
                }
            }
            Console.WriteLine("纯识别 自绘整轮正确={0} 漏读={1} 误判={2} 反例拒绝={3}",read,miss,wrong,invalid);
            // 没有已选文字，单靠五个原创槽位和完整候选。右下多一项时整帧拒绝。
            int pending=0,blocked=0;
            var icons=new Analysis(OpeningStream.References());
            foreach (int width in new[]{960,1280,1920,2560}) foreach (int n in new[]{3,4}) {
                var size=new Size(width,width*9/16);
                using (var canvas=OpeningStream.Pending(size,n)) {
                    var result=icons.Scan(data,"local",canvas);
                    if (result!=null && result.IconKeys!=null && result.Count==0 && result.History!=null &&
                        result.History.Names.Length==0 && result.Panel.Phase==Phase.Cards &&
                        result.Panel.Names.Length==n && result.Panel.HasAvailableSlot && result.Pick<0) pending++;
                    int w=(int)Math.Round(228*width/1920.0), h=(int)Math.Round(159*width/1920.0);
                    using (var panel=GridChecks.Panel(60,OpeningStream.AvailableTile,0,0,0,0,1)) {
                        using (var g=Graphics.FromImage(canvas)) g.DrawImage(panel,new Rectangle(10,size.Height-h-10,w,h));
                    }
                    if (icons.Scan(data,"local",canvas)==null) blocked++;
                }
            }
            Console.WriteLine("无文字开局 确认就绪={0} 额外图案撤回={1}",pending,blocked);
            return read>0 && miss+wrong==0 && invalid==14 && pending==8 && blocked==8 ? 0 : 1;
        }
    }
}
