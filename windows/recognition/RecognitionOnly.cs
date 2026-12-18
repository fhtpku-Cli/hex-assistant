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
                gameData = new { gameMode = "KIWI" },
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
            return read>0 && miss+wrong==0 && invalid==14 ? 0 : 1;
        }
    }
}
