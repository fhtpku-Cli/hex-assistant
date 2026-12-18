using System;
using System.Linq;

namespace HexAssistant {
    public static class OfferPlanChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new Exception("OfferPlan: " + message);
        }

        static Rating Score(int value, int floor) {
            return new Rating { Value = value, Floor = floor, Reason = "模拟机制" };
        }

        public static void Run() {
            // 只使用字典中的真实名字、品质，其余为可控的反事实输入。
            var n = GameData.Augments.Keys.Where(k => GameData.Augments[k].Tier == "金色")
                .OrderBy(k => k, StringComparer.Ordinal).Take(6).ToArray();
            string silver = GameData.Augments.Keys.First(k => GameData.Augments[k].Tier == "银色");
            var f = new Frame { Phase = Phase.Cards, Names = n.Take(3).ToArray(), Tier = "金色",
                Remaining = 2, Seen = new[] { n[4] }, CanReroll = new[] { true, true, true } };
            var s = new Snapshot { Phase = Phase.Cards, Ready = true, Current = f, Chosen = new[] { n[5] },
                Player = new Player { Champion = "芮尔", ExpectedPicks = 1, Level = 12 } };
            var pool = new[] { n[0], n[4], n[5], silver, null, "未核实强化", n[3], n[3] };
            var ratings = new[] { Score(75, 51), Score(62, 55), Score(52, 45), Score(87, 57) };
            int calls = 0;
            Func<Snapshot, string, Rating> rate = (state, name) => {
                int i = Array.IndexOf(n, name);
                Check(state == s && i >= 0 && i < ratings.Length, "排除项不应参与评分");
                if (i == 3) calls++;
                return ratings[i];
            };
            Func<Advice> run = () => OfferPlan.Cards(s, pool, rate);
            var a = run();
            Check(calls == 1 && a.Tips[2].Label == "可刷新" && a.Refresh.Contains(n[3]) &&
                a.Tips.Count(t => t.Highlight) == 1 && a.Tips[0].Highlight, "按槽保留首选，池中去重");
            f.Remaining = 1;
            Check(run().Tips.All(t => t.Label != "可刷新"), "最后一次不为小幅提升消耗");
            f.Remaining = 2;
            f.CanReroll[2] = false;
            Check(run().Tips.All(t => t.Label != "可刷新"), "唯一可换备选有保底价值，应保留");
            ratings[1] = Score(62, 40);
            Check(run().Tips[1].Label == "可刷新", "低分槽锁定时可换另一槽");
            ratings[1] = Score(70, 78);
            a = run();
            Check(a.Tips[1].Label == "稳健" && a.Tips[0].Label == "上限" &&
                a.Tips.Count(t => t.Highlight) == 2 && a.Refresh == "", "保留真正互补的两张卡");
            ratings[1] = Score(74, 78);
            Check(run().Tips.Count(t => t.Highlight) == 1, "上限太接近不强推两张");
            ratings[2] = Score(70, 75);
            Check(run().Tips.Count(t => t.Highlight) == 1, "不为凑分差推荐全面落后的卡");
            ratings[2] = Score(52, 45);
            ratings[1] = Score(65, 85);
            Check(run().Tips.Count(t => t.Highlight) == 1, "稳健但综合价值低不双推");
            f.CanReroll[2] = true;
            Check(OfferPlan.Cards(s, null, rate).Refresh == "", "没有池证据不找卡");
            f.Tier = "";
            Check(run().Refresh == "", "未知品质不找卡");
            f.Tier = "金色";
            f.CanReroll = null;
            Check(run().Refresh == "", "未知位置不找卡");
            f.CanReroll = new[] { true, true, true };
            f.Remaining = -1;
            Check(run().Refresh == "", "未知次数不找卡");
            f.Remaining = 0;
            Check(run().Refresh == "刷新已用完", "无次数不找卡");
            f.Remaining = 2;
            ratings[3] = null;
            Check(run().Refresh == "", "池中无可评分目标");
            ratings[2] = null;
            Check(run().Tips.Length == 0, "在场评分不全时隐藏");
            ratings[2] = Score(52, 45);
            ratings[0] = ratings[1] = ratings[2] = Score(41, 34);
            ratings[3] = Score(79,78);
            f.CanReroll = new[] { true, false, false };
            f.Remaining = 1;
            Check(run().Tips[0].Label == "可刷新", "并列时只可刷首槽也可保留其余同分项");
            f.Names[2] = n[5];
            Check(run().Tips.Length == 0, "已选与候选矛盾时隐藏");
        }
    }
}
