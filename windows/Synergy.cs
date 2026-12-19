using System;
using System.Collections.Generic;

namespace HexAssistant {
    public sealed class Rating {
        public int Value;
        public int Floor;
        public string Reason;
        internal bool Inactive;
        internal static Rating NoTrigger(string reason) {
            return new Rating { Value = 5, Floor = 5, Inactive = true, Reason = reason };
        }
    }

    // 16.24 KIWI。两列都是供候选比较的启发式分，不能解读为胜率、抽取率或实测伤害。
    // Value 偏向成型收益，Floor 看当前兑现条件。未确认具体技能、任务或机制时不补默认分。
    public static class Synergy {
        // 16.24 KIWI 的三项常驻通用急速分别是 70、60、60，均达到本人面板 40 的判断线。
        // 只作为同一条收益证据，不再叠加面板数值，也不拿单槽、雪球或终极急速代替。
        internal static bool HasGeneralHaste(Player player, HashSet<string> picks) {
            return player.HighHaste || picks.Contains("回归基本功") || picks.Contains("循环往复") || picks.Contains("无限循环往复");
        }

        public static Rating Rate(Snapshot s, string name) {
            HeroInfo hero;
            if (s == null || s.Player == null || s.Chosen == null || s.Player.Items == null ||
                String.IsNullOrWhiteSpace(s.Player.Champion) || String.IsNullOrWhiteSpace(name) ||
                !GameData.Heroes.TryGetValue(s.Player.Champion, out hero) || hero.Roles == null ||
                !GameData.Augments.ContainsKey(name)) return null;
            var picks = new HashSet<string>(StringComparer.Ordinal);
            foreach (string pick in s.Chosen) {
                if (String.IsNullOrWhiteSpace(pick) || !GameData.Augments.ContainsKey(pick) ||
                    !picks.Add(pick) || pick == name) return null;
            }
            // 技能槽可能已被替换；历史拿过雪球强化不等于当前仍带雪球。
            // 这些强化只改写技能本身，前提是本人当前确实带着对应的召唤师技能。
            if ((name == "弹球" || name == "冰雪爆裂") && !s.Player.HasSnowball)
                return s.Player.SpellsKnown ? Rating.NoTrigger("当前没有雪球，无法触发") : null;
            if ((name == "闪光弹" || name == "闪现向前") && !s.Player.HasFlash)
                return s.Player.SpellsKnown ? Rating.NoTrigger("当前没有闪现，无法触发") : null;
            // kiwi_bigbrain_summary 明确法强提供护盾。不会从法强推断已选或护盾是否转好。
            if (name == "超强大脑" && s.Player.HighPower && !picks.Contains("魔法转物理"))
                return Score(86, 79, "已有高法强，护盾吸收更多伤害");
            if (name == "急急小子" && HasGeneralHaste(s.Player, picks))
                return Score(85, 77, "已有急速还能换移速");
            if (name == "尤里卡" && s.Player.HighPower && !picks.Contains("魔法转物理"))
                return Score(89, 80, "高法强换急速，技能更快转好");
            bool hasManaItem = false;
            var gear = new HashSet<string>(StringComparer.Ordinal);
            foreach (int id in s.Player.Items) {
                ItemInfo item;
                if (!GameData.Items.TryGetValue(id, out item)) continue;
                gear.Add(item.Name);
                hasManaItem |= item.GrantsMana;
            }
            int bonus = 0;
            if (s.FirstPickObserved && s.Ready && s.Phase == Phase.Cards && s.Current != null && s.Current.Phase == Phase.Cards &&
                picks.Count == 1 && s.Player.ExpectedPicks == 1 && RoundTracker.GrantFor(s.Chosen[0]) == RandomGrant.None)
                bonus = GameData.Augments[name].SecondBonus;
            bool titan = s.TitanResists && s.Ready && s.Phase == Phase.Cards && s.Current != null &&
                s.Current.Phase == Phase.Cards && picks.Count > 1 && picks.Count == s.Player.ExpectedPicks && picks.Contains("保持坚定");
            return new Build(hero, picks, gear, s.Player, hasManaItem, bonus, titan).Evaluate(name)
                ?? SkillEffects.Rate(s, name) ?? Tactics.Rate(s, name) ?? RareEffects.Rate(s, name);
        }

        private static Rating Score(int value, int floor, string reason) {
            return new Rating { Value = value, Floor = floor, Reason = reason };
        }

        private sealed class Build {
            readonly HeroInfo hero;
            readonly int secondBonus;
            readonly bool titanResists;
            readonly HashSet<string> picks, gear;
            readonly bool toAttack, toPower, toSpeed, speedConverted;
            readonly bool snowball, late, early, marksman, front, attack, caster, physical, magic, poke, dot, dash, control;
            readonly bool heal, shield, sustain, crit, onHit, burn, health, usesMana, manaGear, mana, hybrid, ultimate, engage;

