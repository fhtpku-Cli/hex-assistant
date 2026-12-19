using System;

namespace HexAssistant {
    // KIWI 16.24。仅处理已由 Synergy 验证过的候选。分数用于相对排序。
    public static class Tactics {
        static Rating Score(int value, int floor, string reason) {
            return new Rating { Value = value, Floor = floor, Reason = reason };
        }

        public static Rating Rate(Snapshot s, string name) {
            HeroInfo hero = GameData.Heroes[s.Player.Champion];
            bool late = s.Player.Level >= 15 || s.Chosen.Length >= 3;
            bool dive = Array.IndexOf(hero.Roles, "assassin") >= 0;
            bool flexible = Array.IndexOf(new[] { "Jax", "Volibear", "Udyr", "Shyvana", "Warwick", "Gwen", "Diana" }, hero.Alias) >= 0;
            int finished = 0;
            bool legendary = false;
            foreach (int id in s.Player.Items) {
                ItemInfo item;
                if (!GameData.Items.TryGetValue(id, out item)) continue;
                if (item.CountsAsFinished) finished++;
                legendary |= item.KiwiLegendary;
            }

            switch (name) {
                // 16.24 KIWI 的 DescriptionTra 直接引用这些词条。随机收益只比较适配范围。
                case "家园卫士":
                    return dive ? Score(75, 49, "接近后排更快，受伤后加速失效")
                                : Score(62, 40, "受伤就失去加速，适合转场");
                case "全能龙魂":
                    return Score(81, 54, "随机龙魂补强，种类不固定");
                case "潘朵拉的盒子":
                    if (s.Chosen.Length == 0) return Score(58, 28, "尚无已选组合可转棱彩");
                    if (Array.Exists(s.Chosen, n => GameData.Augments[n].Tier == "棱彩"))
                        return Score(39, 17, "会换掉已有棱彩，打散组合");
                    if (Array.TrueForAll(s.Chosen, n => GameData.Augments[n].Tier == "银色"))
                        return Score(79, 29, "银色全换随机棱彩，原联动消失");
                    return Score(62, 24, "全换随机棱彩，原联动消失");
                case "质变：黄金阶":
                    return flexible ? Score(73, 36, "升为随机金色，多种属性可用")
                                    : Score(62, 30, "升为随机金色，难定向补强");
                case "质变：棱彩阶":
                    return flexible ? Score(78, 39, "升为随机棱彩，多种路线可用")
                                    : Score(67, 32, "升为随机棱彩，难定向补强");
                case "质变：混沌":
                    return flexible ? Score(77, 34, "随机获得两项，适合多种路线")
                                    : Score(61, 27, "随机获得两项，难定向补强");
                case "属性！": case "属性叠属性！": case "属性叠属性叠属性！":
                    int count = GameData.Augments[name].ImmediateAmount;
                    if (count == 2) return flexible ? Score(68, 48, "2个锻造器，普攻技能都能用")
                                                    : Score(59, 42, "2个锻造器，属性随机");
                    if (count == 3) return flexible ? Score(77, 55, "3个锻造器，兼顾普攻和技能")
                                                    : Score(68, 48, "3个锻造器，更易出金色或棱彩");
                    if (count != 4) return null;
                    // 锻造器当场发放。下轮逐栏刷新只计入早期上限，不加进本轮次数或保底。
                    int value = flexible ? 79 : 71;
                    return Score(value + (late ? 0 : 4), flexible ? 57 : 51,
                        late ? "4个锻造器，更易出金色或棱彩" : "4个锻造器，下轮各栏多刷一次");
                // kiwi_augment_burstingteeth_tooltip 要求短时间伤害达标并拾取。
                case "牙仙子":
                    if (late) return Score(47, 31, "后期拾牙叠双穿的时间短");
                    if (dive) return Score(81, 49, "近身打爆发，方便拾牙叠双穿");
                    if (Array.IndexOf(new[] { "Lux", "Syndra", "Veigar", "Zoe", "Xerath" }, hero.Alias) >= 0)
                        return Score(66, 39, "远程爆发能打掉牙，拾取要靠近");
                    return Score(52, 33, "须短时打足伤害再拾牙");
                case "捐赠":
                    string gold = GameData.Augments[name].ImmediateAmount + "金币";
                    if (finished >= 5) return Score(39, 36, gold + "，成装已多收益小");
                    return finished == 0 ? Score(72, 68, gold + "加快首件成装")
                                         : Score(63, 59, gold + "加快下一件成装");
                case "尊我为王":
                    // 商店分组只核对携带条件，不代表已乘敌方传送门或奖励已经兑现。
                    if (!legendary) return Score(58, 22, "需带传说装备乘敌方传送门");
                    return Score(79, 31, "带传说装备乘敌方门可获随机棱彩");
                case "过量延伸者":
                    if (Array.IndexOf(hero.Roles, "tank") >= 0 || dive)
                        return Score(72, 48, "回城后用强化炮远距离切入");
                    return Score(53, 39, "强化炮落点要避开敌人近身");
                // kiwi_augment_totentanz_summoner_tooltip 写明参与击杀回位，失败直接阵亡。
                case "死之舞":
                    return dive ? Score(84, 25, "切入参杀可回血回位，失败即死")
                                : Score(48, 18, "闪入后限时未参杀就会阵亡");
                default: return null;
            }
        }
    }
}