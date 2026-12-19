using System;
using System.Linq;
using System.Drawing;

namespace HexAssistant {
    internal static class ConversionChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new Exception("属性转换：" + message);
        }

        static Snapshot State(string hero, string[] chosen, bool highPower) {
            return new Snapshot {
                Ready = true, Phase = Phase.Cards, Chosen = chosen,
                Player = new Player { Champion = hero, Level = 9, HighPower = highPower, ExpectedPicks = chosen.Length }
            };
        }

        static Rating Get(Snapshot s, string name) {
            var r = Synergy.Rate(s, name);
            Check(r != null && r.Value >= 0 && r.Value <= 100 && r.Floor >= 0 && r.Floor <= r.Value &&
                !String.IsNullOrWhiteSpace(r.Reason), "评分或理由异常：" + name);
            return r;
        }

        static Frame Gold(string[] names, bool canReroll) {
            return new Frame {
                Phase = Phase.Cards, Tier = "金色", Names = names, Remaining = 2,
                CanReroll = new[] { false, false, canReroll }, Seen = new string[0]
            };
        }

        static void ApTargets() {
            string[] targets = { "超强大脑", "尤里卡", "神射法师" };
            foreach (bool high in new[] { false, true }) {
                var normal = State("Lux", new string[0], high);
                var reverse = State("Lux", new[] { "物理转魔法" }, high);
                var converted = State("Lux", new[] { "魔法转物理" }, high);
                foreach (string name in targets) {
                    Check(!Get(normal, name).Inactive, "未转化时仍有法强收益：" + name);
                    Check(!Get(reverse, name).Inactive, "物理转魔法不应停用原有法强收益：" + name);
                    Check(Get(converted, name).Inactive, "已选魔法转物理后应停用：" + name);
                }
            }
            var low = State("Lux", new string[0], false);
            var strong = State("Lux", new string[0], true);
            Check(Get(strong, "超强大脑").Value > Get(low, "超强大脑").Value, "高法强应维持超强大脑的额外收益");
            Check(Get(strong, "尤里卡").Value > Get(low, "尤里卡").Value, "高法强应维持尤里卡的额外收益");
        }

        static void Reasons() {
            var plain = State("Lux", new string[0], false);
            var wizard = Get(plain, "巫师式思考");
            var force = Get(plain, "大力");
            Check(!wizard.Inactive && !force.Inactive && !wizard.Reason.Contains("转") &&
                !force.Reason.Contains("转"), "常规路线不应改写为转化收益");
            var magicToPhys = Get(State("Lux", new[] { "魔法转物理" }, false), "巫师式思考");
            Check(!magicToPhys.Inactive && magicToPhys.Reason.Contains("转"), "巫师式思考应说明法强转化为攻击力");
            var physToMagic = Get(State("Lux", new[] { "物理转魔法" }, false), "大力");
            Check(!physToMagic.Inactive && physToMagic.Reason.Contains("转"), "大力应说明攻击力转化为法强");
        }

        static void Offers() {
            var converted = State("Lux", new[] { "魔法转物理" }, true);
            // 三种均失去依据的合成反例，包含不同品质。
            converted.Current = new Frame {Phase=Phase.Cards, Names=new[]{"超强大脑","尤里卡","神射法师"}};
            var empty = OfferPlan.Cards(converted, null);
            Check(empty.Tips.Length == 0 && empty.Refresh == "", "转化后的法强目标不应进入选卡");

            converted = State("Lux", new[] { "魔法转物理" }, true);
            converted.Current = Gold(new[] { "超强大脑", "循环往复", "神射法师" }, false);
            var advice = OfferPlan.Cards(converted, null);
            Check(advice.Tips.Length == 3 && advice.Refresh == "", "无池仍展示有效候选，但不猜刷新");
            Check(advice.Tips.Single(t => t.Highlight).Title == "循环往复", "应从剩余有效收益中选卡");
            Check(!advice.Tips.Single(t => t.Title == "超强大脑").Highlight &&
                !advice.Tips.Single(t => t.Title == "神射法师").Highlight, "失效的法强目标不应被推荐");

            converted = State("Lux", new[] { "魔法转物理" }, true);
            converted.Current = Gold(new[] { "超强大脑", "循环往复", "易损" }, true);
            var refresh = OfferPlan.Cards(converted, new[] { "神射法师" });
            Check(refresh.Refresh == "暂不刷新" && !refresh.Refresh.Contains("神射法师"), "不应为已失效的法强目标刷新");
        }

        static void AttackSpeed() {
            var crit = State("Jinx",new[]{"大腕"},false);
            crit.Player.Items = new[]{3031};
            Check(Get(crit,"灵巧").Reason.Contains("暴伤"),"大腕不能把灵巧当普攻提速");
            var spell = State("Lux",new[]{"纯粹主义者 - 术师"},false);
            Check(Get(spell,"灵巧").Reason.Contains("急速"),"攻速转急速后重新评估灵巧");
            var bee = State("Lucian",new[]{"嗡嗡怪兽"},false);
            Check(Get(bee,"大力").Reason.Contains("转攻速") && !Get(bee,"弹跳蜜蜂").Reason.Contains("攻击力"),
                "攻击力转攻速不再把攻击力当作独立收益");
            Check(Get(bee,"虚幻武器").Value > Get(State("Lucian",new string[0],false),"虚幻武器").Value,
                "保留嗡嗡怪兽的攻击特效");
            Check(Get(crit,"嗡嗡怪兽").Value < 70 && Get(spell,"嗡嗡怪兽").Value < 70,
                "转走的攻速不能继续强化特效频率");
            foreach (string pick in new[]{"大腕","纯粹主义者 - 术师"}) {
                var both = State("Jinx",new[]{pick,"嗡嗡怪兽"},false);
                Check(Get(both,"火上浇油").Value < 70,"不能因有嗡嗡怪兽忽略攻速转换");
            }
        }

        static void Dependencies() {
            var gunner = State("Jinx",new[]{"魔法转物理"},false);
            var normal = State("Jinx",new string[0],false);
            Check(Get(gunner,"物法皆修").Value > Get(normal,"物法皆修").Value,"普攻叠法强可转成攻击力");
            Check(Get(gunner,"王冠之重").Reason.Contains("移速"),"转换后仍有移速代价");
            Check(Get(State("Lux",new[]{"物理转魔法"},false),"物法皆修").Reason.Contains("转"),"技能叠攻击力可转成法强");
            Check(!Get(State("Lucian",new[]{"物理转魔法"},false),"弹跳蜜蜂").Reason.Contains("攻击力"),"弹跳任务不保留额外攻击力");
            var state = State("Kaisa",new[]{"魔法转物理"},false);
            var plain = State("Kaisa",new string[0],false);
            foreach (var name in new[]{"超强大脑","尤里卡","神射法师"}) {
                var earlier = State("Kaisa",new[]{name},false);
                Check(Get(earlier,"魔法转物理").Value < Get(plain,"魔法转物理").Value,"转走法强损失已有强化 " + name);
            }
            foreach (var name in new[]{"穿针引线","虚幻武器","魔法飞弹"})
                Check(Get(plain,name).Value == Get(state,name).Value,"不可把属性转化当成伤害类型转化 " + name);
            Check(!Get(state,"狂热者").Inactive,"暴击仍有独立收益");
            Check(Synergy.Rate(state,"物理转魔法") == null,"未核实反向转换顺序");
            var both = State("Kaisa",new[]{"魔法转物理","物理转魔法"},true);
            Check(Synergy.Rate(both,"尤里卡") == null && Synergy.Rate(both,"大力") == null &&
                !Get(both,"火上浇油").Inactive,"双向转换不推定属性结算顺序，保留其他独立收益");
            foreach (var pair in new[]{new[]{"尤里卡","急急小子","循环往复"}, new[]{"超强大脑","强力护盾","巨像的勇气"}}) {
                state.Chosen = new[]{"魔法转物理",pair[0]};
                int low = Get(state,pair[1]).Value;
                state.Chosen = new[]{"魔法转物理",pair[0],pair[2]};
                Check(Get(state,pair[1]).Value > low && Get(plain,pair[1]).Value == low,"已有联动必须有有效来源 " + pair[1]);
            }
        }

        // 固定英雄和装备，只换已选栏。先查看目标池，目标实际出现后再核对选卡。
        static void Panels() {
            string data = AnalysisChecks.Sample("卡莎",new { abilityPower=235, resourceType="MANA" }).Replace("3084","3115");
            var engine = new Analysis();
            long time = 0;
            Placement layout = null;
            const string buttons = "刷新0次|刷新2次|刷新0次";
            using (var first = RegionReaderChecks.Draw(960,380,32,false,"选择强化","魔法转物理|大力|家园卫士",buttons,""))
            using (var refresh = RegionReaderChecks.Draw(960,380,32,false,"选择强化","循环往复|升级：无尽之刃|急救用具",buttons,""))
            using (var cards = RegionReaderChecks.Draw(960,380,32,false,"选择强化","神射法师|超强大脑|火上浇油",buttons,""))
            using (var zero = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","魔法转物理"))
            foreach (bool converted in new[]{true,false}) {
                engine.Reset();
                Func<Bitmap,Bitmap,Advice> read = (panel,owned) => engine.Read(data,"对照",time+=100,
                    new Size(1920,1080),1,panel,new Point(250,100),owned,null,out layout,
                    s=>new[]{null,new[]{"神射法师"},null});
                Func<Bitmap,Bitmap,Advice> pair = (panel,owned) => {
                    Check(read(panel,owned).Tips.Length == 0 && layout.Strips.Length == 0,"首帧沿用旧建议");
                    var a = read(panel,owned);
                    Check(a.Tips.Length == 3 && layout.Strips.Length == 3,"稳定后未能给出三栏比较");
                    return a;
                };
                pair(first,zero);
                var current = converted ? one : zero;
                var change = pair(refresh,current);
                Check(change.Refresh.Contains("神射法师") == !converted &&
                    (change.Tips[1].Label == "可刷新") == !converted,"刷新目标没有跟随已选");
                var choice = pair(cards,current);
                Check(choice.Tips.Single(t=>t.Highlight).Title == (converted ? "火上浇油" : "神射法师"),"候选没有跟随已选");
            }
            Console.WriteLine("属性转换：卡莎两轮自绘对照 12 帧，刷新目标与首选均随已选改变");
        }

        public static void Run() {
            AttackSpeed();
            Dependencies();
            Panels();
            ApTargets();
            Reasons();
            Offers();
        }
    }
}