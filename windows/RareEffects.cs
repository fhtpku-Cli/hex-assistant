using System;
using System.Collections.Generic;

namespace HexAssistant {
    public static class RareEffects {
        static Rating Score(int value, int floor, string reason) {
            return new Rating { Value = value, Floor = floor, Reason = reason };
        }

        // 只评价触发方式，不推断动态技能槽。等级只估算任务剩余时间。
        public static Rating Rate(Snapshot s, string name) {
            var hero = GameData.Heroes[s.Player.Champion];
            var gear = new HashSet<string>();
            foreach (int id in s.Player.Items) {
                ItemInfo item;
                if (GameData.Items.TryGetValue(id, out item)) gear.Add(item.Name);
            }
            var picks = new HashSet<string>(s.Chosen);
            bool late = s.Player.Level >= 15 || picks.Count >= 3;
            bool front = Array.IndexOf(hero.Roles, "tank") >= 0 || Array.IndexOf(hero.Roles, "fighter") >= 0;
            bool ranged = Array.IndexOf(hero.Roles, "marksman") >= 0 || Array.IndexOf(hero.Roles, "mage") >= 0;
            bool rapid = !picks.Contains("纯粹主义者 - 术师") && (gear.Overlaps(new[] { "鬼索的狂暴之刃", "破败王者之刃", "纳什之牙" }) || picks.Overlaps(new[] { "双刀流", "战争交响乐" }));
            bool haste = s.Player.HighHaste || picks.Contains("无限循环往复") || picks.Contains("纯粹主义者 - 术师");
            switch (name) {
                // multishot_quest_desc、augment_specializedrecursion_desc、augment_specializedempowerment_desc
                case "多重射击":
                case "急速之追求":
                case "威能之追求":
                    if (late) return Score(48, 32, "后期命中任务时间短");
                    string reward = name == "多重射击" ? "额外飞弹" : name == "急速之追求" ? "该技能急速" : "该技能增伤";
                    return Score(haste ? 81 : 72, haste ? 57 : 43, "命中英雄做任务换" + reward);
                // KIWI 名称映射为 kiwi_augment_vanguard、kiwi_aram_alonetime。
                case "快步":
                    return front ? Score(79, 60, "施法朝指针突进方便贴身") : Score(61, 39, "施法会突进，注意指针方向");
                case "冰雪爆裂":
                    if (s.Player.HasSnowball && picks.Contains("神圣雪球")) return Score(91, 71, "借雪球免伤近身击飞");
                    if (s.Player.HasSnowball && picks.Contains("史上最大雪球")) return Score(88, 63, "穿兵命中后可接二段击飞");
                    return front ? Score(84, 55, "雪球二段击飞方便开团") : Score(52, 32, "雪球二段控人需近身");
                case "虹吸":
                    return gear.Contains("振奋盔甲") ? Score(85, 64, "振奋放大命中英雄的回血") : Score(69, 48, "该技能打伤英雄能回血");
                case "惊惧":
                    return front ? Score(86, 68, "贴身施法恐惧周围敌人") : Score(67, 46, "被近身时施法恐惧自保");
                case "弹跳蜜蜂":
                    if (late) return Score(53, 38, "后期难叠满弹跳任务");
                    if (!gear.Contains("三相之力") && hero.Alias != "Lucian") return Score(64, 40, "需施法后普攻弹到英雄");
                    return Score(86, 64, picks.Overlaps(new[]{"物理转魔法", "嗡嗡怪兽"}) ? "施法接普攻，叠任务多弹跳" : "施法接普攻弹跳叠攻击力");
                case "前进时间到":
                    return front ? Score(72, 54, "技能期间加速方便追击") : Score(63, 48, "技能期间加速方便走位");
                case "装填":
                    return rapid ? Score(85, 64, "高攻速配合技能期间普攻减冷却") : Score(56, 35, "需在技能期间普攻减冷却");
                case "针插垫":
                    return rapid ? Score(84, 62, "技能期间连续攻击蓄伤处决") : Score(60, 36, "需在技能期间攻击挂钉");
                case "单曲红人":
                    return haste ? Score(81, 52, "已有急速转增伤，不再减冷却") : Score(50, 32, "该技能用急速换伤害");
                case "超负荷":
                    return haste ? Score(85, 66, "急速方便交替施法重置冷却") : Score(73, 51, "用其他技能重置该技能");
                case "登峰造极境":
                    return Array.IndexOf(hero.Roles, "assassin") >= 0 ? Score(82, 45, "该技能击杀英雄可再施放") : Score(64, 32, "需该技能收头才能再施放");
                case "反冲":
                    return ranged && !front ? Score(76, 54, "增伤并后退拉开距离") : Score(51, 33, "后退可能打断贴身追击");
                case "地形专家":
                    return picks.Contains("惊惧") ? Score(58, 39, "恐惧可能把人赶出地形伤害区") : front ? Score(72, 48, "贴近地形作战可持续伤敌") : Score(66, 45, "敌人需留在地形附近才持续受伤");
                case "可靠武器":
                    return Score(haste ? 78 : 65, haste ? 56 : 42, "命中英雄积累友谊换临时增伤");
                case "自适应防护":
                    return front ? Score(80, 58, "命中英雄叠抗性方便持续承伤") : Score(59, 43, "命中英雄才叠临时抗性");
                default: return null;
            }
        }
    }
}
