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
                  GameData.Items.Values.Any(i => i.Finished && i.Name == t.Title), t.Title + "不是成装");
            Check(!items.Any(id => GameData.Items[id].Name == t.Title), "重复装备");
            return t.Title;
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
            return 0;
        }

        public static void Run() {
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
            Check(Next(s, 323070) == "魔宗" && Next(s, 3070) == "魔宗", "两种泪配方");
            Check(Next(s, 323042) == "三相之力", "魔切不再叠泪");
            Check(Next(Shop("瑞兹"), 323070) == "大天使之杖", "法术泪路线");
            Check(Next(Shop("芮尔"), 323070) == "凛冬之临", "控制泪路线");
            Check(Next(Shop("娑娜"), 323070) == "耳语头环", "辅助泪路线");
            foreach (string name in new[] { "金克丝", "盖伦", "劫", "拉克丝", "娑娜", "芮尔" })
                Check(Next(Shop(name)) != "", "职业覆盖 " + name);
        }
    }
}