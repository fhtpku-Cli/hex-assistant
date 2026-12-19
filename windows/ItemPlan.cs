using System;
using System.Collections.Generic;
using System.Linq;

namespace HexAssistant {
    // 只给下一个目标。没有即时合成价格或对手数据，不声称现在能买或针对某个对手。
    public static class ItemPlan {
        static bool EarlyAD(string alias) { return alias == "Ezreal" || alias == "Jayce" || alias == "Smolder"; }
        static bool EarlyAP(string alias) { return alias == "Ryze" || alias == "Anivia" || alias == "Cassiopeia" || alias == "Kassadin"; }

        internal static bool EarlyTear(Player p) {
            HeroInfo hero;
            ItemInfo tear;
            return p.Level <= 6 && p.Items != null && p.Items.Length < 6 &&
                GameData.Items.TryGetValue(3070, out tear) && tear.KiwiRecipe && tear.Price > 0 && p.Gold >= tear.Price &&
                !String.IsNullOrEmpty(p.Champion) && GameData.Heroes.TryGetValue(p.Champion, out hero) &&
                hero.CanUseMana(p) && (EarlyAD(hero.Alias) || EarlyAP(hero.Alias));
        }

        // 只有明确对应的奖励编号能证明任务已兑现。散件、凑齐材料、属性和层数都不作为结算证据。
        internal static string RewardFor(int id) {
            switch (id) {
                case 226668: return "终极九头蛇";
                case 228002: return "沃格勒特的巫师帽";
                case 223069: return "艾卡西亚的陷落";
                default: return null;
            }
        }

        public static Advice Shop(Snapshot s) {
            if (s == null || !s.Ready || s.Phase != Phase.Shop || s.Current == null ||
                s.Current.Phase != Phase.Shop || s.Current.Anchors == null || s.Current.Anchors.Length != 1 ||
                s.Current.Anchors[0].Width <= 0 || s.Current.Anchors[0].Height <= 0) return new Advice();

            Player p = s.Player;
            HeroInfo hero;
            if (p == null || p.Level <= 0 || p.Gold < 0 || String.IsNullOrWhiteSpace(p.Champion) ||
                !GameData.Heroes.TryGetValue(p.Champion, out hero) || String.IsNullOrEmpty(hero.Alias) ||
                hero.Roles == null || hero.Roles.Length == 0 || p.Items == null || p.Items.Length > 6 ||
                p.Items.Any(id => !GameData.Items.ContainsKey(id)) || s.Chosen == null ||
                s.Chosen.Length != p.ExpectedPicks || s.Chosen.Distinct().Count() != s.Chosen.Length ||
                s.Chosen.Any(a => String.IsNullOrEmpty(a) || !GameData.Augments.ContainsKey(a))) return new Advice();

            return new Plan(p, hero, s.Chosen.Except(s.RewardedQuests)).Choose();
        }

        // 调用时已确认两份背包相同，且仅其中一份达到购买门槛。
        internal static bool WouldStartTear(Player richer, IEnumerable<string> active) {
            HeroInfo hero;
            if (richer.Items.Any(id => !GameData.Items.ContainsKey(id)) ||
                !GameData.Heroes.TryGetValue(richer.Champion, out hero) || hero.Roles == null || hero.Roles.Length == 0) return true;
            return new Plan(richer, hero, active).CanStartTear();
        }

        // 仅对已有物品做系列判重。候选和配方均按地图 12 的具体编号核对。
        static int BaseId(int id) { return id >= 320000 && id < 330000 ? id - 320000 : id; }
        // 进化形态和另外的泪系成装不重复规划。
        static readonly int[] TearLine = { 3003, 3004, 3119, 2526, 3040, 3042, 3121, 2530 };

        sealed class Plan {
            readonly Player p;
            readonly HeroInfo hero;
            readonly HashSet<string> chosen;
            readonly HashSet<int> owned;
            readonly HashSet<string> ownedNames;
            int best;
            Tip tip;
            readonly bool toAttack, toPower, speedConverted, attackConverted;
            readonly bool magic, kaisaMage, attackTear, spellTear;

