using System;
using System.Linq;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace HexAssistant {
    public static class PlayerParser {
        internal const int Limit = 1024 * 1024;

        private static object Get(object source, string key) {
            var map = source as Map;
            object value;
            return map != null && map.TryGetValue(key, out value) ? value : null;
        }

        // 只采纳本人有效数值。阈值是比较构筑的启发式参数，不是游戏触发线。
        static bool AtLeast(object source, string key, int threshold) {
            object raw = Get(source, key);
            if (!(raw is int || raw is decimal || raw is double)) return false;
            double value = Convert.ToDouble(raw);
            return value >= threshold && value <= Int32.MaxValue;
        }

        // 只认本机历史中可逐一核对的当前技能。重生、空槽和未知替换不能证明未携带。
        enum Spell { Unknown, Flash, Snowball, Ghost, Rocket }
        static Spell ReadSpell(object slot, out bool confirmed) {
            confirmed = false;
            Spell spell;
            string expected;
            switch (Get(slot, "rawDisplayName") as string) {
                case "GeneratedTip_SummonerSpell_SummonerFlash_DisplayName": spell = Spell.Flash; expected = "闪现"; break;
                case "GeneratedTip_SummonerSpell_SummonerSnowball_DisplayName": spell = Spell.Snowball; expected = "标记"; break;
                case "GeneratedTip_SummonerSpell_SummonerHaste_DisplayName": spell = Spell.Ghost; expected = "幽灵疾步"; break;
                case "GeneratedTip_Spell_Augment_GetJinxed_DisplayName": spell = Spell.Rocket; expected = "罪恶快感！"; break;
                default: return Spell.Unknown;
            }
            // 仅标识仍可支持原有的正向判断，出现互相矛盾的名称则作废。
            if (!((Map)slot).ContainsKey("displayName")) return spell;
            confirmed = Object.Equals(Get(slot,"displayName"), expected);
            return confirmed ? spell : Spell.Unknown;
        }

        public static Player Parse(string json, string session, bool strictInventory = false) {
            double seconds;
            bool loading;
            return Parse(json, session, strictInventory, out seconds, out loading);
        }

        internal static Player Parse(string json, string session, bool strictInventory, out double seconds, out bool loading) {
            double start, wave;
            return Parse(json, session, strictInventory, out seconds, out loading, out start, out wave);
        }

        // 仅核对开局和首次出兵的时间，不保留事件列表。
        static double EventTime(object entry, int id, string name, double now) {
            if (!Object.Equals(Get(entry, "EventID"), id) || Get(entry, "EventName") as string != name) return -1;
            object raw = Get(entry, "EventTime");
            if (!(raw is int || raw is decimal || raw is double)) return -1;
            double at = Convert.ToDouble(raw);
            return at >= 0 && at <= now ? at : -1;
        }

        static double GameStart(object[] events, double now, int level, out double wave) {
            wave = -1;
            if (events == null || events.Length < 1 || events.Length > 2 || (level != 1 && level != 3)) return -1;
            double start = EventTime(events[0], 0, "GameStart", now);
            if (start < 0 || start >= 1) return -1;
            if (events.Length == 2) {
                // 只承认历史样本可核对的三级、50 秒出兵。额外事件或其他模式时序不推定开局。
                double at = EventTime(events[1], 1, "MinionsSpawning", now);
                if (level != 3 || at < 50 || at >= 51) return -1;
                wave = at;
            }
            return start;
        }

        internal static Player Parse(string json, string session, bool strictInventory, out double seconds, out bool loading, out double start, out double wave) {
            seconds = start = wave = -1;
            loading = false;
            if (String.IsNullOrEmpty(json) || json.Length > Limit || String.IsNullOrWhiteSpace(session)) return null;
            object root;
            try {
                root = new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 32 }.DeserializeObject(json);
            } catch (ArgumentException) { return null; }
              catch (InvalidOperationException) { return null; }
              catch (FormatException) { return null; }
              catch (OverflowException) { return null; }

            var game = Get(root, "gameData") as Map;
            // 本版只核实过 KIWI 的地图 12 配方。缺少地图或编号与名称矛盾，不能套用。
            if (Get(game, "gameMode") as string != "KIWI" || !Object.Equals(Get(game, "mapNumber"), 12) ||
                (game.ContainsKey("mapName") && game["mapName"] as string != "Map12")) return null;
            var active = Get(root, "activePlayer");
            var id = Get(active, "riotId") as string;
            var players = Get(root, "allPlayers") as object[];
            if (String.IsNullOrWhiteSpace(id) || players == null) return null;
            int separator = id.IndexOf('#');
            if (separator < 1 || String.IsNullOrWhiteSpace(id.Substring(separator + 1)) ||
                String.IsNullOrWhiteSpace(id.Substring(0, separator)) || separator != id.LastIndexOf('#')) return null;

            object self = null;
            foreach (var candidate in players) {
                if (Get(candidate, "riotId") as string != id) continue;
                if (self != null) return null;
                self = candidate;
            }
            var champion = Get(self, "championName") as string;
            var level = Get(self, "level") as int?;
            // 两处本人等级冲突时无法确认是否已达强化要求。缺少可选字段仍按名单读取。
            var local = active as Map;
            if (local != null && local.ContainsKey("level") && !Object.Equals(local["level"], level)) return null;
            var items = Get(self, "items") as object[];
            var gold = Get(active, "currentGold");
            if (String.IsNullOrWhiteSpace(champion) || level.GetValueOrDefault() <= 0 || items == null ||
                !(gold is int || gold is decimal || gold is double)) return null;
            double amount = Convert.ToDouble(gold);
            if (!(amount >= 0 && amount <= Int32.MaxValue)) return null;

            // 历史统计可容忍不完整槽位；为装备建议服务时，不把残缺背包当作空背包。
            if (strictInventory) {
                var seen = new bool[7];
                foreach (var item in items) {
                    int slot = Get(item, "slot") as int? ?? -1;
                    int itemId = Get(item, "itemID") as int? ?? -1;
                    if (slot < 0 || slot > 6 || seen[slot] || itemId <= 0 ||
                        (slot != 6 && !GameData.Items.ContainsKey(itemId))) return null;
                    seen[slot] = true;
                }
            }
            // 缺槽位的条目保留输入顺序，排在已知槽位之后。
            var inventory = items.OfType<Map>()
                .Select(i => new { Id = Get(i, "itemID") as int?,
                                   Slot = i.ContainsKey("slot") ? i["slot"] as int? ?? -1 : (int?)null })
                .Where(i => i.Id > 0 && (!i.Slot.HasValue || i.Slot >= 0 && i.Slot < 6))
                .OrderBy(i => i.Slot ?? 6).Select(i => i.Id.Value).ToArray();
            var abilities = Get(active, "abilities");
            var ranks = new[] { "Q", "W", "E", "R" }.Select(k => Get(Get(abilities, k), "abilityLevel") as int? ?? -1).ToArray();
            for (int i=0; i<ranks.Length; i++)
                if (ranks[i] < 0 || ranks[i] > 6) ranks[i] = -1;
            if (ranks.All(n => n < 0)) ranks = null;
            var spells = Get(self, "summonerSpells") as Map;
            bool firstKnown, secondKnown;
            var first = ReadSpell(Get(spells,"summonerSpellOne"), out firstKnown);
            var second = ReadSpell(Get(spells,"summonerSpellTwo"), out secondKnown);
            var stats = Get(active, "championStats");
            var kind = Get(stats, "resourceType") as string;
            var resource = String.IsNullOrWhiteSpace(kind) ? ResourceKind.Unknown :
                kind == "MANA" ? ResourceKind.Mana : ResourceKind.Other;
            object time = Get(game, "gameTime");
            if (time is int || time is double || time is decimal) {
                double value = Convert.ToDouble(time);
                if (value >= 0 && value <= Int32.MaxValue) seconds = value;
            }
            var events = Get(Get(root, "events"), "Events") as object[];
            start = GameStart(events, seconds, level.Value, out wave);
            loading = seconds >= 0 && seconds < 1 && level.Value == 1 && events != null && events.Length == 0;
            return new Player { Session = session, Champion = champion, Level = level.Value,
                                HasSnowball = first == Spell.Snowball || second == Spell.Snowball,
                                HasFlash = first == Spell.Flash || second == Spell.Flash,
                                SpellsKnown = firstKnown && secondKnown && first != second,
                                Resource = resource,
                                HighMana = resource == ResourceKind.Mana && AtLeast(stats, "resourceMax", 1200),
                                HighHealth = AtLeast(stats, "maxHealth", 5000),
                                HighPower = AtLeast(stats, "abilityPower", 200),
                                HighHaste = AtLeast(stats, "abilityHaste", 40),
                                Gold = (int)amount, AbilityRanks = ranks, Items = inventory, ExpectedPicks = -1 };
        }
    }
}
