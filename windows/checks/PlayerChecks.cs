using System;
using System.Linq;

namespace HexAssistant {
    public static class PlayerChecks {
        public static int Run() {
            const string start = @"{""gameData"":{""gameMode"":""KIWI"",""mapNumber"":12,""mapName"":""Map12""},""activePlayer"":{""riotId"":""测试#001"",""currentGold"":215.9},""allPlayers"":[";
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
                valid.Replace("mapNumber", "unknown"), valid.Replace("Map12", "Map11"),
                valid.Replace(@"""mapNumber"":12", @"""mapNumber"":11"),
                valid.Replace(@"""mapNumber"":12", @"""mapNumber"":""12"""),
                valid.Replace("测试#001", ""), valid.Replace("测试#001", "测试"),
                valid.Replace("currentGold", "missing"), new string(' ', 1048576) + valid }) {
                if (PlayerParser.Parse(input, "demo") != null) throw new InvalidOperationException("误接收无效数据");
                count++;
            }
            if (PlayerParser.Parse(valid,"demo",true) != null) throw new InvalidOperationException("不完整背包参与决策");
            string snow = valid.Replace("\"level\":12", "\"level\":12,\"summonerSpells\":{\"summonerSpellTwo\":{\"rawDisplayName\":\"GeneratedTip_SummonerSpell_SummonerSnowball_DisplayName\"}}");
            if (!PlayerParser.Parse(snow, "demo").HasSnowball || PlayerParser.Parse(valid,"demo").HasSnowball)
                throw new InvalidOperationException("召唤师技能误判");
            string stats = snow.Replace("SummonerSnowball_", "SummonerFlash_").Replace("\"currentGold\"",
                @"""championStats"":{""maxHealth"":5000.5,""abilityPower"":200,""abilityHaste"":40},""currentGold""");
            var high = PlayerParser.Parse(stats,"demo");
            if (!high.HighHealth || !high.HighPower || !high.HighHaste || high.HasSnowball || !high.HasFlash)
                throw new InvalidOperationException("未读取本人属性或闪现");
            foreach (string low in new[] { valid, stats.Replace("5000.5", "4999.9").Replace("200,", "199.9,").Replace(":40}", ":39.9}"),
                stats.Replace("championStats", "otherStats"), stats.Replace("5000.5", "null").Replace(":200,", ":true,").Replace(":40}", ":\"40\"}") }) {
                var current = PlayerParser.Parse(low,"demo");
                if (current == null || current.HighHealth || current.HighPower || current.HighHaste)
                    throw new InvalidOperationException("属性不足或格式错误时误判");
                count++;
            }
            Func<string,string,Player> parsed = (resource,max) => PlayerParser.Parse(valid.Replace("\"currentGold\"",
                "\"championStats\":{\"resourceType\":\"" + resource + "\",\"resourceMax\":" + max +
                ",\"resourceValue\":0},\"currentGold\""), "demo");
            if (parsed("MANA", "1200").Resource != ResourceKind.Mana || !parsed("MANA", "1200").HighMana ||
                parsed("ENERGY", "2400").Resource != ResourceKind.Other || parsed("ENERGY", "2400").HighMana ||
                parsed("", "2400").Resource != ResourceKind.Unknown || parsed("", "2400").HighMana)
                throw new InvalidOperationException("只能凭本人明确的法力上限判断储备");
            foreach (string maxMana in new[] { "1199.99", "-2", "true", "null", "\"1200\"", "3000000000" }) {
                if (parsed("MANA", maxMana).HighMana) throw new InvalidOperationException("法力上限格式或范围异常");
                count++;
            }
            return count+4;
        }

        public static int CheckStream() {
            int health = 0, power = 0, haste = 0, flash = 0, mana = 0, highMana = 0;
            int ranked = 0, snow = 0, total = 0, success = 0, changes = 0, min = Int32.MaxValue, max = 0;
            int[] previous = null;
            string line;
            while ((line = Console.ReadLine()) != null) {
                total++;
                var player = PlayerParser.Parse(line, "stream", true);
                if (player == null) continue;
                success++;
                if (player.Resource == ResourceKind.Mana) mana++;
                if (player.HighMana) highMana++;
                if (player.HighHealth) health++;
                if (player.HighPower) power++;
                if (player.HighHaste) haste++;
                if (player.HasFlash) flash++;
                if (player.HasSnowball) snow++;
                if (player.AbilityRanks != null && player.AbilityRanks.All(n => n >= 0)) ranked++;
                if (previous != null && !previous.SequenceEqual(player.Items)) changes++;
                previous = player.Items;
                min = Math.Min(min, player.Level);
                max = Math.Max(max, player.Level);
            }
            Console.WriteLine("总数={0} 成功数={1} 装备变更次数={2} 等级范围={3}",
                total, success, changes, success == 0 ? "无" : min + "-" + max);
            Console.WriteLine("本人标记可见={0} 四技能等级齐全={1}", snow, ranked);
            Console.WriteLine("闪现可见={0} 高生命={1} 高法强={2} 高急速={3}",flash,health,power,haste);
            Console.WriteLine("本人法力类型={0} 高法力={1}",mana,highMana);
            return success == total ? success : 0;
        }
    }
}