            public Plan(Player player, HeroInfo h, IEnumerable<string> picks) {
                p = player;
                hero = h;
                chosen = new HashSet<string>(picks);
                toAttack = chosen.Contains("魔法转物理");
                toPower = chosen.Contains("物理转魔法");
                speedConverted = Pick("大腕", "纯粹主义者 - 术师");
                attackConverted = toPower || Pick("嗡嗡怪兽");
                owned = new HashSet<int>(p.Items.Select(BaseId));
                ownedNames = new HashSet<string>(p.Items.Select(id => GameData.Items[id].Name));
                // 提前买泪与持有泪后必须核对同一条进化路线。
                magic = !toAttack && (Pick("没法力，没问题") || toPower ||
                    Has(3802, 6655, 3003, 3040, 4645, 3089, 3135) || p.HighPower);
                kaisaMage = Is("Kaisa") && (magic || Pick("老练狙神", "狙神飞星", "纯粹主义者 - 术师"));
                attackTear = EarlyAD(hero.Alias) || Is("Kaisa", "Varus", "Corki", "MissFortune", "Ashe");
                spellTear = kaisaMage || (magic && Is("Varus", "KogMaw", "Ezreal")) || (toPower && attackTear);
                EquipmentQuests(hero.Roles[0]);
            }

            // 同名变体（220000段、77xxxx 等）编号不等于基础编号，按名字补齐判重。
            bool Has(params int[] ids) {
                return owned.Overlaps(ids) || ids.Any(id => GameData.Items.ContainsKey(id) && ownedNames.Contains(GameData.Items[id].Name));
            }
            bool Pick(params string[] names) { return chosen.Overlaps(names); }
            bool Is(params string[] aliases) { return aliases.Contains(hero.Alias, StringComparer.OrdinalIgnoreCase); }

            // 只有任务明确要求同时持有的成装可以共存。普通组件、挺进破坏者和任务奖励仍占限购组。
            static bool Hydra(int id) { return id == 3074 || id == 3748 || id == 6698; }
            bool QuestPair(int target, int other) {
                if (Hydra(target) && Hydra(other)) return Pick("终极九头蛇") && !Has(226668);
                return (target == 3068 && other == 6664 || target == 6664 && other == 3068) &&
                    Pick("艾卡西亚的陷落") && !Has(223069);
            }

            // 先扣除实际合成会消耗的组件，再看剩余格是否和目标同属限持一件的组。
            bool Blocked(ItemInfo target, IEnumerable<int> remaining) {
                foreach (int id in target.Conflicts) {
                    if (QuestPair(target.Id, id)) continue;
                    if (remaining.Contains(id)) return true;
                    // 已购的同名变体仍用于判重，但不把异图组件当成本图材料。
                    if (!target.From.Contains(id) && Has(id)) return true;
                }
                return false;
            }

            // 一个组件只抵一条分支。已持有中间件时不再重复计算其下的基础件。
            static bool Match(int id, List<int> bag, HashSet<int> path, ref int progress) {
                ItemInfo item;
                if (!GameData.Items.TryGetValue(id, out item) || !item.KiwiRecipe || !path.Add(id)) return false;
                if (bag.Remove(id)) progress += item.From != null && item.From.Length > 0 ? 16 : 6;
                else if (item.From != null) {
                    foreach (int part in item.From) if (!Match(part, bag, path, ref progress)) return false;
                }
                path.Remove(id);
                return true;
            }

            // 直接配方需要逐个消耗，两个相同的材料不能由同一格代替。
            static bool ReadyToCombine(ItemInfo item, List<int> slots) {
                return item.From.Length >= 2 && item.From.All(id => slots.Remove(id));
            }

