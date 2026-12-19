using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 任务成装只走离线黑盒：快照形态与 ItemPlanChecks 相同，观察 ItemPlan.Shop 的 Advice/Tip。
    internal static class QuestShopChecks {
        const string HydraQuest = "终极九头蛇";
        const string HatQuest = "沃格勒特的巫师帽";
        static readonly int[] Hydras = { 3074, 3748, 6698 };
        const int HydraReward = 226668;
        const int Tiamat = 3077;
        const int Breaker = 6631;
        const int Deathcap = 3089;
        const int Hourglass = 3157;
        const int HatReward = 228002;
        const int Rod = 1058;
        static int assertions;

        static Snapshot Shop(string hero, params string[] picks) {
            return new Snapshot { Ready = true, Phase = Phase.Shop, Chosen = picks,
                Current = new Frame { Phase = Phase.Shop, Anchors = new[] { new Rectangle(1, 1, 150, 100) } },
                Player = new Player { Champion = hero, Level = 9, Gold = 400, ExpectedPicks = picks.Length } };
        }

        static void Check(bool ok, string detail) {
            if (!ok) throw new InvalidOperationException("任务成装检查失败：" + detail);
            assertions++;
        }

        static string NameOf(int id) { return GameData.Items[id].Name; }

        static bool IsFinished(string title) {
            return GameData.Items.Values.Any(i => i.Finished && i.KiwiRecipe && i.Name == title);
        }

        static bool IsHydraFamily(string title) {
            return title == NameOf(HydraReward) || Hydras.Any(id => NameOf(id) == title);
        }

        static bool IsHatFamily(string title) {
            return title == NameOf(HatReward) || title == NameOf(Deathcap) || title == NameOf(Hourglass);
        }

        static string ShowBag(IEnumerable<int> bag) {
            return "[" + String.Join(",", bag.Select(id => id + ":" + GameData.Items[id].Name).ToArray()) + "]";
        }

        // 与 ItemPlanChecks.Next 相同的输出契约：至多一条、高亮、成装、下一件成装、理由 1..21 字。
        static string Next(Snapshot s, params int[] items) {
            s.Player.Items = items;
            Advice a = ItemPlan.Shop(s);
            Check(a.Refresh == "" && a.Tips.Length <= 1, "只出单条 " + ShowBag(items));
            if (a.Tips.Length == 0) return "";
            Tip t = a.Tips[0];
            Check(t.Highlight && t.Label == "下一件成装" && IsFinished(t.Title),
                "不是单件成装 " + t.Label + "/" + t.Title + " " + ShowBag(items));
            Check(t.Reason != null && t.Reason.Length > 0 && t.Reason.Length <= 21,
                "理由为空或超过21字 " + t.Title + " / " + t.Reason + " 长度=" + (t.Reason == null ? -1 : t.Reason.Length));
            Check(!items.Any(id => GameData.Items[id].Name == t.Title), "重复推荐已有装备 " + t.Title + " " + ShowBag(items));
            return t.Title;
        }

        static void Expect(Snapshot s, int[] bag, int expectedId, string label) {
            string got = Next(s, bag);
            Check(got == NameOf(expectedId), label + "：期望 " + NameOf(expectedId) + "，实际 " + (got == "" ? "静默" : got) + " " + ShowBag(bag));
        }

        // ItemPlan 对已配齐的 Offer 会加“材料已齐”前缀；同名异图材料被误当材料时才会错误出现这个前缀。
        static void CheckNotComplete(Snapshot s, string label) {
            Advice a = ItemPlan.Shop(s);
            Check(a.Tips.Length == 1, label + "：应有建议以核对理由");
            Check(!a.Tips[0].Reason.StartsWith("材料已齐", StringComparison.Ordinal),
                label + "：异图材料被误抵成本图材料 " + a.Tips[0].Reason);
        }

        static void ExpectVariant(Snapshot s, int[] bag, int expectedId, string label) {
            Expect(s, bag, expectedId, label);
            CheckNotComplete(s, label);
        }

        // 终极九头蛇：三件的每个真子集都优先推缺件（任意顺序、同优先首件不限）；三件齐或已有奖励即停手。
        static void HydraPermutations() {
            Snapshot q = Shop("盖伦", HydraQuest);
            for (int mask = 0; mask < 8; mask++) {
                var owned = new List<int>();
                for (int i = 0; i < Hydras.Length; i++) if ((mask & (1 << i)) != 0) owned.Add(Hydras[i]);
                int[] missing = Hydras.Where(id => !owned.Contains(id)).ToArray();
                for (int fuel = 0; fuel < 2; fuel++) {
                    var bag = new List<int>(owned);
                    if (fuel == 1) bag.Add(Tiamat);
                    int[] ordered = bag.ToArray();
                    int[] reversed = ordered.Reverse().ToArray();
                    foreach (int[] state in new[] { ordered, reversed }) {
                        string got = Next(q, state);
                        if (missing.Length == 0) {
                            Check(!IsHydraFamily(got), "三件齐仍推九头蛇 " + got + " " + ShowBag(state));
                        } else {
                            Check(missing.Any(id => NameOf(id) == got),
                                "缺件未被优先 " + (got == "" ? "静默" : got) + " 缺=" + String.Join("/", missing.Select(id => NameOf(id)).ToArray()) + " " + ShowBag(state));
                        }
                    }
                }
            }
            int[][] rewarded = {
                new[] { HydraReward },
                new[] { HydraReward, Tiamat },
                new[] { HydraReward, 3074 },
                new[] { HydraReward, 3074, Tiamat },
                new[] { HydraReward, 3074, Tiamat, 2020 },
                new[] { HydraReward, 3074, 3748, 6698, Tiamat, 2020 }
            };
            foreach (int[] bag in rewarded) {
                string got = Next(q, bag);
                Check(!IsHydraFamily(got), "已有226668仍推九头蛇 " + got + " " + ShowBag(bag));
            }
        }

        // 互斥豁免只属于任务三件彼此；无任务时不可越界，带 6631 时也不可越界。
        static void HydraConflicts() {
            Snapshot plain = Shop("盖伦");
            for (int mask = 1; mask < 8; mask++) {
                var owned = new List<int>();
                for (int i = 0; i < Hydras.Length; i++) if ((mask & (1 << i)) != 0) owned.Add(Hydras[i]);
                for (int fuel = 0; fuel < 2; fuel++) {
                    var bag = new List<int>(owned);
                    if (fuel == 1) bag.Add(Tiamat);
                    string got = Next(plain, bag.ToArray());
                    Check(!IsHydraFamily(got), "无任务越过互斥 " + got + " " + ShowBag(bag));
                }
            }
            for (int mask = 0; mask < 8; mask++) {
                var ownedWithBreaker = new List<int>();
                for (int i = 0; i < Hydras.Length; i++) if ((mask & (1 << i)) != 0) ownedWithBreaker.Add(Hydras[i]);
                for (int fuel = 0; fuel < 2; fuel++) {
                    var bag = new List<int>(ownedWithBreaker);
                    if (fuel == 1) bag.Add(Tiamat);
                    bag.Add(Breaker);
                    string got = Next(plain, bag.ToArray());
                    Check(!IsHydraFamily(got), "无任务带6631越过互斥 " + got + " " + ShowBag(bag));
                }
            }
            // 升级会主动推荐贪欲，但不提供任务的共存资格。配方齐全也要核对剩余背包。
            Snapshot upgrade = Shop("盖伦", "升级：贪欲九头蛇");
            Expect(upgrade, new[] { Tiamat, 1053, 3133 }, 3074, "普通升级允许第一件贪欲");
            foreach (int conflict in new[] { 3748, 6698, Breaker, HydraReward, Tiamat }) {
                string got = Next(upgrade, conflict, Tiamat, 1053, 3133);
                Check(!IsHydraFamily(got), "完整配方不能越过限购 " + conflict);
            }
            string noQuest = Next(plain, Tiamat, Breaker, 2020);
            Check(!IsHydraFamily(noQuest), "无任务带6631越过互斥 " + noQuest);
            Snapshot q = Shop("盖伦", HydraQuest);
            int[][] blocked = {
                new[] { Breaker },
                new[] { Breaker, Tiamat },
                new[] { Breaker, Tiamat, 2020 },
                new[] { Breaker, Tiamat, 2021, 1011 },
                new[] { Breaker, Tiamat, 1053, 3133 },
                new[] { Breaker, Tiamat, 2021, 1011, 1036, 1028 },
                new[] { Breaker, Tiamat, 2020, 1058, 1058, 1058 },
                new[] { 3074, Breaker, Tiamat, 2021, 1011 },
                new[] { 3074, Breaker, Tiamat, 2020 },
                new[] { 3074, Breaker, Tiamat, 2021, 1011, 1058 }
            };
            foreach (int[] bag in blocked) {
                string got = Next(q, bag);
                Check(!IsHydraFamily(got), "带6631仍越过互斥 " + got + " " + ShowBag(bag));
            }
        }

        // 额外提亚马特只抵一次；消费一把后仍残留的 3077 是冲突，不享受三件专属豁免。
        static void HydraTiamatCopies() {
            Snapshot q = Shop("盖伦", HydraQuest);
            int[][] bags = {
                new[] { Tiamat, Tiamat },
                new[] { Tiamat, Tiamat, Tiamat },
                new[] { 3074, Tiamat, Tiamat },
                new[] { 3074, Tiamat, Tiamat, 2020 },
                new[] { 3074, Tiamat, Tiamat, 2021, 1011 },
                new[] { 3074, 3748, Tiamat, Tiamat, 2020 },
                new[] { 3074, Tiamat, Tiamat, 1058, 1058, 1058 }
            };
            foreach (int[] bag in bags) {
                string got = Next(q, bag);
                Check(!IsHydraFamily(got), "额外提亚马特被多抵 " + got + " " + ShowBag(bag));
            }
        }

        static void HydraFullBag() {
            Snapshot q = Shop("盖伦", HydraQuest);
            Expect(q, new[] { 3074, 3077, 2021, 1011, 1036, 1028 }, 3748, "满栏补齐巨型九头蛇");
            Expect(q, new[] { 3074, 3077, 2020, 1058, 1058, 1058 }, 6698, "满栏补齐亵渎九头蛇");
            Expect(q, new[] { 3748, 3077, 1053, 3133, 1028, 1028 }, 3074, "满栏补齐贪欲九头蛇（已有巨型）");
            Expect(q, new[] { 6698, 3077, 1053, 3133, 1028, 1028 }, 3074, "满栏补齐贪欲九头蛇（已有亵渎）");
            string got = Next(q, 3074, Tiamat, 1058, 1058, 1058, 1058);
            Check(got == NameOf(3748) || got == NameOf(6698), "满栏仅一把提亚马特仍应补缺件 " + got);
            got = Next(q, Tiamat, 1058, 1058, 1058, 1058, 1058);
            Check(Hydras.Any(id => NameOf(id) == got), "满栏空任务包仅一把提亚马特应补任一缺件 " + got);
            got = Next(q, 3074, 1058, 1058, 1058, 1058, 1058);
            Check(!IsHydraFamily(got), "满栏无可用材料不应推九头蛇 " + got);
            got = Next(q, 226668, 1058, 1058, 1058, 1058, 1058);
            Check(!IsHydraFamily(got), "满栏已有奖励不应推九头蛇 " + got);
        }

        // 只认地图十二 KIWI 的精确材料编号；同名异图材料不得把缺件说成材料已齐。
        static void HydraVariants() {
            Snapshot q = Shop("盖伦", HydraQuest);
            ExpectVariant(q, new[] { 3748, 6698, 773077, 1053, 3133, 1058 }, 3074, "异图提亚马特不抵贪欲配方");
            ExpectVariant(q, new[] { 3748, 6698, 3077, 221053, 3133, 1058 }, 3074, "异图吸血鬼节杖不抵贪欲配方");
            ExpectVariant(q, new[] { 3074, 6698, 3077, 2021, 221011, 1058 }, 3748, "异图巨人腰带不抵巨型配方");
            ExpectVariant(q, new[] { 3074, 3748, 3077, 773134, 1058, 1058 }, 6698, "异图残暴之力不抵亵渎配方");
            ExpectVariant(q, new[] { 3074, 3748, 773077, 2020, 1058, 1058 }, 6698, "异图提亚马特不抵亵渎配方");
        }

        // 沃格勒特的巫师帽：有死亡之帽或中娅就补另一件；两件齐或已有奖励不回购。
        static void HatOneForOne() {
            Snapshot q = Shop("拉克丝", HatQuest);
            Expect(q, new[] { Deathcap }, Hourglass, "已有死亡之帽补中娅");
            Expect(q, new[] { Hourglass }, Deathcap, "已有中娅补死亡之帽");
            Expect(q, new[] { Deathcap, Rod }, Hourglass, "已有死亡之帽加大棒仍补中娅");
            Expect(q, new[] { Hourglass, Rod, Rod }, Deathcap, "已有中娅加两根大棒仍补死亡之帽");
            string got = Next(q, Deathcap, Hourglass);
            Check(!IsHatFamily(got), "两件齐仍回购 " + got);
            got = Next(q, HatReward);
            Check(!IsHatFamily(got), "已有228002仍回购 " + got);
            int[][] rewarded = {
                new[] { HatReward, Deathcap },
                new[] { HatReward, Hourglass },
                new[] { HatReward, Deathcap, Hourglass },
                new[] { HatReward, Deathcap, Rod, Rod },
                new[] { HatReward, Hourglass, Rod }
            };
            foreach (int[] bag in rewarded) {
                got = Next(q, bag);
                Check(!IsHatFamily(got), "已有228002仍回购 " + got + " " + ShowBag(bag));
            }
            Snapshot plain = Shop("拉克丝");
            got = Next(plain, Deathcap);
            Check(got != NameOf(Hourglass), "无任务也把中娅当任务补装 " + got);
        }

        static void HatBlockedAndFullBag() {
            Snapshot q = Shop("拉克丝", HatQuest);
            Expect(q, new[] { Deathcap, Rod, 2420, Rod, Rod, Rod }, Hourglass, "满栏有一补一（已有死亡之帽）");
            Expect(q, new[] { Hourglass, Rod, Rod, Rod, Rod, Rod }, Deathcap, "满栏有一补一（已有中娅）");
            string got = Next(q, Deathcap, 1036, 1036, 1036, 1036, 1036);
            Check(got != NameOf(Hourglass), "满栏无可用材料不应补中娅 " + got);
            got = Next(q, Hourglass, 1036, 1036, 1036, 1036, 1036);
            Check(got != NameOf(Deathcap), "满栏无可用材料不应补死亡之帽 " + got);
            Expect(q, new[] { Deathcap, Rod, 1036, 1036, 1036, 1036 }, Hourglass, "满栏有可消耗材料仍补中娅");
            Expect(q, new[] { Hourglass, Rod, 1036, 1036, 1036, 1036 }, Deathcap, "满栏有可消耗材料仍补死亡之帽");
            int[][] rewarded = {
                new[] { HatReward, Deathcap, Rod, 2420, Rod, Rod },
                new[] { HatReward, Hourglass, Rod, Rod, Rod, Rod },
                new[] { HatReward, Rod, 2420, Rod, Rod, Rod }
            };
            foreach (int[] bag in rewarded) {
                got = Next(q, bag);
                Check(!IsHatFamily(got), "满栏已有228002仍回购 " + got + " " + ShowBag(bag));
            }
        }

        static void HatVariants() {
            Snapshot q = Shop("拉克丝", HatQuest);
            ExpectVariant(q, new[] { Deathcap, 221058, 2420, 1036, 1036, 1036 }, Hourglass, "异图大棒不抵中娅配方");
            ExpectVariant(q, new[] { Deathcap, Rod, 773191, 1036, 1036, 1036 }, Hourglass, "异图护臂不抵中娅配方");
            ExpectVariant(q, new[] { Hourglass, 221058, Rod, 1036, 1036, 1036 }, Deathcap, "异图大棒不抵死亡之帽第二根");
            ExpectVariant(q, new[] { Hourglass, 221058 }, Deathcap, "异图大棒单件不抵死亡之帽材料");
        }

        // 构造各英雄的齐件背包，确认职业默认路线不覆盖只差最后一件的任务。
        static void FinalPieces() {
            int combinations = 0;
            foreach (var hero in GameData.Heroes.Values.Distinct()) {
                foreach (int id in Hydras) {
                    var parts = GameData.Items[id].From;
                    var bag = Hydras.Where(other => other != id).Concat(parts).ToArray();
                    Expect(Shop(hero.Alias, HydraQuest), bag, id, hero.Alias + " 补最后一件九头蛇");
                    combinations++;
                }
                foreach (int id in new[] { Deathcap, Hourglass, 3068, 6664 }) {
                    int other = id == Deathcap ? Hourglass : id == Hourglass ? Deathcap : id == 3068 ? 6664 : 3068;
                    string quest = id == Deathcap || id == Hourglass ? HatQuest : "艾卡西亚的陷落";
                    Expect(Shop(hero.Alias, quest), new[] { other }.Concat(GameData.Items[id].From).ToArray(), id, hero.Alias + " 补最后一件");
                    combinations++;
                }
            }
            Console.WriteLine("任务末件组合={0}", combinations);
        }

        public static void Run() {
            assertions = 0;
            FinalPieces();
            HydraPermutations();
            HydraConflicts();
            HydraTiamatCopies();
            HydraFullBag();
            HydraVariants();
            HatOneForOne();
            HatBlockedAndFullBag();
            HatVariants();
            Console.WriteLine("任务成装检查通过：断言={0}", assertions);
        }
    }
}
