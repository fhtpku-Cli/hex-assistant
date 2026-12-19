using System;

namespace HexAssistant {
    // 16.24 保持坚定：详述确认非第一项补 20 护甲和魔抗。这里只验证离线逻辑。
    internal static class TitanChecks {
        const string Target = "保持坚定";
        static readonly string[] Entrances = { "潘朵拉的盒子", "质变：混沌", "质变：黄金阶", "质变：棱彩阶" };
        static int checks;

        static void Check(bool ok, string label) {
            checks++;
            if (!ok) throw new Exception("保持坚定：" + label);
        }

        static Snapshot State(string hero, params string[] chosen) {
            return new Snapshot {
                Ready = true, FirstPickObserved = false, Phase = Phase.Cards, Chosen = chosen,
                Current = new Frame { Phase = Phase.Cards },
                Player = new Player { Champion = hero, Level = 9, ExpectedPicks = chosen.Length }
            };
        }

        static Rating Valid(Snapshot s, string label) {
            Rating r = Synergy.Rate(s, Target);
            Check(r != null && !r.Inactive, label + " 应有有效评分");
            Check(r.Floor >= 0 && r.Value <= 100 && r.Floor <= r.Value, label + " 两列应在 0..100 且 Floor<=Value");
            Check(!String.IsNullOrWhiteSpace(r.Reason), label + " 须有理由");
            return r;
        }

        static bool Claims20(Rating r) {
            return r != null && r.Reason != null && r.Reason.Contains("20");
        }

        static Rating First(string hero, int[] items, string label) {
            Snapshot s = State(hero);
            s.FirstPickObserved = true;
            s.Player.Items = items;
            Rating r = Valid(s, label + " 首选");
            Check(!Claims20(r), label + " 首选不应声称 20");
            return r;
        }

        static void Growth(string hero, int[] items, string label, params string[] chosen) {
            Rating plain = First(hero, items, label);

            Snapshot zero = State(hero);
            zero.Player.Items = items;
            Rating zeroRating = Valid(zero, label + " 未观察首选的空名单");
            Check(zeroRating.Value == plain.Value && zeroRating.Floor == plain.Floor,
                label + " 未观察首选时，空名单仍应是普通分");

            Snapshot s = State(hero, chosen);
            s.Player.Items = items;
            // 重连或缺历史时没有首选标记，但已选名单与赛程一致也应给即时双抗。
            Rating r = Valid(s, label + " 已选后未观察首选");
            Check(r.Reason.Contains("20") && r.Reason.Contains("护甲") && r.Reason.Contains("魔抗"),
                label + " 已选后理由须写明 20、护甲和魔抗");
            Check(r.Value > plain.Value, label + " 已选后 Value 应高于首选");
            Check(r.Floor > plain.Floor, label + " 已选后保底 Floor 应高于首选");

            s.FirstPickObserved = true;
            Rating observed = Valid(s, label + " 已选后已观察首选");
            Check(observed.Value == r.Value && observed.Floor == r.Floor && observed.Reason == r.Reason,
                label + " FirstPickObserved 不应改变已选后的评分");
        }

        // 破坏任一资格字段后只能回到普通评分，或由上层判为不可评分；不能声称 20。
        static void Reject(string hero, int[] items, string label, Action<Snapshot> mutate) {
            Snapshot s = State(hero, "全心为你");
            s.Player.Items = items;
            mutate(s);
            Rating actual = Synergy.Rate(s, Target);
            Check(actual == null || !Claims20(actual), label + " 不应声称 20");
            if (actual == null) return;
            Rating plain = First(hero, items, label + " 普通对照");
            Check(actual.Value == plain.Value && actual.Floor == plain.Floor && actual.Reason == plain.Reason,
                label + " 资格不全应回到普通评分");
        }

