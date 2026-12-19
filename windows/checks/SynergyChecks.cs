using System;

namespace HexAssistant {
    public static class SynergyChecks {
        static Snapshot State(string alias, int level = 6) {
            return new Snapshot { Ready = true, Player = new Player { Champion = alias, Level = level } };
        }

        static Rating Get(Snapshot s, string name) {
            var r = Synergy.Rate(s, name);
            if (r == null || r.Value > 100 || r.Floor < 0 || r.Floor > r.Value ||
                String.IsNullOrWhiteSpace(r.Reason) || r.Reason.Length > 17)
                throw new Exception("强化评分或理由异常：" + name);
            return r;
        }

        static void Better(string name, Snapshot strong, Snapshot weak) {
            if (Get(strong, name).Value <= Get(weak, name).Value)
                throw new Exception("未区分构筑条件：" + name);
        }

        static void Mechanisms() {
            var mage = State("Lux");
            mage.Player.HasSnowball = true;
            var held = State("Lux");
            held.Player.HasSnowball = true;
            held.Chosen = new[] { "神圣雪球" };
            Better("冰雪爆裂", held, mage);
            held.Chosen = new[] { "冰雪爆裂" };
            Better("神圣雪球", held, mage);
            held.Chosen = new[] { "史上最大雪球" };
            Better("下雪天", held, mage);
            Better("弹球", held, mage);
            held.Player.HasSnowball = false;
            if (Synergy.Rate(held,"弹球") != null || Synergy.Rate(held,"冰雪爆裂") != null ||
                Get(held,"下雪天").Value != Get(mage,"下雪天").Value)
                throw new Exception("不能凭历史强化假定雪球仍在");
            var tank = State("Rell");
            var risk = State("Rell");
            foreach (string cost in new[] { "扇巴掌", "坦克引擎", "缩小引擎", "王冠之重" }) {
                risk.Chosen = new[] { cost, "小丑学院" };
                Better("鲨鱼诱饵", tank, risk);
                Better("俯冲轰炸", tank, risk);
            }
            risk.Chosen = new[] { "小丑学院" };
            Better("俯冲轰炸", risk, tank);
            Better("鲨鱼诱饵", risk, tank);
            held.Chosen = new[] { "终极唤醒" };
            Better("杀戮时间到了", held, mage);
            Better("回归基本功", mage, held);
            Better("精怪魔法", mage, State("Soraka"));
            held.Chosen = new[] { "厄运" };
            Better("回归基本功", mage, held);
            held.Chosen = new[] { "力量" };
            if (Get(mage,"回归基本功").Value != Get(held,"回归基本功").Value) throw new Exception("W不应被当作R");
            held.Chosen = new[] { "回归基本功" };
            Better("杀戮时间到了", mage, held);
            Better("精怪魔法", mage, held);
        }

        static void ManaItems() {
            var s = State("Lux");
            foreach (int item in new[]{1004,6032,220000}) {
                s.Player.Items=new[]{item};
                if (GameData.Items[item].GrantsMana || Get(s,"没法力，没问题").Value >= 70)
                    throw new Exception("回复和随机属性不能当作固定法力");
            }
            foreach (int item in new[]{3070,323070,3110,323110,6655}) {
                s.Player.Items=new[]{item};
                if (!GameData.Items[item].GrantsMana || Get(s,"没法力，没问题").Value < 70)
                    throw new Exception("漏掉固定法力属性");
            }
            s.Chosen=new[]{"没法力，没问题"};
            if (Get(s,"由心及物").Value>=70) throw new Exception("转成法强后重复计算装备法力");
            s.Player.Resource=ResourceKind.Mana; s.Player.HighMana=true;
            if (Get(s,"由心及物").Value<70) throw new Exception("忽略已知的实际法力上限");
            s.Chosen=new[]{"溢流"};
            var ordinary = State("Lux"); ordinary.Player.Resource=ResourceKind.Mana; ordinary.Player.HighMana=true;
            Better("蓝色屏障",s,ordinary);
            s = State("Kennen"); s.Player.Items=new[]{3802};
            Better("没法力，没问题",s,State("Kennen"));
            s.Chosen=new[]{"蓝色屏障"};
            if (Get(s,"强力护盾").Value != Get(State("Kennen"),"强力护盾").Value)
                throw new Exception("不能用无法触发的蓝色屏障证明有护盾");
        }

