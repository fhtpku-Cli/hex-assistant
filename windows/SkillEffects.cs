using System;
using System.Collections.Generic;

namespace HexAssistant {
    // 16.24 KIWI。仅评价触发方式和构筑的匹配度，不推断绑定技能或重复命中的伤害。
    public static class SkillEffects {
        static Rating Score(int value, int floor, string reason) {
            return new Rating { Value = value, Floor = floor, Reason = reason };
        }

        public static Rating Rate(Snapshot s, string name) {
            HeroInfo h = GameData.Heroes[s.Player.Champion];
            var picks = new HashSet<string>(s.Chosen);
            var gear = new HashSet<string>();
            foreach (int id in s.Player.Items) {
                ItemInfo item;
                if (GameData.Items.TryGetValue(id, out item)) gear.Add(item.Name);
            }
            bool front = Array.IndexOf(h.Roles, "tank") >= 0 || Array.IndexOf(h.Roles, "fighter") >= 0;
            bool dive = front || Array.IndexOf(h.Roles, "assassin") >= 0;
            bool ranged = Array.IndexOf(h.Roles, "marksman") >= 0;
            bool caster = Array.IndexOf(h.Roles, "mage") >= 0 || gear.Contains("灭世者的死亡之帽");
            bool onHit = gear.Overlaps(new[] { "纳什之牙", "鬼索的狂暴之刃", "破败王者之刃" }) || picks.Contains("火上浇油");
            bool weaving = ranged || onHit || front;
            bool haste = s.Player.HighHaste || picks.Contains("无限循环往复") || picks.Contains("纯粹主义者 - 术师");
            bool protect = gear.Overlaps(new[] { "炽热香炉", "月石再生器", "救赎" }) || picks.Contains("至高天诺言") || picks.Contains("会心治疗");
            bool late = s.Player.Level >= 15 || picks.Count >= 3;

            var info = GameData.Augments[name];
            if (info.Key.StartsWith("GoH_PentakillAug_", StringComparison.Ordinal)) {
                int[] ranks = s.Player.AbilityRanks;
                if (String.IsNullOrEmpty(info.Text)) return null;
                string slot = info.Key.Substring("GoH_PentakillAug_".Length);
                int index = "QWER".IndexOf(slot, StringComparison.Ordinal);
                if (slot.Length != 1 || index < 0 || !info.Text.StartsWith(slot + "技能", StringComparison.Ordinal)) return null;
                if (index == 3 && picks.Contains("回归基本功")) return Rating.NoTrigger("大招已被封印");
                if (ranks == null || ranks.Length != 4 || Array.Exists(ranks, n => n < -1 || n > 6)) return null;
                int points = ranks[index];
                if (points < 0) return null;
                if (points == 0) return Score(53, 24, slot + "还没学，暂时吃不到强化");
                if (index == 3) return Score(80, 63, "大招获得急速，团战回转更快");
                if (slot == "Q" && h.Alias == "Rell" && picks.Contains("吞噬灵魂"))
                    return Score(91, 79, "Q转好更快，眩晕继续叠血");
                // 主加判定只依赖 QWE。已有更高等级可排除主加，缺失槽位可能反超时不猜。
                bool invested = points >= 3 && points >= Math.Max(ranks[0], Math.Max(ranks[1],ranks[2]));
                if (invested && points < 6 && Array.IndexOf(ranks,-1,0,3) >= 0) return null;
                return invested ? Score(85, 76, slot + "已投入多级，强化并缩短冷却")
                                : Score(65, 52, slot + "获得急速，收益看使用频率");
            }
            switch (name) {
                case "活力焕发":
                    if (gear.Contains("振奋盔甲")) return Score(83, 73, "振奋放大施法回血");
                    return front ? Score(75, 66, "前排换血，施法补回生命") : Score(59, 51, "受伤后施法才有回血收益");
                case "邦！":
                    return dive ? Score(79, 59, "切入人群，强化命中能溅射") : Score(67, 51, "瞄准扎堆目标打出溅射");
                case "连锁反应":
                    return front ? Score(85, 51, "绕侧击退，撞人再撞墙") : Score(72, 42, "击退要撞到另一名英雄");
                case "深红钴蓝闪光":
                    return weaving ? Score(84, 68, "穿插普攻消耗标记减冷却") : Score(56, 39, "远程消耗后还得跟上普攻");
                case "贪欲束缚":
                    return front ? Score(83, 70, "前排定身或缚地可回血补伤") : Score(71, 55, "定身或缚地补伤，受伤才回血");
                case "加固护盾":
                    return protect ? Score(84, 66, "护盾构筑更适合救残血") : Score(67, 51, "目标血量越低，护盾越强");
                case "回响施放":
                    return caster || haste ? Score(85, 60, "预判走位，让分身补第二次施法") : Score(73, 48, "分身延迟施放，注意鼠标落点");
                case "灵魂乐流":
                case "小小的额外帮助":
                    bool range = name == "小小的额外帮助";
                    if (picks.Contains("纯粹主义者 - 术师") || picks.Contains("大腕"))
                        return range ? Score(61, 48, "攻速会转化，仍可利用射程") : Score(49, 37, "攻速会转化，难靠它加快普攻");
                    if (onHit) return range ? Score(90, 76, "拉开距离多打攻击特效") : Score(85, 71, "施法后提速，多打攻击特效");
                    return range ? Score(ranged ? 83 : 65, ranged ? 69 : 48, "技能持续时利用射程追打")
                                 : Score(ranged ? 78 : 54, ranged ? 65 : 39, "施法后要连续普攻才划算");
                case "一起抱抱":
                    return protect ? Score(91, 75, "治疗护盾构筑可多保队友") : Score(78, 54, "等队友靠近再给治疗或护盾");
                case "珠光手镯":
                    if (picks.Contains("珠光护手")) return Score(47, 40, "技能暴击已覆盖，仍补暴击率");
                    if (gear.Overlaps(new[] { "无尽之刃", "收集者", "幻影之舞", "疾射火炮" })) return Score(83, 67, "已有暴击装，指定技能也受益");
                    return Score(caster ? 72 : 62, 47, "仅指定技能可暴击，兼补暴击率");
                case "仁慈打击":
                    return weaving ? Score(79, 63, "保护队友后接强化普攻") : Score(61, 42, "治疗或套盾后还要跟一次普攻");
                case "咒语裂变":
                    return caster || haste ? Score(83, 60, "利用飞弹分裂扩大消耗范围") : Score(71, 49, "飞弹到最远处也能分裂");
                case "热舞怪兽":
                    if (late) return Score(front ? 68 : 53, front ? 55 : 39, "拿得晚，参团叠生命机会少");
                    return front ? Score(89, 62, "贴身减速，参与击杀扩范围") : Score(69, 42, "需要靠近敌人才能持续减速");
                case "三重射击":
                    return caster || haste ? Score(85, 63, "正面消耗可多瞄准两名敌人") : Score(73, 49, "优先打多人，重复命中会减伤");
                case "保持坚定":
                    bool tanky = front || gear.Contains("心之钢") || gear.Contains("狂徒铠甲");
                    // 只需证明已持有至少一项。重连后不必还原第几轮，也不能用等级补名单。
                    if (info.LaterResists > 0 && s.Ready && s.Phase == Phase.Cards && s.Current != null &&
                        s.Current.Phase == Phase.Cards && picks.Count > 0 && picks.Count == s.Chosen.Length &&
                        picks.Count == s.Player.ExpectedPicks && !picks.Contains(name) &&
                        Array.TrueForAll(s.Chosen, p => p != null && GameData.Augments.ContainsKey(p) && RoundTracker.GrantFor(p) == RandomGrant.None)) {
                        string reason = "护甲魔抗各加" + info.LaterResists + "，指定技能再叠";
                        return tanky ? Score(86, 82, reason) : Score(70, 62, reason);
                    }
                    return Score(tanky ? 79 : 58, tanky ? 66 : 46, "指定技能伤害敌方英雄后叠抗性");
                default: return null;
            }
        }
    }
}
