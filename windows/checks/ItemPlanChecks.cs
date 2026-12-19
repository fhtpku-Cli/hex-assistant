using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    public static class ItemPlanChecks {
        static Snapshot Shop(string hero, params string[] picks) {
            return new Snapshot { Ready = true, Phase = Phase.Shop, Chosen = picks,
                Current = new Frame { Phase = Phase.Shop, Anchors = new[] { new Rectangle(1, 1, 150, 100) } },
                Player = new Player { Champion = hero, Level = 9, Gold = 400, ExpectedPicks = picks.Length } };
        }

        static void Check(bool ok, string detail) {
            if (!ok) throw new InvalidOperationException("出装检查失败：" + detail);
        }

        static string Next(Snapshot s, params int[] items) {
            s.Player.Items = items;
            Advice a = ItemPlan.Shop(s);
            Check(a.Refresh == "" && a.Tips.Length <= 1, "只出单条");
            if (a.Tips.Length == 0) return "";
            Tip t = a.Tips.Single();
            Check(t.Highlight && t.Reason.Length > 0 && t.Reason.Length <= 21, t.Title + "短理由");
            Check(t.Title == "女神之泪" ? t.Label == "提前买" : t.Label == "下一件成装" &&
                  GameData.Items.Values.Any(i => i.Finished && i.KiwiRecipe && i.Name == t.Title), t.Title + "不是成装");
            Check(!items.Any(id => GameData.Items[id].Name == t.Title), "重复装备");
            return t.Title;
        }

        static void CheckConversionPlans(HeroInfo[] heroes) {
            // 同一批输入覆盖五种转换、当前法强、泪变体、在途材料、已合成装备和满格。
            var bags = new[]{new int[0],new[]{3070},new[]{3070,3802},new[]{323070},new[]{3115},new[]{3124},
                new[]{3157},new[]{4645},new[]{1058,1058},new[]{3070,3115,3124},new[]{3070,3004},
                new[]{1058,1058,3157,3115,4645,3116}};
            foreach (string conversion in new[]{"魔法转物理","物理转魔法","大腕","纯粹主义者 - 术师","嗡嗡怪兽"}) {
                int shown = 0, total = 0, full = 0;
                foreach (var hero in heroes) foreach (bool high in new[]{true,false}) foreach (var bag in bags) {
                    var s = Shop(hero.Alias,conversion);
                    s.Player.HighPower = high;
                    string name = Next(s,bag);
                    total++;
                    if (name == "") continue;
                    shown++;
                    if (bag.Length == 6) full++;
                    var t = ItemPlan.Shop(s).Tips.Single();
                    string why = t.Reason;
                    bool wrong = conversion == "魔法转物理" ?
                        (why.Contains("法强") && !why.Contains("转为攻击力") && !why.Contains("转攻击力") && !why.Contains("队友")) :
                        conversion == "大腕" || conversion == "纯粹主义者 - 术师" ?
                        (why.Contains("攻速") && !why.Contains("队友")) :
                        (why.Contains("攻击力") && !why.Contains("转为法强") && !why.Contains("转法强"));
                    Check(!wrong,hero.Alias+" "+conversion+" "+name+" "+why);
                }
                Console.WriteLine("{0} 商店对照={1} 有建议={2} 其中满格={3} 静默={4}",conversion,total,shown,full,total-shown);
            }
        }

        internal static int AllFinished() {
            var heroes = GameData.Heroes.Values.Distinct().ToArray();
            var items = GameData.Items.Values.Where(i => i.Finished).ToArray();
            int shown = 0;
            Check(heroes.Length > 0 && items.Length > 0, "缺少测试目录");
            foreach (var hero in heroes) {
                var s = Shop(hero.Alias);
                foreach (var item in items) {
                    try { if (Next(s, item.Id).Length > 0) shown++; }
                    catch (InvalidOperationException ex) {
                        throw new InvalidOperationException(hero.Alias + " / " + item.Id + " / " + ex.Message, ex);
                    }
                }
            }
            Console.WriteLine("成装判重 英雄={0} 物品={1} 有建议={2} 静默={3}",heroes.Length,items.Length,shown,heroes.Length*items.Length-shown);
            Check(shown > 0, "全部静默");
            CheckConversionPlans(heroes);
            FullBags(heroes.OrderBy(h=>h.Alias, StringComparer.Ordinal).ToArray());
            return 0;
        }

        static bool HasPart(ItemInfo item, int id) {
            return item.From.Any(part => part == id || (item.Id == 3157 && part == 2420 && id == 2421) ||
                HasPart(GameData.Items[part], id));
        }

        // 有放回抽样刻意包含重复件及本来就冲突的背包，只检验建议没有新增冲突。
        static void FullBags(HeroInfo[] heroes) {
            var rng = new Random(7356);
            var pool = GameData.Items.Values.Where(i=>i.KiwiRecipe || i.UsedArmguard).OrderBy(i=>i.Id).ToArray();
            var augments = GameData.Augments.Values.OrderBy(i=>i.Id).ToArray();
            int shown = 0;
            for (int i = 0; i < 20000; i++) {
                var bag = Enumerable.Range(0, 6).Select(k=>pool[rng.Next(pool.Length)].Id).ToArray();
                string pick = augments[rng.Next(augments.Length)].Name;
                var s = Shop(heroes[i % heroes.Length].Alias, pick);
                s.Player.Level = rng.Next(3,19);
                string name = Next(s, bag);
                if (name.Length == 0) continue;
                var item = pool.Single(t=>t.KiwiRecipe && t.Finished && t.Name == name);
                Check(bag.Any(id=>HasPart(item,id)), "满栏没有可用材料 " + name);
                var left = bag.ToList();
                foreach (int part in item.From) left.Remove(part);
                foreach (int id in left.Intersect(item.Conflicts)) {
                    bool quest = pick == "艾卡西亚的陷落" &&
                        ((id == 3068 && item.Id == 6664) || (id == 6664 && item.Id == 3068));
                    var required = new[] { 3074, 3748, 6698 };
                    bool hydra = pick == "终极九头蛇" && required.Contains(item.Id) && required.Contains(id) &&
                        item.Id != id && !bag.Contains(226668) && !bag.Contains(6631);
                    Check(quest || hydra, "满栏装备互斥 " + name + " " + id);
                }
                shown++;
            }
            Check(shown > 0 && shown < 20000, "满栏未覆盖建议与静默两种结果");
            Console.WriteLine("满栏抽测=20000 建议={0} 静默={1} 抽样物品数={2}", shown, 20000-shown, pool.Length);
        }

        static void MapRecipes() {
            foreach (int id in new[] { 3070, 3003, 3004, 3119, 2526, 3050, 3190, 3107, 6617, 3504, 6616, 2065 })
                Check(GameData.Items[id].KiwiRecipe && !GameData.Items[id+320000].KiwiRecipe, "同名配方不能跨地图 " + id);
            var ezreal = Shop("伊泽瑞尔");
            Check(Next(ezreal, 3070, 3133, 1036) == "魔宗" && ItemPlan.Shop(ezreal).Tips[0].Reason.StartsWith("材料已齐"),
                "只认本图配方中的女神之泪");
            Check(Next(ezreal, 323070, 3133, 1036) == "魔宗" && !ItemPlan.Shop(ezreal).Tips[0].Reason.StartsWith("材料已齐"),
                "同名异图泪不抵魔宗材料");
            var lux = Shop("拉克丝");
            Check(!GameData.Items[2421].KiwiRecipe && GameData.Items[2421].UsedArmguard, "碎裂形态只抵材料");
            foreach (int arm in new[] { 2420, 2421 }) {
                Check(Next(lux, 6655, 3089, 4645, 3135, 3020, arm) == "中娅沙漏" &&
                    !ItemPlan.Shop(lux).Tips[0].Reason.StartsWith("材料已齐"), "满栏护臂可腾位，仍缺大棒");
                Check(Next(lux, 6655, 3089, 4645, 3135, 1058, arm) == "中娅沙漏" &&
                    ItemPlan.Shop(lux).Tips[0].Reason.StartsWith("材料已齐") && lux.Player.Items[5] == arm,
                    "已用和未用护臂都能抵扣一次，背包不变");
            }
            Check(Next(lux, 6655, 3089, 4645, 3135, 3020, 773191) == "", "同名其他配方的护臂不抵扣");
            foreach (string hero in new[] { "娑娜", "索拉卡" }) {
                var help = Shop(hero, "急救用具");
                Check(Next(help, 3067, 1028, 3114) == "救赎" && !ItemPlan.Shop(help).Tips[0].Reason.StartsWith("材料已齐"),
                    "燃烧宝石、红水晶和禁忌雕像不够合成救赎");
                Check(Next(help, 3108, 3114) == "救赎" && ItemPlan.Shop(help).Tips[0].Reason.StartsWith("材料已齐"),
                    "恶魔法典和禁忌雕像已经配齐");
                Check(Next(help, 3067, 4642) == "月石再生器" && ItemPlan.Shop(help).Tips[0].Reason.StartsWith("材料已齐"),
                    "月石再生器不再要求额外红水晶");
                Check(Next(help, 3084, 6665, 3083, 3047, 3065, 1028) == "月石再生器",
                    "满栏时红水晶可用于月石，不能为救赎腾格");
                Check(Next(help, 323107, 3108, 3114) != "救赎", "现有异图同名装备仍判重");
            }
        }

        static void ModeLimits() {
            var lux = Shop("拉克丝");
            lux.Player.Level = 15;
            Check(!GameData.Items[773070].KiwiRecipe && !GameData.Items[223084].KiwiRecipe,
                "同一地图其他玩法的泪和心之钢不可作为候选");
            Check(Next(lux, 8010, 3089, 4645, 6655) != "虚空之杖", "放血者的诅咒已占法穿组");
            Check(Next(lux, 8020, 3089, 4645, 6655) == "虚空之杖", "深渊面具未占法穿组");
            Check(Next(lux, 4630, 3089, 4645, 6655) == "虚空之杖", "合成会用掉枯萎珠宝");
            Check(Next(lux, 4630, 4630, 3089, 4645, 6655) != "虚空之杖", "每次合成只能抵扣一颗枯萎珠宝");
            foreach (int shield in new[] { 3155, 3156, 2525, 3053, 6673 })
                Check(Next(lux, 3070, shield) != "大天使之杖", "大天使与救主灵刃同组 " + shield);
            var ryze = Shop("瑞兹");
            ryze.Player.Level = 4;
            Check(Next(ryze, 3155) != "女神之泪", "不能为已冲突的成装提前买泪");
            foreach (bool chapter in new[]{true,false}) {
                var bag=chapter ? new[]{3802} : new int[0];
                foreach (string alias in new[]{"Ezreal","Jayce","Smolder"}) {
                    var early=Shop(alias);
                    early.Player.Level=5;
                    early.Player.HighPower=!chapter;
                    bool spell=alias=="Ezreal";
                    Check(Next(early,bag)=="女神之泪",alias+" 法强或章节仍能叠泪");
                    Check(Next(early,bag.Concat(new[]{3070}).ToArray())==(spell ? "大天使之杖" : "魔宗"),alias+" 泪系路线");
                    Check((Next(early,bag.Concat(new[]{3155}).ToArray())=="女神之泪")==!spell,alias+" 提前检查实际成装互斥");
                }
            }
            foreach (string hero in new[]{"Ezreal","Jayce","Smolder","Ryze","Anivia","Cassiopeia","Kassadin"}) {
                var early = Shop(hero);
                early.Player.Level = 6;
                early.Player.Gold = 1200;
                Check(Next(early,1028)=="女神之泪",hero+" 散件对照");
                foreach (var item in GameData.Items.Values.Where(i=>i.KiwiLegendary))
                    Check(Next(early,item.Id)!="女神之泪",hero+" 已有传说 "+item.Name);
            }
            Console.WriteLine("提前叠泪：七位英雄核对传说装备与散件");
            Check(Next(Shop("伊泽瑞尔"), 3057) == "三相之力", "耀光可合成同组咒刃");
            Check(Next(Shop("盖伦"), 3040, 6610, 3071) != "斯特拉克的挑战护手", "进化后仍占救主灵刃组");
            foreach (var item in GameData.Items.Values)
                foreach (int other in item.Conflicts)
                    Check(other != item.Id && GameData.Items[other].Conflicts.Contains(item.Id), "互斥关系必须双向");
        }

        static void ConversionRoutes() {
            foreach (var hero in new[]{"Kaisa","Ezreal","Varus","KogMaw","Jayce","Ashe"}) {
                var attack = Shop(hero,"魔法转物理");
                attack.Player.HighPower = true;
                Check(Next(attack,3070,3802) == "魔宗",hero+" 法强转走后不能被章节带回大天使");
                Check(Next(Shop(hero,"物理转魔法"),3070,3802) == "大天使之杖",hero+" 额外攻击力转法强后泪路线");
            }
            foreach (var hero in new[]{"Kaisa","Varus","KogMaw","Ezreal","Twitch","Lux","Jinx"}) {
                var full = Shop(hero,"魔法转物理");
                Check(Next(full,1058,1058,3157,3115,4645,3116) == "灭世者的死亡之帽" &&
                    ItemPlan.Shop(full).Tips.Single().Reason.Contains("腾出一格"),hero+" 满栏大棒可合并");
                Check(Next(full,1058,3157,3115,4645,3116,3089) == "女妖面纱",hero+" 只剩一根大棒不能重复推帽子");
                Check(Next(full,1058,1058) != "灭世者的死亡之帽",hero+" 未满栏不为腾格买帽子");
            }
            var quest = Shop("Lux","魔法转物理","沃格勒特的巫师帽");
            Check(Next(quest,3157) == "灭世者的死亡之帽" && !ItemPlan.Shop(quest).Tips[0].Reason.Contains("放大法强"),
                "保留巫师帽任务，不能把转走的法强计为收益");
            Check(Next(Shop("Lux","魔法转物理","升级：中娅")) == "中娅沙漏","转化后仍能使用凝滞");
            foreach (var hero in new[]{"Kaisa","Jinx"}) {
                Check(Next(Shop(hero,"大腕"),3124) == "无尽之刃",hero+" 攻速已转为暴伤");
                Check(Next(Shop(hero,"大腕","升级：收集者"),3124) == "收集者",hero+" 保留独立装备升级");
            }
            var mixed = Shop("Kaisa","魔法转物理","没法力，没问题");
            Check(Next(mixed,3070,3802) != "" && !ItemPlan.Shop(mixed).Tips[0].Reason.Contains("法强"),
                "保留独立收益，不推断装备法力的连续转化");
            Check(Next(Shop("Kaisa","魔法转物理","物理转魔法"),3070,3802) == "", "双向转换不猜泪路线");
            foreach (var id in new[]{3031,6676,3157,6333,6610,4646,124011,3074,3068,3078}) {
                string name = GameData.Items[id].Name;
                string upgrade = id == 3068 ? "献祭" : id == 3078 ? "耀光" : id == 3157 ? "中娅" : name;
                var dual = Shop("Jinx","魔法转物理","物理转魔法","升级：" + upgrade);
                Check(Next(dual) == name && Next(dual,id) == "", "双转换保留独立升级并排除已购 " + upgrade);
            }
            Check(Next(Shop("Lux","魔法转物理","物理转魔法","升级：中娅"),228002) == "",
                "已有任务奖励不重复追中娅");
            Check(Next(Shop("Zed","物理转魔法")) == "幽梦之灵", "攻击力转化不取消物理伤害的穿甲收益");
        }

        public static void Run() {
            ConversionRoutes();
            ModeLimits();
            MapRecipes();
            var s = Shop("芮尔");
            Check(Next(s) == "心之钢", "前期叠血");
            s.Player.HighHealth = true;
            Check(Next(s) == "千变者贾修", "同一背包已有高生命优先补双抗");
            s.Player.HighHealth = false;
            var quest = Shop("Rell", "钢化你心");
            quest.Player.HighHealth = true;
            Check(Next(quest) == "心之钢", "高生命不证明任务已经完成");
            var hybrid = Shop("Kaisa");
            hybrid.Player.HighPower = true;
            Check(Next(hybrid,3070) == "大天使之杖", "高法强且持泪的卡莎优先法强路线");
            Check(Next(hybrid,3124) == "纳什之牙", "已有鬼索的混伤路线仍能补攻击特效");
            var mage = Shop("Lux");
            Check(Next(mage) != "灭世者的死亡之帽", "低法强不提前放大");
            mage.Player.HighPower = true;
            Check(Next(mage) == "灭世者的死亡之帽" && Next(mage, 3089) != "灭世者的死亡之帽", "高法强放大、排除重复");
            s.Player.Level = 16;
            Check(Next(s) != "心之钢", "后期缩短叠层窗口");
            s.Current.Phase = Phase.Quiet;
            Check(Next(s) == "", "商店消失");
            s.Current.Phase = Phase.Shop;
            s.Current.Anchors[0] = Rectangle.Empty;
            Check(Next(s) == "", "缺商店锚点");
            s = Shop("芮尔");
            s.Ready = false;
            Check(Next(s) == "", "不稳定");
            s.Ready = true;
            s.Player.ExpectedPicks = 1;
            Check(Next(s) == "" && Next(Shop("芮尔", "不明强化")) == "", "已选缺失或未知");
            Check(Next(Shop("不明英雄")) == "" && Next(Shop("芮尔"), 999999) == "", "英雄或装备未知");

            Check(Next(Shop("Rell", "坦克引擎")) == "千变者贾修", "生命配双抗");
            Check(Next(Shop("镕铁少女", "黎明使者的坚决")) == "振奋盔甲", "放大回复");
            Check(Next(Shop("芮尔", "升级：献祭"), 6664) != "日炎圣盾", "献祭互斥");
            Check(Next(Shop("芮尔", "艾卡西亚的陷落"), 3068) == "璀璨回响", "任务允许补第二件献祭装备");
            Check(Next(Shop("芮尔", "艾卡西亚的陷落"), 6664) == "日炎圣盾", "逆序补齐任务");
            Check(Next(Shop("芮尔", "艾卡西亚的陷落"), 223069) != "日炎圣盾", "任务完成不重买");
            Check(Next(Shop("卡莎", "双刀流")) == "鬼索的狂暴之刃", "普攻路线");
            Check(Next(Shop("卡莎", "老练狙神")) == "视界专注", "远程消耗");
            Check(Next(Shop("Kaisa"), 3802) == "卢登的回声", "章节引导法术路线");
            Check(Next(Shop("虚空之女"), 3124) == "纳什之牙", "攻速与攻击特效");
            Check(Next(Shop("卡莎", "物理转魔法"), 323070) == "大天使之杖", "泪配转法强");
            Check(Next(Shop("卡莎", "纯粹主义者 - 术师", "双刀流"), 6655) != "纳什之牙", "攻速转急速");
            Check(Next(Shop("卡莎", "纯粹主义者 - 术师"), 3070) == "大天使之杖" &&
                  Next(Shop("卡莎", "老练狙神"), 323070) == "大天使之杖", "泪的合成方向跟随卡莎法术路线");
            var converted = Shop("卡莎", "没法力，没问题");
            Check(Next(converted, 323070) != "魔宗", "装备法力转法强时不靠泪补攻击力");
            foreach (string name in new[] { "卡莎", "拉克丝" }) {
                converted = Shop(name, "没法力，没问题");
                Check(Next(converted) == "卢登的回声" && ItemPlan.Shop(converted).Tips[0].Reason.Contains("法力转法强"),
                    "装备法力转法强时不声称补法力");
            }
            // 资源类型不是法力时，不提前叠泪，持泪或法力装也不再用补法力/转法力作理由。
            var noMana = Shop("拉克丝");
            noMana.Player.Resource = ResourceKind.Other;
            Check(Next(noMana) != "卢登的回声" && !ItemPlan.Shop(noMana).Tips[0].Reason.Contains("法力"), "非法力资源不补法力");
            Check(Next(noMana, 3070) != "大天使之杖" && !ItemPlan.Shop(noMana).Tips[0].Reason.Contains("法力"), "非法力资源持泪不转法力");
            var noManaTear = Shop("凯南");
            Check(Next(noManaTear, 3070) != "大天使之杖" && !ItemPlan.Shop(noManaTear).Tips[0].Reason.Contains("法力"), "非蓝条英雄持泪不转法力");
            var noManaEarly = Shop("伊泽瑞尔");
            noManaEarly.Player.Level = 4;
            noManaEarly.Player.Resource = ResourceKind.Other;
            Check(Next(noManaEarly) != "女神之泪", "非法力资源不提前叠泪");
            var noManaKaisa = Shop("卡莎");
            noManaKaisa.Player.Resource = ResourceKind.Other;
            Check(Next(noManaKaisa, 3070) != "魔宗" && !ItemPlan.Shop(noManaKaisa).Tips[0].Reason.Contains("法力"), "非法力资源卡莎持泪不转攻击力");
            Check(Next(noManaKaisa, 3802) == "卢登的回声" && !ItemPlan.Shop(noManaKaisa).Tips[0].Reason.Contains("法力"), "非法力资源卡莎仍可用不加法力的法强理由");
            // 蓝条英雄在本人资源字段缺失时仍按版本资料评估。
            var hasMana = Shop("拉克丝");
            hasMana.Player.Resource = ResourceKind.Mana;
            Check(Next(hasMana) == "卢登的回声" && ItemPlan.Shop(hasMana).Tips[0].Reason.Contains("补法力"), "蓝条英雄仍补法力");
            Check(Next(Shop("拉克丝"), 3070) == "大天使之杖", "资源缺失按英雄资料保持原有建议");
            // “没法力，没问题”的装备法力转法强路线对非蓝条英雄同样有效。
            var convertedNoMana = Shop("凯南", "没法力，没问题");
            Check(Next(convertedNoMana) == "卢登的回声" && ItemPlan.Shop(convertedNoMana).Tips[0].Reason.Contains("法力转法强"), "非法力英雄也能把装备法力转成法强");
            var convertedOther = Shop("拉克丝", "没法力，没问题");
            convertedOther.Player.Resource = ResourceKind.Other;
            Check(Next(convertedOther) == "卢登的回声" && ItemPlan.Shop(convertedOther).Tips[0].Reason.Contains("法力转法强"), "非法力资源仍可走装备法力转法强");
            Check(Next(Shop("娑娜", "升级：花晓之剑"), 3114, 1052, 3067) == "花晓之剑", "花晓用本图配方");
            Check(Next(Shop("娑娜", "升级：花晓之剑"), 4011) != "花晓之剑", "花晓同名判重");
            Check(Next(Shop("盖伦", "升级：贪欲九头蛇"), 3077) == "贪欲九头蛇", "顺劈升级联动");
            Check(Next(Shop("盖伦", "升级：贪欲九头蛇"), 3748) != "贪欲九头蛇", "仅升级不豁免顺劈组");
            Check(Next(Shop("艾希", "钢化你心")) == "心之钢", "持有任务不再按坦克职业过滤");
            var startQuest = Shop("瑞兹", "沃格勒特的巫师帽");
            startQuest.Player.Level = 4;
            Check(Next(startQuest, 1058, 1058) == "灭世者的死亡之帽", "开局叠泪不能覆盖任务成装");
            Check(Next(Shop("金克丝", "升级：无尽之刃")) == "无尽之刃", "升级联动");
            Check(Next(Shop("金克丝"), 3033, 6676, 6672, 3031, 3072) != "多米尼克领主的致意", "穿甲互斥");
            Check(Next(Shop("拉克丝"), 3137, 3089, 4645, 6655) != "虚空之杖", "法穿互斥");
            Check(Next(Shop("盖伦"), 3156, 6610, 3071) != "斯特拉克的挑战护手", "护盾互斥");
            Check(Next(Shop("伊泽瑞尔"), 3508) != "三相之力", "咒刃互斥");
            Check(Next(Shop("芮尔"), 6665, 3084, 3065, 2502, 3111, 3075) == "", "满格无组件");
            Check(Next(Shop("芮尔"), 6665, 3084, 3065, 2502, 3111, 6660) == "日炎圣盾", "满格可合成");
            Check(Next(Shop("芮尔"), 6665, 3084, 3065, 2502, 3111, 1006) == "", "满格有无关组件");
            Check(Next(Shop("拉克丝"), 6655, 3089, 4645, 3135, 3020, 1029) == "中娅沙漏", "满格经护臂合成中娅");
            Check(Next(Shop("芮尔"), 323050, 3084, 6665, 2502, 3111, 3067) != "基克的聚合", "模式装备不重买");
            Check(Next(Shop("Annie"), 226655) == Next(Shop("Annie"), 6655), "同名变体不重复推荐");
            Check(Next(Shop("凯尔"), 773115) == Next(Shop("凯尔"), 3115), "77 段同名变体不重复推荐");
            Check(Next(Shop("金克丝"), 667666) == Next(Shop("金克丝"), 6676), "收集者变体不重复推荐");
            Check(Next(Shop("盖伦"), 223084) == Next(Shop("盖伦"), 3084), "22 段心之钢变体不重复推荐");
            var stacking = Shop("芮尔", "吞噬灵魂");
            Check(Next(stacking, 1011, 3801) == "千变者贾修", "一条腰带不能占两格");
            Check(Next(stacking, 1011, 3801, 1011) == "心之钢" &&
                ItemPlan.Shop(stacking).Tips[0].Reason.StartsWith("材料已齐"), "早期完整配方与部分配方的取舍");
            Check(Next(stacking, 1028, 1031, 3047, 3067, 3083, 3084) == "无终恨意", "满栏下优先利用完整配方");
            Check(Next(stacking, 2502, 3047, 3083, 3084) != "无终恨意", "成装到手后重算");
            stacking.Player.Level = 14;
            stacking.Player.HighHealth = true;
            Check(Next(stacking, 3084, 3047, 3083, 3067, 1031, 1028) == "无终恨意", "满栏三件齐，合成可释放两格");
            Check(Next(stacking, 3084, 3047, 3083, 3067, 1031, 1029) == "千变者贾修", "缺红水晶不算材料齐全");
            Check(Next(stacking, 3084, 3047, 3083, 2502) == "千变者贾修", "合成后继续补双抗");
            var late = Shop("芮尔");
            late.Player.Level = 12;
            Check(Next(late, 6660) == "基克的聚合" && Next(late, 6660, 1031) == "日炎圣盾", "按已买组件调整优先级");

            s = Shop("伊泽瑞尔");
            s.Player.Level = 4;
            Check(Next(s) == "女神之泪", "早叠泪");
            s.Player.Gold = 399;
            Check(Next(s) != "女神之泪", "不够买泪");
            s.Player.Gold = 400;
            Check(Next(s, 323070) == "魔宗" && Next(s, 3070) == "魔宗", "同系列泪识别构筑方向");
            Check(Next(s, 323042) == "三相之力", "魔切不再叠泪");
            Check(Next(Shop("瑞兹"), 323070) == "大天使之杖", "法术泪路线");
            Check(Next(Shop("芮尔"), 323070) == "凛冬之临", "控制泪路线");
            Check(Next(Shop("娑娜"), 323070) == "耳语头环", "辅助泪路线");
            foreach (string name in new[] { "金克丝", "盖伦", "劫", "拉克丝", "娑娜", "芮尔" })
                Check(Next(Shop(name)) != "", "职业覆盖 " + name);
        }
    }
}