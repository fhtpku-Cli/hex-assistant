using System;
using System.Linq;

namespace HexAssistant {
    public static class PlayerChecks {
        public static int Run() {
            const string start = @"{""gameData"":{""gameMode"":""KIWI""},""activePlayer"":{""riotId"":""测试#001"",""currentGold"":215.9},""allPlayers"":[";
            const string other = @"{""riotId"":""测试#002"",""championName"":""其他"",""level"":4,""items"":[]}";
            const string mine = @"{""riotId"":""测试#001"",""championName"":""镕铁少女"",""level"":12,""items"":[
                {""slot"":3,""itemID"":1031},{""slot"":6,""itemID"":999},{""slot"":0,""itemID"":3084},
                {""slot"":1,""itemID"":1031},{""slot"":2,""itemID"":-1},{""itemID"":1.3},{""itemID"":""12""}]}";
            string valid = start + other + "," + mine + "]}";
            int count = 0;
            foreach (string input in new[] { valid, start + mine + "," + other + "]}" }) {
                Player p = PlayerParser.Parse(input, "demo");
                if (p == null || p.Champion != "镕铁少女" || p.Level != 12 || p.Gold != 215 ||
                    p.Session != "demo" || p.ExpectedPicks != -1 || !p.Items.SequenceEqual(new[] {3084,1031,1031}))
                    throw new InvalidOperationException("玩家或装备解析不符");
                count++;
            }
            foreach (string input in new[] { null, "", "{}", "{", start + other + "]}",
                start + mine + "," + mine + "]}", valid.Replace("KIWI", "OTHER"),
                valid.Replace("测试#001", ""), valid.Replace("测试#001", "测试"),
                valid.Replace("currentGold", "missing"), new string(' ', 1048576) + valid }) {
                if (PlayerParser.Parse(input, "demo") != null) throw new InvalidOperationException("误接收无效数据");
                count++;
            }
            if (PlayerParser.Parse(valid,"demo",true) != null) throw new InvalidOperationException("不完整背包参与决策");
            string snow = valid.Replace("\"level\":12", "\"level\":12,\"summonerSpells\":{\"summonerSpellTwo\":{\"rawDisplayName\":\"GeneratedTip_SummonerSpell_SummonerSnowball_DisplayName\"}}");
            if (!PlayerParser.Parse(snow, "demo").HasSnowball || PlayerParser.Parse(valid,"demo").HasSnowball)
                throw new InvalidOperationException("召唤师技能误判");
            return count+2;
        }

        public static int CheckStream() {
            int ranked = 0, snow = 0, total = 0, success = 0, changes = 0, min = Int32.MaxValue, max = 0;
            int[] previous = null;
            string line;
            while ((line = Console.ReadLine()) != null) {
                total++;
                var player = PlayerParser.Parse(line, "stream", true);
                if (player == null) continue;
                success++;
                if (player.HasSnowball) snow++;
                if (player.AbilityRanks != null) ranked++;
                if (previous != null && !previous.SequenceEqual(player.Items)) changes++;
                previous = player.Items;
                min = Math.Min(min, player.Level);
                max = Math.Max(max, player.Level);
            }
            Console.WriteLine("总数={0} 成功数={1} 装备变更次数={2} 等级范围={3}",
                total, success, changes, success == 0 ? "无" : min + "-" + max);
            Console.WriteLine("本人标记可见={0} 四技能等级齐全={1}", snow, ranked);
            return success == total ? success : 0;
        }
    }
}