            // 基础件加 6、中间件加 16，未凑齐时最多加 32。齐全时再计一次合成释放格子的价值。
            // 这些分数只比较当前可行路线，不是胜率或金币估计。
            void Offer(int id, int priority, string why) {
                if (Has(id) || (TearLine.Contains(id) && Has(TearLine))) return;
                ItemInfo item;
                if (!GameData.Items.TryGetValue(id, out item)) return;
                if (!item.Finished || item.From == null || item.From.Length == 0 || String.IsNullOrEmpty(item.Name)) return;
                // 只在评估中娅时折算已用护臂。保留原始背包，不能直接推荐购买碎裂形态。
                var bag = new List<int>(p.Items);
                if (id == 3157) {
                    for (int i = 0; i < bag.Count; i++)
                        if (GameData.Items[bag[i]].UsedArmguard) bag[i] = 2420;
                }
                bool complete = ReadyToCombine(item, new List<int>(bag));
                int progress = 0;
                if (!Match(item.Id, bag, new HashSet<int>(), ref progress) || bag.Count >= 6 || Blocked(item, bag)) return;
                // 满栏时，两件合一腾一格已计入齐件奖励。每多腾一格按一个基础件计，仍受原上限约束。
                int extraSlots = complete && p.Items.Length == 6 ? item.From.Length - 2 : 0;
                int score = priority + (complete ? Math.Min(48, progress + 6 * extraSlots) + 16 : Math.Min(progress, 32));
                if (score <= best) return;
                best = score;
                if (complete && why.Length <= 16) why = "材料已齐，" + why;
                tip = new Tip { Label = "下一件成装", Title = item.Name, Reason = why, Highlight = true };
            }

            // 以当前背包为准，不假设赠品已经到账。任务还差一件时优先补齐，否则比较已有材料和英雄构筑。
            void EquipmentQuests(string role) {
                if (Pick("钢化你心")) Offer(3084, 150, "任务需要心之钢，尽早开始叠层");
                if (Pick("艾卡西亚的陷落") && !Has(223069)) {
                    int priority = Has(3068, 6664) ? 190 : 155;
                    Offer(3068, priority, "献祭任务补日炎圣盾");
                    Offer(6664, priority, "献祭任务补璀璨回响");
                }
                if (Pick("沃格勒特的巫师帽") && !Has(228002)) {
                    int priority = Has(3089, 3157) ? 190 : 155;
                    Offer(3157, priority + (Pick("升级：中娅") ? 12 : 0), "巫师帽任务补中娅，凝滞避险");
                    Offer(3089, priority + (p.HighPower && !toAttack ? 5 : 0),
                        toAttack ? "补齐巫师帽任务所需的帽子" : "巫师帽任务补帽子，放大法强");
                }
                if (Pick("终极九头蛇") && !Has(226668)) {
                    int count = (Has(3074) ? 1 : 0) + (Has(3748) ? 1 : 0) + (Has(6698) ? 1 : 0);
                    int priority = count == 2 ? 190 : count == 1 ? 165 : 155;
                    Offer(3074, priority + (Pick("升级：贪欲九头蛇") ? 12 : 0), "九头蛇任务补贪欲，增强续航");
                    Offer(3748, priority + (p.HighHealth || role == "tank" ? 5 : 0), "九头蛇任务补巨型，增加生命");
                    Offer(6698, priority + (role == "assassin" ? 5 : 0), "九头蛇任务补亵渎，增加穿甲");
                }
            }

            // 已选强化指定的装备效果不依赖额外攻击力和法强的换算次序。
            void EquipmentUpgrades() {
                if (Pick("升级：花晓之剑")) Offer(124011, 142, "普攻命中英雄，强化花晓治疗");
                if (Pick("升级：贪欲九头蛇")) Offer(3074, 142, "技能命中触发顺劈，增强续航");
                if (Pick("升级：献祭") && !Has(6664, 223069)) Offer(3068, 142, "贴身触发献祭，额外赚金币");
                if (Pick("升级：中娅") && !Has(228002)) Offer(3157, 142, "进场后开金身，凝滞期间还能走位");
                if (Pick("升级：风暴狂涌")) Offer(4646, 142, "让风啸稳定打出范围爆发");
                if (Pick("升级：无尽之刃")) Offer(3031, 145, "激活无尽升级，放大暴击收益");
                if (Pick("升级：收集者")) Offer(6676, 145, "越早触发处决，越早提高斩杀线");
                if (Pick("升级：焚天")) Offer(6610, 142, "激活焚天升级，首击回血");
                if (Pick("升级：死亡之舞")) Offer(6333, 142, "激活死亡之舞升级，延后承伤");
            }