            bool Is(string aliases) {
                return (" " + aliases + " ").IndexOf(" " + hero.Alias + " ", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            bool HasUltimateSlot() {
                foreach (string pick in picks) if (GameData.Augments[pick].Key == "GoH_PentakillAug_R") return true;
                return false;
            }
            // 只针对当前英雄原本能拿高分、且主要触发手段是大招的情况。
            // 不能从强化名称反推所有英雄都依赖大招，也不据此裁剪游戏卡池。
            Rating WithoutUltimate(string name) {
                if (name == "仆从大师" && Is("Annie Ivern"))
                    return Rating.NoTrigger(Is("Annie") ? "封印大招，无法召唤提伯斯" : "封印大招，无法召唤小菊");
                if (name == "旋转至胜") {
                    if (Is("MonkeyKing")) return Rating.NoTrigger("大招被封，无法旋转击飞");
                    if (Is("Katarina Samira")) return Score(54, 35, "大招被封，少了旋转爆发");
                }
                if (name == "别停止引导") {
                    if (Is("MissFortune Karthus Velkoz Katarina Jhin Malzahar"))
                        return Rating.NoTrigger("大招被封，缺少持续引导");
                    // 蓄力或持续施法不等于能稳定触发每秒护盾，不推断额外触发次数。
                    if (Is("Nunu Warwick Xerath")) return Score(41, 34, "大招被封，引导收益受限");
                }
                return null;
            }

            bool Role(string role) { return Array.IndexOf(hero.Roles, role) >= 0; }
            bool Has(params string[] names) { return picks.Overlaps(names); }
            bool Own(params string[] names) { return gear.Overlaps(names); }

            public Build(HeroInfo h, HashSet<string> chosen, HashSet<string> items, Player player, bool hasManaItem, int bonus, bool titan) {
                titanResists = titan;
                secondBonus = bonus;
                int level = player.Level;
                snowball = player.HasSnowball;
                hero = h; picks = chosen; gear = items;
                // 属性换算不改变伤害类型。法术穿透、技能触发和主动效果仍单独判断。
                toAttack = Has("魔法转物理");
                toPower = Has("物理转魔法");
                toSpeed = Has("嗡嗡怪兽");
                speedConverted = Has("大腕", "纯粹主义者 - 术师");
                // 只估计叠层窗口，不以等级推断已选次数或实际层数。
                late = level >= 15 || picks.Count >= 3;
                early = !late && level > 0 && level <= 8 && picks.Count <= 1;
                marksman = Role("marksman") && !Is("Teemo Kennen Azir Corki Smolder");
                front = Role("tank") || Is("DrMundo Sett Swain Mordekaiser Volibear Darius Illaoi Warwick Udyr Olaf Garen");
                engage = front || Role("fighter") || Role("assassin");
                poke = Is("Velkoz Xerath Jayce Lux Ziggs Nidalee Zoe Varus Ezreal Hwei Zeri Kaisa Karma Morgana Seraphine Vex Caitlyn Jhin Ashe Corki Mel Smolder");
                dot = Is("Brand Malzahar Teemo Cassiopeia Twitch Lillia Singed Darius Rumble Swain Morgana Anivia AurelionSol FiddleSticks Karthus Mordekaiser Zyra Shaco");
                dash = Is("Ahri Akali Ambessa Belveth Camille Diana Ekko Fiora Fizz Graves Gwen Irelia Kaisa Kalista Kassadin Katarina Khazix Kindred KSante Leblanc LeeSin Lucian MasterYi Nidalee Pyke Qiyana Rakan Renekton Riven Samira Sylas Vayne Vi Yasuo Yone Zed Ezreal Tristana Gragas Jax XinZhao Rengar Aurora");
                control = Is("Alistar Amumu Anivia Annie Ashe Bard Blitzcrank Braum Caitlyn Chogath Draven Elise FiddleSticks Galio Gragas Hecarim Hwei Ivern Janna JarvanIV Jax Jhin Kennen Kled KSante Leona Lissandra Lux Maokai Malphite Malzahar Morgana Nami Nautilus Neeko Nunu Ornn Pantheon Poppy Pyke Qiyana Rakan Rammus RekSai Rell Renekton Riven Ryze Sejuani Seraphine Sett Shen Sion Skarner Sona Swain Sylas Syndra Taliyah Taric Thresh TwistedFate Udyr Veigar Velkoz Vex Vi Viktor Volibear Warwick MonkeyKing XinZhao Yasuo Yone Zac Zyra Zoe");
                shield = Is("Ivern Janna Karma LeeSin Lulu Lux Milio Morgana Orianna Rakan Renata Senna Seraphine Shen Sona Taric Thresh Yuumi");
                heal = shield || Is("Alistar Bard Kayle Nami Nidalee Soraka") || Has("咏叹奏鸣") || Own("花晓之剑");
                sustain = heal || Is("Aatrox Briar Darius DrMundo Fiora Gwen Illaoi Maokai Nasus Olaf Soraka Swain Trundle Udyr Vladimir Volibear Warwick Zac") || Has("渴血", "海洋龙魂", "术士果汁盒", "灵魂虹吸");
                hybrid = Is("Azir Corki Diana Ekko Ezreal Gwen Jax Kaisa Kayle Kennen KogMaw Lucian Nidalee Shyvana Teemo TwistedFate Varus Volibear Warwick Yone Zeri");
                attack = (marksman || hybrid || Is("Belveth Briar Fiora Irelia MasterYi Nocturne Olaf Tryndamere Trundle Viego XinZhao Yasuo Yunara Udyr Warwick")) && !Is("Jhin Graves") && !speedConverted;
                physical = marksman || Is("Aatrox Ambessa Belveth Briar Camille Darius Draven Ezreal Fiora Gangplank Garen Graves Hecarim Irelia Illaoi Jayce Jax Jhin JarvanIV Kayn Kled Khazix LeeSin MasterYi MonkeyKing Naafiri Nasus Nocturne Olaf Pantheon Pyke Qiyana Quinn RekSai Rengar Renekton Riven Samira Sett Shaco Smolder Talon Trundle Tryndamere Urgot Vi Viego XinZhao Yasuo Yone Zed");
                magic = (Role("mage") && !Is("Ezreal Jayce Varus Smolder Jhin")) || Is("Akali Amumu Azir Diana Ekko Evelynn Fizz Gragas Gwen Ivern Kassadin Katarina Kayle Kennen Leblanc Malphite Mordekaiser Nunu Rumble Shaco Singed Sylas Teemo Vladimir Zac") || Own("纳什之牙", "灭世者的死亡之帽", "兰德里的折磨", "黯炎火炬") || Has("超凡邪恶", "物理转魔法");
                caster = magic || poke || dot || Is("Aatrox Jayce Zed Talon Smolder MissFortune Gangplank Karthus");
                crit = Own("无尽之刃", "收集者", "幻影之舞", "疾射火炮", "多米尼克领主的致意", "狂热", "灵巧披风", "夺萃之镰", "卢安娜的飓风") || Has("关键暴击", "珠光护手", "双发快射", "易损", "暴击律动", "灵魂虹吸", "会心防御", "会心治疗", "珠光手镯", "双生火焰");
                onHit = toSpeed || Own("纳什之牙", "破败王者之刃", "鬼索的狂暴之刃", "智慧末刃", "巨型九头蛇") || Has("火上浇油", "注魔", "重量级打击手", "点亮他们！", "秘术冲拳") || Is("KogMaw Kayle Kaisa Vayne MasterYi Varus Teemo");
                burn = Own("兰德里的折磨", "黯炎火炬", "日炎圣盾", "璀璨回响") || Has("火上浇油", "炼狱导管");
                health = player.HighHealth || Own("心之钢", "狂徒铠甲", "巨型九头蛇", "日炎圣盾", "璀璨回响") || Has("歌利亚巨人", "坦克引擎", "星界躯体", "吞噬灵魂") || Is("Chogath Sion DrMundo");
                usesMana = hero.CanUseMana(player);
                manaGear = hasManaItem;
                // 已转成法强的装备法力不能再当作蓝量。实际读到的上限优先于职业或装备推测。
                mana = usesMana && (player.Resource == ResourceKind.Mana ? player.HighMana :
                    (!Has("没法力，没问题") && manaGear) || Is("Ryze Kassadin Anivia Karthus Cassiopeia"));
                ultimate = Is("Amumu Annie Ashe Azir Brand FiddleSticks Galio Gangplank JarvanIV Jinx Karthus Kennen Lissandra Lux Malphite Maokai MissFortune Nami Neeko Orianna Ornn Rakan Rell Renata Sejuani Seraphine Shen Sona Soraka Varus Velkoz Vladimir MonkeyKing Xerath Zyra Zilean");
            }

            Rating Growth(bool fits, string reason) {
                if (late) return Score(fits ? 53 : 36, 36, "拿得偏晚，叠层时间短");
                if (!fits) return Score(49, 35, "叠层收益有限");
                return Score(early ? 89 : 77, early ? 60 : 54, reason);
            }

            // 只在已选名单核实后计算第二项的起始属性，抽到的随机奖励不能拿入口牌代替。
            Rating SecondGrowth(string name, bool fits, string reason) {
                var growth = Growth(fits, reason);
                if (secondBonus == 0) return growth;
                bool hp = name == "吞噬灵魂";
                string start = "第二选送" + secondBonus + (hp ? "生命" : "法强");
                string extra = hp ? (control ? "定身继续叠" : "后续难叠") :
                    toAttack ? "转为攻击力" : magic ? "命中继续叠" : "法强收益低";
                // 即时兑现主要改善保底。缺少后续触发条件时，仍不把它当成高成长目标。
                return Score(growth.Value + 7, Math.Min(growth.Value + 7, growth.Floor + 16), start + "，" + extra);
            }

            Rating Upgrade(bool owned, bool fits, string reason) {
                if (owned) return Score(88, 82, reason);
                if (late || !fits) return Score(34, 26, "缺对应装备，转装成本高");
                return Score(66, 42, "需补对应装备才成型");
            }

            Rating PowerGain() {
                return magic ? Score(76, 74, "法强提升主力技能收益") : Score(41, 34, "当前路线对法强需求低");
            }

            Rating AttackGain() {
                return physical ? Score(76, 74, "攻击力提升物理输出") : Score(41, 34, "攻击力难强化主力技能");
            }

            public Rating Evaluate(string name) {
                if (picks.Contains("回归基本功")) {
                    Rating affected = WithoutUltimate(name);
                    if (affected != null) return affected;
                }
                // 两种相反转换同时出现时没有顺序证据，不能指定哪些属性留下。
                if (toAttack && toPower) {
                    switch (name) {
                        case "超强大脑": case "尤里卡": case "神射法师": case "狂热者":
                        case "大力": case "巫师式思考": case "巫妖大脑": case "超凡邪恶":
                        case "物法皆修": case "王冠之重": case "没法力，没问题": return null;
                    }
                }
                switch (name) {
                    case "珠光护手":
                        if (caster && (Has("关键暴击") || Own("无尽之刃"))) return Score(94, 79, "现有暴击能放大技能伤害");
                        if (caster && crit) return Score(90, 75, "已有暴击，技能也能受益");
                        if (caster) return Score(82, 59, "主力技能可打出暴击");
                        return Score(52, 44, "普攻为主，技能暴击收益低");
                    case "易损":
                        if (burn && (dot || crit)) return Score(96, 79, "多段持续伤害可以暴击");
                        if (burn) return Score(89, 72, "现有灼烧可触发暴击");
                        if (dot) return Score(85, 69, "持续伤害多次尝试暴击");
                        if (Own("破败王者之刃", "纳什之牙")) return Score(65, 50, "已有装备伤害可尝试暴击");
                        return Score(39, 30, "持续伤害来源少");
                    case "炼狱导管":
                        if (burn) return Score(96, 82, "已有灼烧可加快技能回转");
                        if (dot) return Score(92, 76, "持续输出利于叠灼烧");
                        if (caster) return Score(83, 68, "技能灼烧加快下轮施法");
                        return Score(55, 45, "主要靠普攻，灼烧叠得慢");
                    case "魔法飞弹":
                        if (poke) return Score(92, 78, "远程消耗放大飞弹伤害");
                        if (dot || caster) return Score(77, 66, "技能命中附带飞弹");
                        return Score(52, 43, "贴身难打满飞弹距离");
                    case "老练狙神":
                        if (poke) return Score(88, 64, "远距离命中加快技能回转");
                        return Score(41, 34, "难稳定拉开施法距离");
                    case "小蜜蜂！！！": case "炽烈黎明":
                        if (poke || dot || control) return Score(79, 69, "技能频繁命中，方便接伤害");
                        return Score(41, 34, "缺少连续技能命中机会");
                    case "有始有终": case "玻璃大炮":
                        if (poke) return Score(84, 56, "远程抢先手打高爆发");
                        return Score(56, 37, "近身交战风险较高");
                    case "侵蚀": case "将他们放倒倒倒":
                        if (dot || attack) return Score(81, 69, "持续命中更快叠满层数");
                        return Score(41, 34, "爆发间隔长，叠层较慢");
                    case "穿针引线":
                        if (physical || magic) return Score(78, 76, "穿透直接提高输出");
                        return Score(41, 34, "以辅助为主，穿透收益有限");
                    case "巫师式思考": case "巫妖大脑":
                        if (toAttack) return physical ? Score(76, 70, "新增法强转为攻击力") :
                            Score(41, 34, "法强会转成攻击力，难补技能伤害");
                        return PowerGain();
                    case "大力":
                        if (toSpeed && (toPower || speedConverted)) return null;
                        if (toSpeed) return attack ? Score(76, 70, "攻击力转攻速，多打攻击特效") :
                            Score(41, 34, "攻击力转攻速，难补单次爆发");
                        if (toPower) return Score(76, 70, "额外攻击力转为法强");
                        return AttackGain();
                    case "物理转魔法":
                        if (toAttack || toSpeed) return null;
                        return PowerGain();
                    case "魔法转物理":
                        if (toPower || toSpeed) return null;
                        if (Has("超强大脑", "尤里卡", "神射法师")) return Score(12, 8, "转走法强会削弱已有强化");
                        return AttackGain();
                    case "超强大脑":
                        if (toAttack) return Rating.NoTrigger("法强转攻击力，难撑起护盾");
                        if (magic) return Score(78, 76, "法强同时提供保命护盾");
                        return Score(41, 34, "法强不足，护盾难撑高");
                    case "尤里卡":
                        if (toAttack) return Rating.NoTrigger("法强转攻击力，难再换急速");
                        if (magic) return Score(81, 74, "法强转急速，技能转得快");
                        return Score(41, 34, "法强偏少，转化急速有限");
                    case "回归基本功":
                        if (Is("Jayce Nidalee Elise Udyr")) return null;
                        if (Has("终极刷新", "终极循环往复", "奥术公理", "终极唤醒", "终极不可阻挡", "你摸不到",
                            "最终形态", "和我一起困在这里", "精怪魔法", "杀戮时间到了") || HasUltimateSlot())
                            return Score(12, 8, "封印大招会浪费已有强化");
                        bool reduced = false;
                        foreach (string pick in picks) {
                            Rating affected = WithoutUltimate(pick);
                            if (affected == null) continue;
                            if (affected.Inactive) return Score(12, 8, "封印大招会浪费已有强化");
                            reduced = true;
                        }
                        if (reduced) return Score(24, 16, "封印大招会削弱已有强化");
                        if (Is("KogMaw Ezreal Zoe")) return Score(64, 38, "强化基础技能但会失去大招");
                        return Score(36, 30, "封印大招影响团战");
                    case "纯粹主义者 - 术师":
                        if (Has("大腕")) return null;
                        if (caster && !attack) return Score(82, 74, "主要靠技能，攻速换急速");
                        return Score(36, 26, "攻速转急速会拖慢普攻");
                    case "循环往复": case "大法师":
                        if (caster || control || heal) return Score(77, 69, "技能轮转更快");
                        return Score(41, 34, "普攻为主，技能回转收益小");
                    case "急急小子":
                        if (!toAttack && Has("尤里卡")) return Score(85, 77, "已有急速还能换移速");
                        return Score(60, 51, "急速堆高后移速更强");
                    case "超凡邪恶":
                        if (toAttack) return SecondGrowth(name, physical, "技能命中叠法强，再转攻击力");
                        return SecondGrowth(name, magic, "反复命中能永久叠法强");
                    case "无限循环往复": case "缩小引擎":
                        return Growth(caster || heal || control, "参与击杀能继续叠急速");
                    case "叠角龙":
                        return Growth(Is("Veigar Nasus Smolder AurelionSol Sion Senna Thresh Chogath Kindred Swain Bard"), "加快英雄自身永久叠层");
                    case "海牛阿福的勇士": case "命运之武器":
                        return Growth(true, "早拿有时间累积参与击杀");
                    case "虚幻武器":
                        if (onHit && (poke || dot || caster)) return Score(95, 80, "技能可带出现有攻击特效");
                        if (onHit) return Score(84, 71, "现有特效多了技能触发途径");
                        return Score(54, 38, "还缺高收益攻击特效");
                    case "神射法师": case "狂热者":
                        if (toAttack) {
                            if (name == "神射法师") return Rating.NoTrigger("法强转攻击力，普攻难再附伤");
                            return attack ? Score(74, 60, "还能补暴击，少了法强加成") :
                                Score(39, 30, "法强已转走，暴击也难利用");
                        }
                        if (magic && (attack || Own("纳什之牙"))) return Score(91, 77, "法强和持续普攻都能利用");
                        if (magic) return Score(65, 46, "需穿插普攻兑现法强");
                        return Score(39, 30, "当前法强收益低");
                    case "物法皆修":
                        if (toAttack && attack && physical) return Score(83, 68, "普攻叠法强，再转攻击力");
                        if (toPower && caster) return Score(83, 68, "技能命中叠攻击力，再转法强");
                        goto case "鼓声暴起 低音轰鸣";
                    case "鼓声暴起 低音轰鸣": case "装甲冲击": case "吸元秘术": case "扳机炼狱":
                        if (hybrid || (attack && caster) || Own("三相之力", "巫妖之祸")) return Score(83, 68, "技能穿插普攻容易触发");
                        return Score(41, 34, "技能后难稳定衔接普攻");
                    case "双刀流": case "台风": case "双发快射":
                        if (attack && onHit && (crit || name != "双发快射")) return Score(93, 78, "普攻频繁，能多次施加特效");
                        if (attack && onHit) return Score(85, 60, "再补暴击可多打攻击特效");
                        if (attack) return Score(74, 60, "普攻多，补特效后更强");
                        return Score(47, 36, "普攻频率限制特效收益");
                    case "灵巧":
                        if (Has("大腕") && Has("纯粹主义者 - 术师")) return null;
                        if (Has("大腕")) return crit ? Score(79, 68, "攻速转暴伤，放大已有暴击") :
                            Score(55, 39, "攻速转暴伤，还需要暴击率");
                        if (Has("纯粹主义者 - 术师")) return caster ? Score(77, 69, "攻速转急速，加快技能轮转") :
                            Score(52, 39, "攻速转急速，难加快普攻");
                        if (attack) return Score(79, 78, "攻速直接提升持续普攻");
                        return Score(41, 34, "普攻频率受限或依赖技能");
                    case "火上浇油": case "点亮他们！": case "注魔": case "秘术冲拳": case "踢踏舞": case "战争交响乐": case "伤不过三": case "缩小射线":
                        if (attack || (toSpeed && !speedConverted)) return Score(85, 72, "持续普攻容易反复触发");
                        return Score(41, 34, "普攻少，触发频率低");
                    case "暴击律动":
                        if (attack && crit) return Score(89, 74, "已有暴击，普攻更快叠攻速");
                        return Score(56, 43, "需要攻速与暴击配合");
                    case "灵魂虹吸": case "会心防御": case "关键暴击":
                        if (crit || marksman || Is("Yasuo Yone Tryndamere")) return Score(82, 65, "适合继续走暴击路线");
                        return Score(54, 40, "缺少暴击配合");
                    case "大腕":
                        if (Has("纯粹主义者 - 术师")) return null;
                        if (Is("Jhin Graves") || (physical && crit && !onHit)) return Score(87, 61, "攻速换暴伤，强化单发爆发");
                        return Score(41, 34, "失去攻速会影响持续普攻");
                    case "嗡嗡怪兽":
                        if (toPower || toAttack) return null;
                        if (speedConverted) return Score(41, 34, "仍有攻击特效，攻速则会转走");
                        if (attack && onHit && !crit) return Score(86, 59, "攻速能多次触发已有特效");
                        return Score(41, 34, "攻击力转换会损失爆发");
                    case "王冠之重":
                        if (toAttack && physical) return Score(82, 53, "法强转攻击力，但移速降低");
                        if (toPower && magic) return Score(82, 53, "额外攻击力转法强，但移速降低");
                        if (toAttack || toPower) return Score(58, 44, "降低移速，拉扯更难");
                        return hybrid ? Score(82, 53, "双加成换输出，但移速降低") : Score(58, 44, "降低移速，拉扯更难");
                    case "罪恶快感": case "屹立不倒":
                        if (attack) return Score(80, 54, "持续普攻能发挥攻速加成");
                        return Score(41, 34, "普攻占比低，攻速利用少");
                    case "万用瞄准镜": case "更万用的瞄准镜": case "最万用的瞄准镜": case "远射天资":
                        if (marksman || attack) return Score(82, 73, "保持距离持续普攻");
                        return Score(41, 34, "很少持续普攻，射程收益小");
                    case "亮出你的剑":
                        if (Is("Samira Graves Urgot Nilah")) return Score(80, 49, "贴身打法更能利用近战加成");
                        return Score(41, 34, "牺牲射程增加输出风险");
                    case "狙神飞星":
                        return Growth(poke, "远程消耗方便完成狙击任务");
                    case "全心为你": case "天音爆": case "风语者的祝福": case "急救用具": case "信念者的强化": case "灵魄炸弹": case "迷人蝴蝶": case "至高天诺言":
                        if (heal) return Score(87, 77, "能反复为队友提供治疗或护盾");
                        return Score(41, 34, "缺少稳定的友军治疗或护盾");
                    case "音之屏障":
                        if (shield) return Score(83, 72, "护盾还能帮队友加速");
                        return Score(41, 34, "缺少给队友套盾的手段");
                    case "会心治疗":
                        if (heal && crit) return Score(92, 73, "已有暴击还可放大治疗护盾");
                        if (heal) return Score(80, 61, "治疗护盾也能暴击");
                        return Score(53, 40, "需要治疗或护盾配合");
                    case "死亡之环":
                        if (sustain && (!shield || Is("Sona Nami Milio Taric Rakan Senna Seraphine Yuumi"))) return Score(84, 68, "回血还能转为额外伤害");
                        return Score(41, 34, "回复有限，额外伤害偏低");
                    case "蛋白粉奶昔":
                        if (heal && (titanResists || front || Own("锁子甲", "负极斗篷", "日炎圣盾"))) return Score(85, 75, "双抗还能增强治疗护盾");
                        return Score(41, 34, titanResists ? "已有双抗，缺治疗或护盾" : "还需双抗配合治疗或护盾");
                    case "强力护盾":
                        if (Has("巨像的勇气", "快中求稳") || (!toAttack && Has("超强大脑")) || (usesMana && Has("蓝色屏障")) || Is("Karma Shen Janna Mordekaiser Sion Sett Riven Vi Nautilus Udyr")) return Score(83, 70, "已有护盾可触发适应之力");
                        return Score(41, 34, "缺少稳定护盾来源");
                    case "咏叹奏鸣":
                        if (Has("天音爆", "全心为你", "风语者的祝福", "急救用具", "死亡之环")) return Score(92, 83, "自动治疗联动已有强化");
                        return Score(77, 75, "自动治疗与加速支援队友");
                    case "残忍": case "巨像的勇气": case "不动如山": case "扇巴掌":
                        if (Is("Leona Nautilus Rell Alistar Maokai Amumu Zac Thresh Sejuani")) return Score(92, 82, "多段硬控能稳定触发");
                        if (control) return Score(81, 64, "自身硬控可触发强化");
                        return Score(41, 34, "缺稳定定身手段");
                    case "吞噬灵魂":
                        return SecondGrowth(name, control, "定身能持续叠最大生命值");
                    case "冰寒":
                        if (Is("Ashe Anivia Cassiopeia Nasus Zilean Seraphine MissFortune KogMaw Rumble Swain Velkoz Karma") || Own("瑞莱的冰晶节杖", "冰脉护手")) return Score(80, 72, "已有减速更方便留人");
                        return Score(41, 34, "缺少能持续施加的减速");
                    case "全凭身法": case "大地苏醒": case "暗影疾奔": case "狂徒豪气": case "快中求稳":
                        if (Is("Riven Yasuo Irelia Akali Ambessa Katarina Kalista")) return Score(93, 76, "多段位移方便反复触发");
                        if (dash) return Score(79, 67, "自身位移可触发强化");
                        return Score(41, 34, "缺稳定的位移技能");
                    case "仆从大师":
                        if (Is("Annie Yorick Ivern Zyra Heimerdinger Malzahar Shaco")) return Score(92, 78, "直接增强召唤物输出和生存");
                        return Score(41, 34, "缺少主力召唤物");
                    case "旋转至胜":
                        if (Is("Garen Katarina Samira MonkeyKing Tryndamere")) return Score(93, 75, "主力旋转技能伤害更高");
                        return Score(41, 34, "核心技能不靠旋转输出");
                    case "别停止引导":
                        if (Is("Katarina MissFortune Nunu Velkoz Jhin Xerath Karthus Warwick Malzahar FiddleSticks")) return Score(83, 71, "引导期间护盾保护施法");
                        return Score(41, 34, "缺少关键引导技能");
                    case "蓝色屏障":
                        if (!usesMana) return Rating.NoTrigger("不消耗法力，难靠它获得护盾");
                        if (Has("溢流")) return Score(87, 72, "溢流让耗蓝翻倍，护盾也更厚");
                        if (caster && mana) return Score(80, 64, "频繁施法，消耗法力换护盾");
                        return Score(50, 41, "护盾取决于实际耗蓝");
                    case "溢流": case "由心及物":
                        if (!usesMana) return Rating.NoTrigger("不使用法力，难获法力加成");
                        if (mana) return name == "由心及物" ? Score(83, 70, "法力充足，转成额外生命") :
                            Score(83, 65, "法力上限高，技能增强但耗蓝翻倍");
                        return Score(41, 34, "法力储备有限，加成偏低");
                    case "没法力，没问题":
                        if (toAttack) return Score(41, 34, "法强会转走，还会损失装备法力");
                        if (magic && manaGear && !Is("Ryze Kassadin Anivia Karthus Cassiopeia")) return Score(82, 60, "装备法力可换法强");
                        if (!usesMana) return Score(49, 32, "可把法力装备转为法强");
                        return Score(49, 32, "需权衡法力损失");
                    case "星界躯体":
                        if (front && !attack) return Score(77, 72, "承伤为主，增血代价小");
                        return Score(41, 34, "降低伤害影响主力输出");
                    case "歌利亚巨人": case "黎明使者的坚决":
                        if (health || front) return Score(85, 81, "提高前排持续承伤能力");
                        return Score(71, 69, "补足生命容错");
                    case "重量级打击手":
                        if (health && engage) return Score(89, 78, "已有生命值能转为普攻伤害");
                        return Score(53, 44, "缺生命堆叠或近身普攻");
                    case "史莱姆时间": case "泰坦的坚决": case "无尽大杀四方": case "豪猪": case "孤勇者": case "软弹啪叽抓": case "生机迸发": case "舞会女王":
                        if (front || (engage && dash)) return Score(81, 68, "贴身团战更容易发挥");
                        return Score(41, 34, "远程站位难贴身触发");
                    case "坦克引擎":
                        if (!late && health && front && Has("吞噬灵魂")) return Score(93, 55, "叠血放大收益，阵亡会掉层");
                        return Growth(front || health, "尽早参与击杀积累生命值");
                    case "钢化你心":
                        if (Own("心之钢")) return Score(late ? 74 : 90, late ? 44 : 56, "已有心之钢，还需满足层数");
                        return Score(46, 27, "要先买心之钢并叠层");
                    case "沃格勒特的巫师帽":
                        if (Own("灭世者的死亡之帽") && Own("中娅沙漏")) return Score(97, 94, "帽子和中娅都已具备");
                        if (Own("灭世者的死亡之帽")) return Score(78, 56, "已有帽子，还缺中娅沙漏");
                        if (Own("中娅沙漏")) return Score(78, 56, "已有中娅，还缺灭世者的死亡之帽");
                        return Score(57, 34, "还缺灭世者的死亡之帽和中娅沙漏");
                    case "艾卡西亚的陷落":
                        if (Own("日炎圣盾") && Own("璀璨回响")) return Score(95, 91, "两件献祭装备都已具备");
                        if (Own("日炎圣盾")) return Score(76, 56, "已有日炎圣盾，还缺璀璨回响");
                        if (Own("璀璨回响")) return Score(76, 56, "已有璀璨回响，还缺日炎圣盾");
                        return Score(51, 30, "还缺日炎圣盾和璀璨回响");
                    case "升级：无尽之刃":
                        return Upgrade(Own("无尽之刃"), crit || marksman, "已有无尽，可放大暴击上限");
                    case "升级：收集者":
                        return Upgrade(Own("收集者"), physical, "已有收集者，处决还能成长");
                    case "升级：献祭":
                        return Upgrade(Own("日炎圣盾", "璀璨回响"), front, "已有献祭，贴身可赚金币");
                    case "升级：耀光":
                        return Upgrade(Own("耀光", "三相之力", "巫妖之祸", "冰脉护手", "夺萃之镰", "黄昏与黎明"), hybrid || physical, "已有咒刃可增伤回血");
                    case "升级：中娅":
                        if (Own("中娅沙漏")) return Upgrade(true, magic, "已有中娅，凝滞更灵活");
                        return Upgrade(Own("沃格勒特的巫师帽"), magic, "已有巫师帽，凝滞更灵活");
                    case "升级：花晓之剑":
                        return Upgrade(Own("花晓之剑"), heal, "已有花晓，普攻强化治疗");
                    case "升级：风暴狂涌":
                        return Upgrade(Own("风暴狂涌"), magic, "已有风暴狂涌可扩大爆发");
                    case "升级：贪欲九头蛇":
                        return Upgrade(Own("贪欲九头蛇"), physical && engage, "已有九头蛇，技能可顺劈");
                    case "尖端发明家":
                        if (Own("中娅沙漏", "救赎", "心之钢", "焚天", "海克斯科技火箭腰带")) return Score(83, 75, "缩短已购装备效果的冷却");
                        return Score(41, 34, "缺少依赖冷却的装备");
                    case "大师铸就":
                        if (burn || onHit || Has("魔法飞弹", "双生火焰", "残忍")) return Score(86, 76, "已有额外伤害可被放大");
                        return Score(41, 34, "需要合适的可升级装备");
                    case "终极刷新": case "终极循环往复": case "奥术公理": case "终极唤醒":
                        if (Has("回归基本功")) return Rating.NoTrigger("大招已被封印");
                        if (name == "终极唤醒") return Score(caster || control ? 85 : 62, 57, "开大后可再打一轮基础技能");
                        if (ultimate) return Score(89, 71, "加快关键团战大招回转");
                        return Score(54, 42, "对大招回转依赖较低");
                    case "终极不可阻挡": case "你摸不到": case "最终形态": case "和我一起困在这里":
                        if (Has("回归基本功")) return Rating.NoTrigger("大招已被封印");
                        if (engage && !marksman) return Score(83, 71, "开大进场时多一层保护");
                        return Score(41, 34, "开大时不常贴身承伤");
                    case "杀戮时间到了":
                        if (Has("回归基本功")) return Rating.NoTrigger("大招已被封印");
                        if (Has("终极唤醒")) return Score(90, 68, "开大刷新小技能，方便追加伤害");
                        return Score(caster || attack ? 79 : 60, 48, "开大后继续输出才能蓄伤");
                    case "精怪魔法":
                        if (Has("回归基本功")) return Rating.NoTrigger("大招已被封印");
                        if (Is("Shen Soraka Zilean Tryndamere Kindred")) return Rating.NoTrigger("大招本身不造成伤害");
                        if (Is("Brand FiddleSticks Kennen MissFortune Malphite Neeko Karthus Lux Gangplank Orianna Zyra Velkoz Katarina Amumu Rumble")) return Score(87, 70, "范围大招方便覆盖多人");
                        return Score(41, 34, "大招难覆盖多个目标");
                    case "双生火焰":
                        if (caster && crit) return Score(90, 74, "技能飞弹兼顾现有暴击");
                        return Score(69, 54, "技能命中附带额外飞弹");
                    // 只计两条文字明确写出的效果，不推算套装层数、命中率或急速叠加值。
                    case "神圣雪球":
                        if (snowball && Has("冰雪爆裂")) return Score(91, 71, "雪球二段击飞时短暂免伤");
                        return engage && !marksman ? Score(82, 66, "雪球进场可短暂免伤") : Score(47, 35, "需要跟进雪球才免伤");
                    case "史上最大雪球":
                        if (snowball && Has("弹球", "下雪天")) return Score(91, 74, "雪球能穿兵，更易打出额外伤害");
                        if (snowball && Has("冰雪爆裂", "神圣雪球")) return Score(90, 72, "穿兵命中后更容易接二段");
                        return Score(82, 66, "雪球穿兵，远程也能击飞");
                    case "下雪天":
                        if (snowball && Has("史上最大雪球")) return Score(88, 75, "穿兵雪球命中再添魔法伤害");
                        if (snowball && Has("弹球")) return Score(86, 67, "雪球命中兼有真伤和魔法伤害");
                        return Score(poke ? 77 : 70, 56, "雪球命中增伤，不必跟进");
                    case "弹球":
                        if (Has("史上最大雪球")) return Score(91, 69, "穿兵雪球命中再添真实伤害");
                        if (Has("下雪天")) return Score(89, 68, "雪球命中兼有魔法伤害和真伤");
                        return Score(poke ? 72 : 63, 48, "命中附真伤，弹墙后更强");
                    case "闪光弹":
                        return engage && !marksman ? Score(74, 50, "闪现进场爆炸减速") : Score(46, 33, "闪现落点要靠近敌人才有收益");
                    case "闪现向前":
                        return Score(83, 71, "闪现多次充能，能进也能退");
                    case "闪闪现现":
                        return Score(80, 68, "额外闪现方便进退");
                    case "俯冲轰炸": case "鲨鱼诱饵":
                        if (Has("坦克引擎", "扇巴掌", "王冠之重", "缩小引擎")) return Score(36, 22, "靠阵亡触发，但阵亡会损失层数");
                        if (Has("小丑学院", "俯冲轰炸", "鲨鱼诱饵")) return Score(engage ? 86 : 65, 42, "阵亡后还能追加范围伤害");
                        if (name == "鲨鱼诱饵") return Score(engage ? 72 : 55, 39, "阵亡后能移位让鲨鱼咬人");
                        return Score(engage ? 69 : 40, 32, "阵亡时要贴近敌人才有收益");
                    case "唯快不破":
                        if (Has("踢踏舞", "练腿日", "暗影疾奔") || Is("Hecarim Lillia Rammus Singed Zeri")) return Score(84, 64, "利用移速差放大伤害");
                        return Score(41, 34, "移速差不够稳定");
                    case "渴血": case "术士果汁盒":
                        if (physical || magic) return Score(76, 70, "输出同时回复生命");
                        return Score(41, 34, "输出低，吸血收益有限");
                    case "夜狩": case "杀意翻涌": case "飞升仪式":
                        if (Role("assassin") || attack) return Score(80, 52, "方便团战追击和连续收割");
                        return Score(41, 34, "难快速衔接下一次收割");
                    case "海洋龙魂":
                        return Score(77, 75, "伤害敌方英雄后可续航");
                    case "山脉龙魂":
                        return Score(73, 71, "脱战护盾抵挡消耗");
                    case "防护面纱":
                        return Score(78, 76, "法术护盾可挡先手技能");
                    case "练腿日":
                        return Score(72, 71, "移速和减速抗性方便拉扯");
                    case "逃跑计划": case "吵闹鬼":
                        return Score(74, 71, "护盾和移速增加脱身机会");
                    case "炼狱龙魂": case "海克斯科技龙魂":
                        return Score(75, 73, "技能或普攻都可补伤害");
                    case "神圣干预":
                        return Score(72, 54, "靠近队友可共享短暂无敌");
                    case "夺金":
                        return Score(73, 65, "命中英雄能补金币和移速");
                    case "自然即是治愈":
                        return Score(62, 48, "需利用草丛回血");
                    case "升级：死亡之舞":
                        return Upgrade(Own("死亡之舞"), physical && engage, "已有死舞，参与击杀加强回血");
                    case "升级：焚天":
                        return Upgrade(Own("焚天"), physical && engage, "已有焚天，回血触发更快");
                    case "喂呜喂呜":
                        if (heal) return Score(81, 74, "更易救援残血队友");
                        return Score(41, 34, "救援队友的机会有限");
                    case "超坚定风采":
                        if (front) return Score(82, 79, "双抗和韧性利于前排承伤");
                        if (titanResists) return Score(76, 72, "放大保持坚定的双抗");
                        return Score(68, 66, "双抗韧性提高容错");
                    case "坚不可破":
                        if (titanResists || Own("锁子甲", "日炎圣盾", "冰脉护手", "荆棘之甲", "兰顿之兆", "冰霜之心") || Is("Malphite Rammus Ornn")) return Score(84, 77, "放大已有护甲收益");
                        return Score(62, 51, "补护甲应对物理伤害");
                    case "秘术卫士":
                        if (titanResists || Own("璀璨回响", "振奋盔甲", "自然之力", "负极斗篷") || Is("Galio Ornn")) return Score(84, 77, "放大已有魔抗收益");
                        return Score(62, 51, "补魔抗应对魔法伤害");
                    case "高压锅":
                        if (health && front) return Score(91, 74, "血量放大贴身灼烧，利于完成任务");
                        if (front) return Score(84, 69, "贴身叠灼烧推动任务");
                        return Score(41, 34, "难以持续贴身叠灼烧");
                    case "终极九头蛇":
                        int hydraCount = (Own("贪欲九头蛇") ? 1 : 0) + (Own("亵渎九头蛇") ? 1 : 0) + (Own("巨型九头蛇") ? 1 : 0);
                        if (hydraCount == 3) return Score(96, 92, "三种九头蛇都已具备");
                        if (hydraCount == 2) {
                            if (!Own("贪欲九头蛇")) return Score(78, 58, "已有两件九头蛇，还缺贪欲九头蛇");
                            if (!Own("亵渎九头蛇")) return Score(78, 58, "已有两件九头蛇，还缺亵渎九头蛇");
                            return Score(78, 58, "已有两件九头蛇，还缺巨型九头蛇");
                        }
                        if (hydraCount == 1) {
                            if (Own("贪欲九头蛇")) return Score(60, 42, "还缺亵渎九头蛇和巨型九头蛇");
                            if (Own("亵渎九头蛇")) return Score(60, 42, "还缺贪欲九头蛇和巨型九头蛇");
                            return Score(60, 42, "还缺贪欲九头蛇和亵渎九头蛇");
                        }
                        return Score(41, 34, "还缺贪欲、亵渎和巨型九头蛇");
                    case "翻倍时间":
                        if (!usesMana) return Score(caster ? 57 : 41, 34, "双技能连击仍能追加魔法伤害");
                        if (caster) return mana ? Score(80, 66, "技能连击能补充最大法力") :
                            Score(68, 54, "双技能连击补伤害和法力上限");
                        return Score(41, 34, "不容易连续命中两种技能");
                    case "不祥契约":
                        if (magic && sustain && !shield) return Score(82, 48, "自身回复可缓和施法掉血");
                        return Score(41, 34, "持续施法有掉血风险");
                    case "濒死悟道":
                        if (attack || dot) return Score(77, 51, "持续输出方便累积复活层数");
                        return Score(41, 34, "不易连续输出叠满层数");
                    case "吃过路兵":
                        if (dash) return Score(79, 59, "位移方便调整角度打破绽");
                        return Score(41, 34, "缺少位移，难调整破绽角度");
                    case "火狐": case "回力OK镖":
                        if (engage && !marksman) return Score(73, 59, "贴身团战容易覆盖敌人");
                        return Score(41, 34, "不常贴近目标");
                    case "小丑学院":
                        if (Role("assassin")) return Score(80, 52, "潜行绕后方便打背刺");
                        return Score(41, 34, "正面作战难绕后背刺");
                    case "巨人杀手":
                        if (!health && !Has("歌利亚巨人")) return Score(72, 52, "体型较小时更容易增伤");
                        return Score(41, 34, "体型成长可能削弱增伤");
                    case "水果化":
                        if (mana || heal) return Score(70, 60, usesMana ? "利用击杀水果回复血蓝" : "拾取水果回复生命");
                        return Score(41, 34, "回复依赖参与击杀再拾取");
                    case "男爵之手":
                        if (physical || magic) return Score(74, 71, "适应之力直接提高输出");
                        return Score(41, 34, "输出属性不是首要需求");
                    case "拯救": case "黄铜爆音":
                        if (!front) return Score(73, 64, "击退近身敌人争取空间");
                        return Score(41, 34, "击退可能让目标脱离近身范围");
                    case "溺水之赠礼":
                        if (physical && Role("assassin") && !front) return Score(81, 57, "牺牲额外生命换穿甲");
                        return Score(41, 34, "转化生命降低前排容错");
                    case "电涌力场":
                        if (caster && !dash) return Score(75, 58, "留在区域内加快技能回转");
                        return Score(41, 34, "频繁移位难留在区域内");
                    case "利刃华尔兹":
                        if (Role("assassin") || (physical && engage)) return Score(77, 59, "突进时不可被选取");
                        return Score(41, 34, "贴身突进会改变输出站位");
                    case "科学狂人":
                        return Score(66, 46, "重生时随机获得一组属性");
                    case "罪恶快感！":
                        return Score(64, 47, "需控制飞弹命中目标");
                    case "转得我眩晕了":
                        return Score(59, 42, "需借地形摆荡进退");
                    case "面包和黄油":
                        if (Is("Rell") && Has("吞噬灵魂")) return Score(94, 82, "Q眩晕转得快，定身继续叠血");
                        if (Is("Ezreal Lux Xerath Morgana Blitzcrank Thresh Nautilus Nidalee Varus Zoe Ziggs Jayce Nasus Veigar Karthus Amumu Ahri"))
                            return Score(88, 80, "主力Q技能能更快再用");
                        return Score(67, 62, "缩短Q技能冷却");
                    case "面包和果酱":
                        if (Is("Ashe KogMaw Kaisa Soraka Sona Swain Lulu Janna Seraphine Lux Morgana Alistar Maokai Nami Milio"))
                            return Score(86, 78, "常用W技能更快转好");
                        return Score(66, 61, "缩短W技能冷却");
                    case "面包和奶酪":
                        if (Is("Veigar Lux Janna Lulu Karma Ahri Ezreal Tristana Fizz Vayne Leona Sona Brand Syndra Cassiopeia Gragas"))
                            return Score(86, 78, "关键E技能更快转好");
                        return Score(66, 61, "缩短E技能冷却");
                    default: return null;
                }
            }
        }
    }
}
