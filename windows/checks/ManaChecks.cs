using System;
using System.Linq;

namespace HexAssistant {
    // 同一套「凯南 / 拉克丝都持有遗失的章节」的对照：法力类海克斯只服务
    // 真正消耗法力、且当前资源类型不是 Other 的英雄。
    internal static class ManaChecks {
        static readonly string[] ManaPicks = { "蓝色屏障", "溢流", "由心及物" };

        static void Check(bool ok, string message) {
            if (!ok) throw new Exception("Mana: " + message);
        }

        static Player Hero(string champion, ResourceKind resource, bool highMana, params int[] items) {
            return new Player {
                Session = "mana-check", Champion = champion, Level = 10,
                Resource = resource, HighMana = highMana, Items = items
            };
        }

        static void ExpectRate(Player player, bool high, string context) {
            var state = new Snapshot { Player = player };
            foreach (string name in ManaPicks) {
                Rating rating = Synergy.Rate(state, name);
                Check(rating != null, context + " 未评出 " + name);
                Check(high ? rating.Value >= 70 : rating.Value < 70,
                    context + " " + name + " 评分 " + rating.Value + " 应为" + (high ? "高" : "低"));
            }
        }

        static Snapshot Offer(Player player, string[] names, int[] slotRemaining) {
            return new Snapshot {
                Phase = Phase.Cards, Ready = true, Chosen = new string[0], Player = player,
                Current = new Frame {
                    Phase = Phase.Cards, Names = names,
                    CanReroll = names.Select(name => true).ToArray(),
                    SlotRemaining = slotRemaining, Golden = new bool[names.Length]
                }
            };
        }

        static Tip TipFor(Advice advice, string name) {
            Tip tip = advice.Tips.SingleOrDefault(t => t.Title == name);
            Check(tip != null, "建议中缺少候选 " + name);
            return tip;
        }

        // 候选中蓝量三件套都不应被强调，唯一主推的是不依赖蓝量的尤里卡，也不为蓝量追刷。
        static void ExpectControl(Advice advice, string context) {
            Tip[] highlights = advice.Tips.Where(t => t.Highlight).ToArray();
            Check(highlights.Length == 1, context + " 应只强调一个选项");
            Check(highlights[0].Title == "尤里卡" && highlights[0].Label == "推荐",
                context + " 应主推不依赖蓝量的尤里卡，实际 " + highlights[0].Title + "/" + highlights[0].Label);
            foreach (string name in ManaPicks) {
                Tip tip = TipFor(advice, name);
                Check(!tip.Highlight && tip.Label == "不适合", context + " 无法触发时标错了 " + name + "（" + tip.Label + "）");
            }
            Check(advice.Refresh == "暂不刷新", context + " 不应追刷（" + advice.Refresh + "）");
        }

        static void ExpectLuxMain(Advice advice, string context) {
            Tip[] highlights = advice.Tips.Where(t => t.Highlight).ToArray();
            Check(highlights.Length == 1 && highlights[0].Title == "由心及物" && highlights[0].Label == "推荐",
                context + " 应把由心及物作为主推");
            Check(advice.Refresh == "暂不刷新", context + " 已主推时不必追刷（" + advice.Refresh + "）");
        }

        static void ExpectNoManaChase(Advice advice, string context, bool conflict = false) {
            Check(advice.Refresh == (conflict ? "" : "暂不刷新"), context + " 刷新判断异常：" + advice.Refresh);
            Check(!advice.Tips.Any(t => t.Label == "可刷新"), context + " 不应出现可刷新项");
            Check(TipFor(advice, "物理转魔法").Highlight, context + " 应继续推荐现有候选");
            Check(TipFor(advice, "属性！").Label == "备选", context + " 属性！ 仍应只是备选");
        }

        static void ExpectLuxChase(Advice advice, string context) {
            Check(advice.Refresh == "中栏刷新找由心及物，余3次", context + " 应向由心及物追刷，实际：" + advice.Refresh);
            Check(TipFor(advice, "属性！").Label == "可刷新", context + " 中栏应标可刷新");
        }

        // 测试包含故意冲突的资源信号，不能据此断言这些组合会在游戏中出现。
        internal static void Sweep() {
            var heroes = GameData.Heroes.Values.Distinct().Where(h=>!h.UsesMana).ToArray();
            var items = GameData.Items.Values.Where(item=>item.GrantsMana).ToArray();
            Check(heroes.Length>0 && items.Length>0, "缺少资源测试目录");
            int count=0;
            var pool=new[]{"蓝色屏障","由心及物"};
            foreach (var hero in heroes)
            foreach (var item in items)
            foreach (ResourceKind kind in Enum.GetValues(typeof(ResourceKind))) {
                var p=Hero(hero.Alias,kind,kind==ResourceKind.Mana,item.Id);
                var context=hero.Alias+" / "+item.Id+" / "+kind;
                var four=Offer(p,new[]{"蓝色屏障","溢流","由心及物","尤里卡"},new[]{2,2,2,2});
                var a=OfferPlan.BySlot(four,null);
                Check(a.Tips.Length==4 && a.Tips.Single(t=>t.Highlight).Title=="尤里卡",context+" 错误首选");
                Check(a.Tips.Where(t=>ManaPicks.Contains(t.Title)).All(t=>!t.Highlight && t.Label=="不适合"),
                    context+" 不能把耗蓝强化列为备选");
                var three=Offer(p,new[]{"大力","灵巧","强力护盾"},new[]{2,2,2});
                a=OfferPlan.BySlot(three,new[]{pool,pool,pool});
                Check(a.Tips.Length==3 && a.Refresh=="" && !a.Tips.Any(t=>t.Label=="可刷新"),
                    context+" 由心及物与英雄排除项冲突，不给刷新结论");
                var neutral = new[]{"蓝色屏障"};
                Check(OfferPlan.BySlot(three,new[]{neutral,neutral,neutral}).Refresh=="暂不刷新",
                    context+" 对照池无标签冲突且无收益时明确暂不刷新");
                count++;
            }
            Console.WriteLine("无明确法力条英雄={0} 固定法力物品={1} 组合={2}",heroes.Length,items.Length,count);
        }