            // 先按实际任务、互斥和法力路线判断。金币跨过价格时与正常出装使用同一套规则。
            public bool CanStartTear() {
                if (tip != null || !EarlyTear(p) || Has(3070) || Has(TearLine) ||
                    p.Items.Any(id => GameData.Items[id].CountsAsFinished) ||
                    Pick("物理转魔法", "魔法转物理", "没法力，没问题")) return false;
                ItemInfo target;
                int line = attackTear && !spellTear ? 3004 : 3003;
                return GameData.Items.TryGetValue(line, out target) && target.KiwiRecipe && target.Finished &&
                    target.From != null && target.From.Contains(3070) && !Blocked(target, p.Items);
            }

            public Advice Choose() {
                string role = hero.Roles[0];
                bool tearAP = EarlyAP(hero.Alias);
                bool convertsMana = Pick("没法力，没问题");
                bool canMana = hero.CanUseMana(p);
                if (CanStartTear()) {
                    var tear = new Tip { Label = "提前买", Title = GameData.Items[3070].Name,
                        Reason = "趁早用技能叠法力，提前进化", Highlight = true };
                    return new Advice { Tips = new[] { tear } };
                }
                EquipmentUpgrades();
                // 两个方向同时存在时没有先后依据。保留明确的任务，不猜泪的进化路线。
                if (toAttack && toPower) {
                    // 耀光有多个可用成装。双向转换只按已有明确的职业路线选，不猜哪种加成更高。
                    if (Pick("升级：耀光")) {
                        if (role == "tank") Offer(6662, 119, "技能接普攻触发咒刃治疗");
                        else if (role == "mage") Offer(3100, 124, "技能后接普攻，触发咒刃治疗");
                        else if (role == "fighter" || role == "marksman") Offer(3078, 102, "技能接普攻触发咒刃治疗");
                    }
                    return tip == null ? new Advice() : new Advice { Tips = new[] { tip } };
                }
                bool onHit = Pick("伤不过三", "双刀流", "虚幻武器", "火上浇油", "灵巧", "踢踏舞", "战争交响乐") ||
                             Has(3124, 3153, 3115, 6672);
                // 同名泪只能提示路线，材料进度仍按精确编号核算。
                if (Has(3070) && canMana && !convertsMana) {
                    if (!toAttack && spellTear) Offer(3003, 115, "额外法力提升法强，叠满进化");
                    else if (attackTear || (toAttack && role == "marksman")) Offer(3004, 115, attackConverted ? "提高法力，叠满进化" : "提高法力与攻击力，叠满进化");
                    if (!toAttack && !spellTear && (tearAP || role == "mage")) Offer(3003, 115, "额外法力提升法强，叠满进化");
                    if (Is("Rell", "Leona", "Nautilus", "Maokai", "Amumu", "Sejuani", "Taric")) Offer(3119, 115, "泪叠满进化后，控人能拿盾");
                    if (Is("Sona", "Soraka", "Lulu", "Janna", "Nami", "Milio")) Offer(2526, 115, "补治疗和护盾强度，进化后持续回血");
                }

                if (Is("Rell", "Taric", "Rakan", "Braum", "Thresh") || role == "tank") Tank();
                else if (Is("Kaisa")) {
                    if (kaisaMage) {
                        if (!toAttack) {
                            Offer(6655, 94, convertsMana ? "装备法力转法强，强化远程W消耗" :
                                (canMana ? "补法强和法力，强化远程W消耗" : "补法强，强化远程W消耗"));
                            if (!speedConverted) Offer(3115, 91, "法强强化W，攻速加快叠电浆");
                        }
                        Mage();
                    }
                    if ((!magic || onHit) && !Pick("纯粹主义者 - 术师", "物理转魔法")) {
                        if (!speedConverted) {
                            Offer(3124, onHit ? 106 : 79, "叠满后额外触发攻击特效，加快叠电浆");
                            Offer(3115, Has(3124) ? 99 : 74, toAttack ? "攻速叠电浆" : "攻速叠电浆，法强也能强化普攻");
                            Offer(6672, 85, "攻速叠电浆，连续普攻补伤害");
                        }
                        Marksman(onHit);
                    }
                }
                else if (Is("Kayle", "Azir", "Gwen", "Diana", "Teemo", "Akali", "Fizz", "Lillia",
                            "Mordekaiser", "Rumble", "Gragas", "Ekko", "Katarina", "Shyvana", "Morgana", "Zilean") ||
                         role == "mage" || (role == "assassin" && hero.Roles.Contains("mage")) ||
                         (magic && Is("Varus", "KogMaw", "Ezreal", "Twitch"))) Mage();
                else if (Is("Pyke", "Jayce") || role == "assassin") Assassin();
                else if (role == "marksman" || Is("Senna", "Yasuo", "Yone", "Nilah", "Tryndamere")) Marksman(onHit);
                else if (role == "fighter") Fighter(onHit);
                else if (role == "support") Support();

                if (toAttack && tip == null) RodFallback();

                return tip == null ? new Advice() : new Advice { Tips = new[] { tip } };
            }