        static void EquipmentQuests() {
            // 任务装按不同名成装件数递进：散件不算，同名重复只算一件。
            var lux = State("Lux");
            var hat = State("Lux"); hat.Player.Items = new[] { 3089 };
            var zhonya = State("Lux"); zhonya.Player.Items = new[] { 3157 };
            var component = State("Lux"); component.Player.Items = new[] { 1058 };
            var both = State("Lux"); both.Player.Items = new[] { 3089, 3157 };
            var duplicate = State("Lux"); duplicate.Player.Items = new[] { 3157, 223157 };
            Better("沃格勒特的巫师帽", hat, lux);
            Better("沃格勒特的巫师帽", zhonya, lux);
            Better("沃格勒特的巫师帽", both, hat);
            Better("沃格勒特的巫师帽", both, zhonya);
            if (Get(component, "沃格勒特的巫师帽").Value != Get(lux, "沃格勒特的巫师帽").Value ||
                Get(duplicate, "沃格勒特的巫师帽").Value != Get(zhonya, "沃格勒特的巫师帽").Value)
                throw new Exception("巫师帽任务不能把散件或同名装备计件");
            if (!Get(hat, "沃格勒特的巫师帽").Reason.Contains("中娅沙漏") ||
                !Get(zhonya, "沃格勒特的巫师帽").Reason.Contains("灭世者的死亡之帽"))
                throw new Exception("巫师帽任务理由应指出缺少的装备");

            var rell = State("Rell");
            var sunfire = State("Rell"); sunfire.Player.Items = new[] { 3068 };
            var echo = State("Rell"); echo.Player.Items = new[] { 6664 };
            var slag = State("Rell"); slag.Player.Items = new[] { 6660 };
            var sacrifice = State("Rell"); sacrifice.Player.Items = new[] { 3068, 6664 };
            var sameSunfire = State("Rell"); sameSunfire.Player.Items = new[] { 3068, 223068 };
            Better("艾卡西亚的陷落", sunfire, rell);
            Better("艾卡西亚的陷落", echo, rell);
            Better("艾卡西亚的陷落", sacrifice, sunfire);
            Better("艾卡西亚的陷落", sacrifice, echo);
            if (Get(slag, "艾卡西亚的陷落").Value != Get(rell, "艾卡西亚的陷落").Value ||
                Get(sameSunfire, "艾卡西亚的陷落").Value != Get(sunfire, "艾卡西亚的陷落").Value)
                throw new Exception("献祭任务不能把散件或同名装备计件");
            if (!Get(sunfire, "艾卡西亚的陷落").Reason.Contains("璀璨回响") ||
                !Get(echo, "艾卡西亚的陷落").Reason.Contains("日炎圣盾"))
                throw new Exception("献祭任务理由应指出缺少的装备");

            int[] hydras = { 3074, 6698, 3748 };
            string[] hydraNames = { "贪欲九头蛇", "亵渎九头蛇", "巨型九头蛇" };
            var bare = State("Jinx");
            Rating zero = Get(bare, "终极九头蛇");
            for (int i = 0; i < hydras.Length; i++) {
                var one = State("Jinx"); one.Player.Items = new[] { hydras[i] };
                Rating single = Get(one, "终极九头蛇");
                if (single.Value <= zero.Value) throw new Exception("终极九头蛇一件应比没有成装更有利");
                for (int j = 0; j < hydraNames.Length; j++)
                    if (j != i && !single.Reason.Contains(hydraNames[j]))
                        throw new Exception("终极九头蛇一件应指出缺少的两件装备");
                var pair = State("Jinx"); pair.Player.Items = new[] { hydras[i], hydras[(i + 1) % 3] };
                Rating two = Get(pair, "终极九头蛇");
                if (two.Value <= single.Value) throw new Exception("终极九头蛇两件应比一件更有利");
                if (!two.Reason.Contains(hydraNames[(i + 2) % 3])) throw new Exception("终极九头蛇两件应指出缺少的装备");
                var full = State("Jinx"); full.Player.Items = hydras;
                if (Get(full, "终极九头蛇").Value <= two.Value) throw new Exception("终极九头蛇三件应比两件更有利");
            }
            var hydraComponent = State("Jinx"); hydraComponent.Player.Items = new[] { 3077 };
            var hydraDup = State("Jinx"); hydraDup.Player.Items = new[] { 3074, 223074 };
            var oneHydra = State("Jinx"); oneHydra.Player.Items = new[] { 3074 };
            if (Get(hydraComponent, "终极九头蛇").Value != zero.Value ||
                Get(hydraDup, "终极九头蛇").Value != Get(oneHydra, "终极九头蛇").Value)
                throw new Exception("九头蛇任务不能把散件或同名装备计件");

            var reaver = State("Jinx"); reaver.Player.Items = new[] { 3508 };
            Better("升级：耀光", reaver, State("Jinx"));
            var dusk = State("Kayle"); dusk.Player.Items = new[] { 2510 };
            Better("升级：耀光", dusk, State("Kayle"));
            if (GameData.Items[3508].Name != "夺萃之镰") throw new Exception("装备编号未对应夺萃之镰");

            var zhonyaUpgrade = State("Lux"); zhonyaUpgrade.Player.Items = new[] { 3157 };
            var witchcapUpgrade = State("Lux"); witchcapUpgrade.Player.Items = new[] { 228002 };
            Rating hasZhonya = Get(zhonyaUpgrade, "升级：中娅");
            Rating hasWitchcap = Get(witchcapUpgrade, "升级：中娅");
            if (hasZhonya.Value != hasWitchcap.Value || hasZhonya.Floor != hasWitchcap.Floor)
                throw new Exception("已有巫师帽应和已有中娅一样兑现升级");
            if (!hasZhonya.Reason.Contains("中娅") || hasWitchcap.Reason.Contains("中娅") || !hasWitchcap.Reason.Contains("巫师帽"))
                throw new Exception("已有巫师帽的升级理由不能说已有中娅");
        }

