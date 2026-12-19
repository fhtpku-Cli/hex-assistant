using System;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;

namespace HexAssistant {
    // 连续送入模拟接口响应和自绘商店，验证背包更新后先撤旧贴条，再确认新目标。
    internal static class QuestSequenceChecks {
        static void Route(string hero, string quest, int[][] bags, string[] expected) {
            var engine = new Analysis();
            var json = new JavaScriptSerializer();
            long time = 0;
            using (var shop = RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var owned = RegionReaderChecks.Draw(640,210,32,false,"已选强化1",quest))
            using (var open = SessionChecks.Compose(new Size(1440,810), shop, owned))
            using (var closed = SessionChecks.Compose(open.Size, null, owned)) {
                for (int k = 0; k < bags.Length; k++) {
                    var items = bags[k].Select((id,index) => new { slot=index, itemID=id }).ToArray();
                    var response = json.Serialize(new {
                        gameData = new { gameMode="KIWI", mapNumber=12 },
                        activePlayer = new { riotId="模拟#001", currentGold=500 },
                        allPlayers = new[] { new { riotId="模拟#001", championName=hero, level=9, items=items } }
                    });
                    Placement layout;
                    for (int frame = 0; frame < (k == bags.Length - 1 ? 3 : 2); frame++) {
                        var input = engine.Scan(response, "quest", frame == 2 ? closed : open);
                        var result = engine.Commit(input, time += 100, 1, out layout);
                        int count = frame == 1 ? 1 : 0;
                        if (result.Tips.Length != count || layout.Strips.Length != count ||
                            (count == 1 && result.Tips[0].Title != expected[k]))
                            throw new InvalidOperationException(quest+" 背包="+String.Join(",",bags[k])+" 帧="+frame+
                                " 目标="+expected[k]+" 实际="+String.Join(",",result.Tips.Select(t=>t.Title)));
                    }
                }
            }
        }

        static void RewardScope() {
            var tracker = new RoundTracker();
            var player = new Player { Session="a", Champion="盖伦", Level=9, Gold=500, ExpectedPicks=-1 };
            var panel = new Frame { Phase=Phase.Shop, Anchors=new[]{new Rectangle(4,4,450,300)} };
            var owned = new Frame { Phase=Phase.Chosen, Names=new[]{"终极九头蛇"} };
            long time = 0;
            Func<int[],Snapshot> sample = bag => {
                player.Items = bag;
                return tracker.Follow(panel,owned,player,1,time+=100);
            };
            Action<bool> empty = finished => {
                sample(new int[0]);
                var current = sample(new int[0]);
                if (!current.Ready || current.RewardedQuests.Contains("终极九头蛇") != finished ||
                    ItemPlan.Shop(current).Tips.Single().Title != (finished ? "焚天" : "贪欲九头蛇"))
                    throw new InvalidOperationException("任务奖励误判或跨局复用 时刻="+time+" 就绪="+current.Ready+" 已兑现="+String.Join(",",current.RewardedQuests));
            };
            empty(false);
            sample(new[]{226668});
            empty(false);
            sample(new[]{3074,3748,6698}); sample(new[]{3074,3748,6698});
            empty(false);
            sample(new[]{226668}); sample(new[]{226668});
            tracker.Interrupt();
            empty(true);
            player.Session = "b";
            empty(false);
        }

        public static void Run() {
            RewardScope();
            Route("盖伦", "终极九头蛇", new[] { new[]{3077}, new[]{3074,3077}, new[]{3074,3748,3077},
                new[]{3748,3077}, new[]{3748,6698,3077}, new[]{226668}, new int[0] },
                new[]{"贪欲九头蛇","巨型九头蛇","亵渎九头蛇","贪欲九头蛇","贪欲九头蛇","焚天","焚天"});
            Route("拉克丝", "沃格勒特的巫师帽", new[] { new[]{1058,1058}, new[]{3089,1058},
                new[]{3157,1058}, new[]{228002}, new int[0] },
                new[]{"灭世者的死亡之帽","中娅沙漏","灭世者的死亡之帽","卢登的回声","卢登的回声"});
            Route("芮尔", "艾卡西亚的陷落", new[] { new[]{6660}, new[]{3068,6660}, new[]{6664}, new[]{223069}, new int[0] },
                new[]{"日炎圣盾","璀璨回响","日炎圣盾","心之钢","心之钢"});
            Console.WriteLine("自绘任务商店=3 背包=17 旧建议撤回=17 关店=3");
        }
    }
}