            void Tank() {
                if (Pick("黎明使者的坚决")) Offer(3065, 114, "放大低血量时的持续回复");
                if (Pick("不动如山")) Offer(2502, 108, "余震扛第一波，贴身久战靠回血");
                if (p.HighHealth) Offer(6665, 103, "血量已高，双抗能扛更多伤害");
                if (Pick("吞噬灵魂", "坦克引擎") || Has(3084, 3083))
                    Offer(6665, 100, "已有生命成长，补双抗扛集火");
                if (Is("Rell")) {
                    if (Pick("面包和黄油")) Offer(6665, 96, "补双抗，争取再打一次Q眩晕");
                    if (Pick("面包和果酱", "巨像的勇气")) Offer(3065, 96, "补魔抗，放大进场时的护盾");
                    if (!Pick("回归基本功")) Offer(3050, 77, "开大聚人，贴身减速留人");
                }
                if (p.Level <= 10) Offer(3084, 80, "趁早贴身蓄力，普攻叠生命");
                if (Pick("升级：耀光")) Offer(6662, 119, "技能接普攻触发咒刃治疗");
                Offer(6665, 72, "补双抗，扛住进场集火");
                Offer(2502, 69, "贴身持续回血，撑到下轮技能");
                Offer(3190, 64, "补双抗，开盾护住身边队友");
                Offer(3065, Has(2502) ? 78 : 53, Has(2502) ? "补魔抗，放大无终恨意的回复" : "补魔抗，增加受到的治疗和护盾");
                Offer(3068, 57, "靠近敌人持续灼烧，补护甲");
            }

            void Mage() {
                bool sustained = Is("Brand", "Malzahar", "Swain", "Teemo", "Karthus", "Zyra", "Cassiopeia", "Lillia", "Rumble", "Mordekaiser");
                bool attack = Is("Kayle", "Azir", "Gwen", "Diana", "Katarina") || Has(1043);
                bool mana = hero.CanUseMana(p) || Pick("没法力，没问题");
                if (Pick("升级：耀光")) Offer(3100, 124, "技能后接普攻，触发咒刃治疗");
                if (Pick("老练狙神")) Offer(4628, 101, "远程命中显形，急速方便继续消耗");
                if (p.HighPower && !toAttack) Offer(3089, 97, "已有较高法强，帽子进一步放大");
                if (!toAttack && (Pick("超凡邪恶", "物理转魔法") || Has(3115, 4645, 3157))) Offer(3089, 90, "放大总法强，提高技能伤害");
                if (attack && !speedConverted)
                    Offer(3115, 96, toAttack ? "补攻速，普攻附带额外伤害" : "法强转成普攻伤害，攻速加快输出");
                if (sustained) Offer(6653, 91, "持续命中续上灼烧，补生命值");
                if (mana && !Has(3003, 3040, 3004, 3042, 2503, 3118, 6657))
                    Offer(6655, 80, !Pick("没法力，没问题") ? "补法力，技能命中追加爆发" :
                        toAttack ? "技能命中追加爆发" : "装备法力转法强，技能命中追加爆发");
                Offer(4645, 74, "补法穿，强化低血量目标收割");
                if (!toAttack) Offer(3089, 68, "提高总法强，放大技能伤害");
                Offer(3135, p.Level >= 15 ? 78 : 60, "补百分比法穿，提高魔法伤害");
                Offer(3157, 54, "金身避开集火，等下一轮技能");
                Offer(4628, 49, "补技能急速，远程命中显形");
            }