        public static void Run() {
            Mechanisms();
            ManaItems();
            EquipmentQuests();
            var lux = State("Lux");
            if (Synergy.Rate(null, "易损") != null || Synergy.Rate(State("未知英雄"), "易损") != null ||
                Synergy.Rate(lux, "未知强化") != null || Synergy.Rate(lux, "鞭挞") != null || Synergy.Rate(lux, "复位") != null || Synergy.Rate(lux, "王中王，靴中靴") != null)
                throw new Exception("证据不足时应放弃评分");
            var scaled = State("Rell");
            scaled.Player.HighHealth = scaled.Player.HighPower = scaled.Player.HighHaste = true;
            foreach (string n in new[] { "重量级打击手", "急急小子", "尤里卡", "超强大脑" })
                Better(n,scaled,State("Rell"));
            var rell = State("Rell");
            rell.Chosen = new[] { "吞噬灵魂" };
            Better("面包和黄油", rell, State("Rell"));
            if (Synergy.Rate(lux,"弹球") != null) throw new Exception("缺少雪球证据时不推荐");
            if (Synergy.Rate(lux,"闪光弹") != null || Synergy.Rate(lux,"闪现向前") != null)
                throw new Exception("缺少闪现证据时不推荐");
            // 直接授予技能的强化不需要当前带该技能：闪闪现现给第二个闪现，三个雪球强化无条件给雪球。
            Get(lux,"闪闪现现"); Get(lux,"神圣雪球"); Get(lux,"史上最大雪球"); Get(lux,"下雪天");
            lux.Player.HasSnowball = true;
            Get(lux,"弹球"); Get(lux,"冰雪爆裂");
            lux.Player.HasSnowball = false;
            lux.Player.HasFlash = true;
            Get(lux,"闪光弹"); Get(lux,"闪现向前");
            lux.Player.HasFlash = false;
            if (Synergy.Rate(lux,"闪光弹") != null || Synergy.Rate(lux,"闪现向前") != null)
                throw new Exception("闪现证据撤销后应恢复为不推荐");
            Better("老练狙神", lux, State("Garen"));
            Better("残忍", State("Leona"), State("MasterYi"));
            Better("天音爆", State("Soraka"), State("Brand"));
            Better("灵巧", State("Jinx"), State("Jhin"));
            Better("全凭身法", State("Riven"), State("Ashe"));
            Better("仆从大师", State("Zyra"), lux);
            Better("超凡邪恶", lux, State("Lux", 16));
            Better("狙神飞星", lux, State("Lux", 16));
            Better("面包和黄油", State("Ezreal"), State("Jinx"));
            Better("面包和果酱", State("Ashe"), State("Jinx"));
            Better("面包和奶酪", State("Veigar"), State("Jinx"));
            var burn = State("Lux");
            burn.Chosen = new[] { "炼狱导管" };
            Better("易损", burn, lux);
            if (Synergy.Rate(burn, "炼狱导管") != null) throw new Exception("不应重复评价已选强化");
            burn.Chosen = new[] { "回归基本功" };
            Better("终极刷新", lux, burn);
            burn.Chosen = new[] { "未识别" };
            if (Synergy.Rate(burn, "易损") != null) throw new Exception("未确认的已选项不能参与评分");
            var equipped = State(GameData.Heroes["Lux"].Title);
            equipped.Player.Items = new[] { 6653 };
            Better("易损", equipped, lux);
            equipped.Player.Items = new[] { 3115 };
            Better("虚幻武器", equipped, lux);
            equipped.Player.Items = new[] { 3157, 3089 };
            Better("沃格勒特的巫师帽", equipped, lux);
            var carry = State("Jinx");
            carry.Player.Items = new[] { 3031 };
            Better("升级：无尽之刃", carry, State("Jinx"));
            if (Get(carry, "升级：无尽之刃").Floor <= Get(State("Jinx"), "升级：无尽之刃").Floor)
                throw new Exception("已有对应装备应减少成型风险");
        }
    }
}