        public static void Run() {
            HeroInfo kennen = GameData.Heroes["Kennen"], lux = GameData.Heroes["Lux"];
            Check(kennen.Name == "凯南" && !kennen.UsesMana, "官方资源类型：凯南不应耗蓝");
            Check(lux.Name == "拉克丝" && lux.UsesMana, "官方资源类型：拉克丝应耗蓝");

            Check(new Player().Resource == ResourceKind.Unknown, "未读到资源类型时应默认 Unknown");
            Check(lux.CanUseMana(new Player { Champion = "Lux" }), "耗蓝英雄、资源未知时可用蓝量海克斯");
            Check(lux.CanUseMana(Hero("Lux", ResourceKind.Mana, false)), "耗蓝英雄、资源为 Mana 时可用蓝量海克斯");
            Check(!lux.CanUseMana(Hero("Lux", ResourceKind.Other, true)), "资源为 Other 时即使 HighMana 也不可用蓝量海克斯");
            foreach (ResourceKind kind in new[] { ResourceKind.Unknown, ResourceKind.Mana, ResourceKind.Other })
                Check(!kennen.CanUseMana(Hero("Kennen", kind, true, 3802)), "不耗蓝的凯南在 " + kind + " 下都不可用蓝量海克斯");

            int[] lostChapter = { 3802 };
            foreach (ResourceKind kind in new[] { ResourceKind.Unknown, ResourceKind.Mana, ResourceKind.Other })
                ExpectRate(Hero("Kennen", kind, true, lostChapter), false, "凯南/" + kind);
            ExpectRate(Hero("Kennen", ResourceKind.Unknown, false, lostChapter), false, "凯南/Unknown/普通法力标记");

            ExpectRate(Hero("Lux", ResourceKind.Unknown, false, lostChapter), true, "拉克丝/Unknown/遗失的章节");
            ExpectRate(Hero("Lux", ResourceKind.Mana, true), true, "拉克丝/Mana/高法力上限");
            ExpectRate(Hero("Lux", ResourceKind.Mana, false, lostChapter), false, "拉克丝/Mana/实际法力上限不高");
            ExpectRate(Hero("Lux", ResourceKind.Other, true, lostChapter), false, "拉克丝/Other");

            // 混合品质四选一。各栏的模拟刷新池都与原栏同品质。
            string[] main = { "蓝色屏障", "溢流", "由心及物", "尤里卡" };
            string[][] mainPools = {
                new[] { "万用瞄准镜", "冰寒" }, new[] { "超强大脑", "神圣干预" },
                new[] { "万用瞄准镜", "冰寒" }, new[] { "大法师", "终极刷新" }
            };
            int[] mainLeft = { 2, 2, 2, 2 };
            ExpectControl(OfferPlan.BySlot(Offer(Hero("Kennen", ResourceKind.Unknown, false, lostChapter), main, mainLeft), mainPools), "凯南/主推");
            ExpectControl(OfferPlan.BySlot(Offer(Hero("Kennen", ResourceKind.Other, true, lostChapter), main, mainLeft), mainPools), "凯南/Other/主推");
            ExpectLuxMain(OfferPlan.BySlot(Offer(Hero("Lux", ResourceKind.Unknown, false, lostChapter), main, mainLeft), mainPools), "拉克丝/主推");
            ExpectControl(OfferPlan.BySlot(Offer(Hero("Lux", ResourceKind.Other, true, lostChapter), main, mainLeft), mainPools), "拉克丝/Other/主推");

            // 追刷：当前三张都不如刷新池里的由心及物。正常蓝条英雄值得为它花一次刷新，
            // 不耗蓝或资源为 Other 的英雄则不应被引导追刷。
            string[] refresh = { "物理转魔法", "属性！", "家园卫士" };
            string[][] pools = {
                new[] { "万用瞄准镜", "冰寒" }, new[] { "由心及物", "蓝色屏障" }, new[] { "万用瞄准镜", "冰寒" }
            };
            int[] left = { 3, 3, 3 };
            ExpectNoManaChase(OfferPlan.BySlot(Offer(Hero("Kennen", ResourceKind.Unknown, false, lostChapter), refresh, left), pools), "凯南/追刷", true);
            ExpectNoManaChase(OfferPlan.BySlot(Offer(Hero("Kennen", ResourceKind.Other, true, lostChapter), refresh, left), pools), "凯南/Other/追刷", true);
            ExpectLuxChase(OfferPlan.BySlot(Offer(Hero("Lux", ResourceKind.Unknown, false, lostChapter), refresh, left), pools), "拉克丝/追刷");
            ExpectNoManaChase(OfferPlan.BySlot(Offer(Hero("Lux", ResourceKind.Other, true, lostChapter), refresh, left), pools), "拉克丝/Other/追刷");
        }
    }
}