            void RodFallback() {
                // 满栏没有其他目标时才用已在手的大棒，仍按地图配方和限购组判断。
                if (p.Items.Length != 6 || !p.Items.Contains(1058)) return;
                if (p.Items.Count(id => id == 1058) >= 2) Offer(3089, 1, "两根大棒合成，腾出一格");
                if (tip == null) Offer(3102, 1, "用大棒合成，法术护盾挡技能");
            }

            void Marksman(bool onHit) {
                bool crit = Has(1018, 3032, 3046, 3094, 3508, 6673, 6676) || Pick("珠光护手", "易损");
                bool attacks = !Is("Jhin", "Smolder") && !speedConverted;
                if (Is("Ezreal", "Smolder", "Corki") || Pick("升级：耀光"))
                    Offer(3078, 102, "技能衔接普攻，反复触发咒刃");
                if (attacks && (onHit || Is("Vayne", "KogMaw", "Kalista", "Varus"))) {
                    Offer(3124, Has(3153, 6672) || onHit ? 98 : 91, "叠满后每第三击额外触发攻击特效");
                    Offer(3153, 93, "攻速配合普攻，按当前生命值打伤害");
                }
                if (crit || Pick("大腕") || Is("Yasuo", "Yone")) Offer(3031, 94, "补暴击率，同时提高暴击伤害");
                if (attacks && !Is("Samira", "Nilah", "MissFortune")) Offer(6672, 78, "连续普攻，每第三击追加伤害");
                Offer(6676, 74, "补暴击和穿甲，收掉残血目标");
                Offer(3036, p.Level >= 15 ? 84 : 62, "补百分比穿甲，提高物理伤害");
                Offer(3072, 60, attackConverted ? "普攻吸血续航" : "提高攻击力，普攻吸血续航");
                if (attacks) Offer(3046, 58, "补攻速和暴击，移速方便走位");
                Offer(6673, 55, "低血量触发护盾，争取继续输出");
            }

            void Fighter(bool onHit) {
                if (Pick("升级：耀光") || Is("Jax", "Camille", "Nasus", "Irelia", "Trundle"))
                    Offer(3078, 101, "技能接普攻，反复触发咒刃");
                if (!speedConverted && (onHit || Is("MasterYi", "Belveth", "Viego", "Irelia", "Warwick")))
                    Offer(3153, 109, "攻速配合吸血，普攻持续压低血线");
                Offer(6610, 80, "切换目标打出首击暴击和治疗");
                Offer(3071, 75, "多段物理伤害叠削甲，补生命值");
                Offer(3053, Has(3071, 6610, 3084) ? 78 : 65, "额外生命撑起低血量护盾");
                Offer(6333, 69, "延后部分承伤，参与击杀回血");
                Offer(3161, 59, "补基础技能急速，缩短输出间隔");
                Offer(3065, 50, "补魔抗，提升受到的治疗和护盾");
            }

            void Assassin() {
                Offer(3142, 81, "补穿甲，开加速切入后排");
                Offer(6692, 75, "连续命中拿盾，方便近身换血");
                Offer(6694, 69, "补百分比穿甲，提高技能伤害");
                if (!Pick("回归基本功")) Offer(6696, 66, "参与击杀，加快大招周转");
                Offer(3814, 60, "法术护盾挡技能，方便进场");
                Offer(6333, 52, "延后部分承伤，参与击杀回血");
            }

            void Support() {
                if (Pick("急救用具", "全心为你", "风语者的祝福")) Offer(3107, 102, "范围治疗，团战同时照顾多名队友");
                Offer(6617, 81, "让治疗或护盾覆盖更多队友");
                Offer(3107, 75, "预判团战位置，范围治疗队友");
                Offer(3504, 71, "治疗或护盾为队友补攻速和特效");
                Offer(3190, 64, "群体护盾，帮队友挡住第一波爆发");
                Offer(6616, 58, "治疗或护盾为队友补法强");
                Offer(2065, 51, "群体加速，帮助队友拉开距离");
            }
        }
    }
}