        static void Rejects(string hero) {
            int[] none = new int[0];
            Reject(hero, none, "尚未就绪", s => s.Ready = false);
            Reject(hero, none, "快照阶段为已选", s => s.Phase = Phase.Chosen);
            Reject(hero, none, "快照阶段为商店", s => s.Phase = Phase.Shop);
            Reject(hero, none, "快照阶段为安静", s => s.Phase = Phase.Quiet);
            Reject(hero, none, "当前画面缺失", s => s.Current = null);
            Reject(hero, none, "当前画面不是候选牌", s => s.Current.Phase = Phase.Chosen);
            Reject(hero, none, "当前画面为商店", s => s.Current.Phase = Phase.Shop);
            Reject(hero, none, "当前画面为安静", s => s.Current.Phase = Phase.Quiet);
            Reject(hero, none, "空栏", s => { s.Chosen = new string[0]; s.Player.ExpectedPicks = 0; });
            Reject(hero, none, "空栏却称已选一张", s => { s.Chosen = new string[0]; s.Player.ExpectedPicks = 1; });
            Reject(hero, none, "预期张数为零", s => s.Player.ExpectedPicks = 0);
            Reject(hero, none, "预期张数为二", s => s.Player.ExpectedPicks = 2);
            Reject(hero, none, "预期张数为负", s => s.Player.ExpectedPicks = -1);
            Reject(hero, none, "已选两张但预期一张", s => { s.Chosen = new[] { "全心为你", "家园卫士" }; s.Player.ExpectedPicks = 1; });
            Reject(hero, none, "已选两张且预期三张", s => { s.Chosen = new[] { "全心为你", "家园卫士" }; s.Player.ExpectedPicks = 3; });
            Reject(hero, none, "已选两张且无预期", s => { s.Chosen = new[] { "全心为你", "家园卫士" }; s.Player.ExpectedPicks = -1; });
            Reject(hero, none, "名单缺失", s => s.Chosen = null);
            Reject(hero, none, "未知强化", s => s.Chosen = new[] { "并不存在的强化" });
            Reject(hero, none, "两张中含未知强化", s => { s.Chosen = new[] { "全心为你", "并不存在的强化" }; s.Player.ExpectedPicks = 2; });
            Reject(hero, none, "重复同一张", s => { s.Chosen = new[] { "全心为你", "全心为你" }; s.Player.ExpectedPicks = 2; });
            Reject(hero, none, "重复同一张却预期一张", s => { s.Chosen = new[] { "全心为你", "全心为你" }; s.Player.ExpectedPicks = 1; });
            Reject(hero, none, "含空条目", s => { s.Chosen = new string[] { "全心为你", null }; s.Player.ExpectedPicks = 2; });
            Reject(hero, none, "含空白条目", s => { s.Chosen = new string[] { "全心为你", "  " }; s.Player.ExpectedPicks = 2; });
            Reject(hero, none, "候选已在自己名单", s => { s.Chosen = new[] { Target }; s.Player.ExpectedPicks = 1; });
            Reject(hero, none, "等级不能补名单", s => { s.Chosen = new string[0]; s.Player.ExpectedPicks = 0; s.Player.Level = 18; });

            foreach (string entry in Entrances) {
                string grant = entry;
                Check(RoundTracker.GrantFor(grant) != RandomGrant.None, "入口牌应是非普通入口：" + grant);
                Reject(hero, none, "随机入口单独作名单：" + grant,
                    s => { s.Chosen = new[] { grant }; s.Player.ExpectedPicks = 1; });
                Reject(hero, none, "普通牌混入随机入口：" + grant,
                    s => { s.Chosen = new[] { "全心为你", grant }; s.Player.ExpectedPicks = 2; });
                Reject(hero, none, "随机入口后接普通牌：" + grant,
                    s => { s.Chosen = new[] { grant, "全心为你", "家园卫士" }; s.Player.ExpectedPicks = 3; });
                Reject(hero, none, "随机入口排在最后：" + grant,
                    s => { s.Chosen = new[] { "全心为你", "家园卫士", grant }; s.Player.ExpectedPicks = 3; });
            }

            // Synergy 会先拒绝同名候选；直接调技能评分时也不能把候选自己当已选证据。
            Snapshot own = State(hero, Target);
            Rating direct = SkillEffects.Rate(own, Target);
            Check(direct != null && !direct.Inactive && !Claims20(direct), hero + " 名单含同名候选时直接评分也不能声称 20");
        }

        static Tip TitanTip(Snapshot s, string label) {
            s.Current.Names = new[] { Target, "家园卫士", "超强大脑" };
            Advice advice = OfferPlan.Cards(s, null);
            Check(advice != null && advice.Tips != null, label + " 应给出候选建议");
            foreach (Tip tip in advice.Tips) {
                if (tip.Title == Target) return tip;
            }
            Check(false, label + " 应列出保持坚定的候选说明");
            return null;
        }

        public static void Run() {
            checks = 0;
            int[] none = new int[0];

            Check(GameData.Augments[Target].Key == "TitansPulse", "保持坚定的键应为 TitansPulse");
            Check(GameData.Augments[Target].LaterResists == 20, "保持坚定详述确认非首项补 20 护甲和魔抗");
            Check(GameData.Augments[Target].SecondBonus == 0, "保持坚定适用于非首项，不能限于第二项");
            int later = 0;
            foreach (AugInfo info in GameData.Augments.Values) {
                if (info.LaterResists <= 0) continue;
                later++;
                Check(info.Name == Target && info.LaterResists == 20, "只有保持坚定可记 20 双抗：" + info.Name);
            }
            Check(later == 1, "全表应只有一条已核实的非首项双抗");

            Growth("Leona", none, "蕾欧娜无装备", "全心为你");
            Growth("Lux", none, "拉克丝无装备", "全心为你");
            Growth("Lux", none, "拉克丝已有两张", "全心为你", "家园卫士");
            Growth("Leona", none, "蕾欧娜已有三张", "全心为你", "家园卫士", "超强大脑");
            Growth("Ashe", new[] { 3084 }, "艾希已出心之钢", "全心为你");
            Growth("Ashe", new[] { 3083 }, "艾希已有狂徒铠甲", "全心为你");
            Rejects("Lux");

            Snapshot laterCards = State("Lux", "全心为你");
            Tip yes = TitanTip(laterCards, "拉克丝已选一张的候选贴条");
            Check(yes.Reason != null && yes.Reason.Contains("20") && yes.Reason.Contains("护甲") && yes.Reason.Contains("魔抗"),
                "候选贴条的理由应显示 20 护甲和魔抗");

            Snapshot firstCards = State("Lux");
            firstCards.FirstPickObserved = true;
            Tip firstTip = TitanTip(firstCards, "拉克丝首选的候选贴条");
            Check(!firstTip.Reason.Contains("20"), "首选候选贴条不应声称 20");

            Snapshot randomCards = State("Lux", "潘朵拉的盒子");
            Tip randomTip = TitanTip(randomCards, "随机入口后的候选贴条");
            Check(!randomTip.Reason.Contains("20"), "随机入口后的候选贴条不应声称 20");

            Console.WriteLine("保持坚定：{0} 项断言通过（数据、首选与非首项评分、随机入口与不可靠名单、候选贴条）", checks);
        }
    }
}
