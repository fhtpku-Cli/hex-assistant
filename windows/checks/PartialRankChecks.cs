using System;

namespace HexAssistant {
    // 独立核对部分加点：未知槽保留为 -1，只有所有 0..6 完整补全给出完全相同的评分时才允许评分。
    internal static class PartialRankChecks {
        static readonly string[] Cards = new string[] { "重型", "力量", "鞭挞", "厄运" };
        static readonly string[] Slots = new string[] { "Q", "W", "E", "R" };
        const int FullCount = 2401; // 7^4 个完整加点数组
        const int AllCount = 4096;  // 8^4 个输入数组，第 8 个符号表示未知 -1

        sealed class Scenario {
            public string Champion;
            public string Card;
            public int CardIndex;
            public string[] Chosen;

            public Scenario(string champion, int cardIndex, string[] chosen) {
                Champion = champion;
                CardIndex = cardIndex;
                Card = Cards[cardIndex];
                Chosen = chosen;
            }

            public string Label {
                get {
                    return Champion + "/" + Card + "/已选=" +
                        (Chosen.Length == 0 ? "无" : string.Join("+", Chosen));
                }
            }
        }

        static void Require(bool ok, string label) {
            if (!ok) throw new Exception("部分加点检查失败：" + label);
        }

        static string RankText(int[] ranks) {
            return "[" + ranks[0] + "," + ranks[1] + "," + ranks[2] + "," + ranks[3] + "]";
        }

        static bool Same(Rating a, Rating b) {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            return a.Value == b.Value && a.Floor == b.Floor &&
                a.Reason == b.Reason && a.Inactive == b.Inactive;
        }

        static string Show(Rating r) {
            if (r == null) return "null";
            return "{Value=" + r.Value + ",Floor=" + r.Floor +
                ",Reason=" + (r.Reason == null ? "null" : r.Reason) +
                ",Inactive=" + (r.Inactive ? "true" : "false") + "}";
        }

        static Snapshot State(Scenario sc) {
            var state = new Snapshot { Ready = true };
            state.Player = new Player { Champion = sc.Champion, Level = 6 };
            state.Chosen = sc.Chosen;
            return state;
        }

        static bool Has(string[] chosen, string name) {
            return Array.IndexOf(chosen, name) >= 0;
        }

        // 完整加点的独立期望，防止“完整与部分一起返回 null”也能让差分检查自洽。
        static Rating Expected(Scenario sc, int[] ranks) {
            string slot = Slots[sc.CardIndex];
            int points = ranks[sc.CardIndex];
            if (sc.CardIndex == 3 && Has(sc.Chosen, "回归基本功"))
                return new Rating { Value = 5, Floor = 5, Reason = "大招已被封印", Inactive = true };
            if (points == 0)
                return new Rating { Value = 53, Floor = 24, Reason = slot + "还没学，暂时吃不到强化", Inactive = false };
            if (sc.CardIndex == 3)
                return new Rating { Value = 80, Floor = 63, Reason = "大招获得急速，团战回转更快", Inactive = false };
            if (sc.CardIndex == 0 && sc.Champion == "Rell" && Has(sc.Chosen, "吞噬灵魂"))
                return new Rating { Value = 91, Floor = 79, Reason = "Q转好更快，眩晕继续叠血", Inactive = false };
            // 基础技能的“主升”只和 Q/W/E 比较；R 的等级不参与该判断。
            int highest = Math.Max(ranks[0], Math.Max(ranks[1], ranks[2]));
            if (points >= 3 && points >= highest)
                return new Rating { Value = 85, Floor = 76, Reason = slot + "已投入多级，强化并缩短冷却", Inactive = false };
            return new Rating { Value = 65, Floor = 52, Reason = slot + "获得急速，收益看使用频率", Inactive = false };
        }

        static Rating[] CompleteTable(Scenario sc, Snapshot state) {
            var table = new Rating[FullCount];
            int[] ranks = new int[4];
            for (int code = 0; code < FullCount; ++code) {
                int value = code;
                for (int i = 3; i >= 0; --i) {
                    ranks[i] = value % 7;
                    value /= 7;
                }
                state.Player.AbilityRanks = ranks;
                Rating actual = Synergy.Rate(state, sc.Card);
                Rating expected = Expected(sc, ranks);
                Require(actual != null && Same(actual, expected),
                    sc.Label + " 完整加点 " + RankText(ranks) + " 期望=" + Show(expected) +
                    " 实际=" + Show(actual));
                table[code] = actual;
                ranks = new int[4]; // 下一次重新编码，避免向评分方暴露可被修改的同一数组。
            }
            return table;
        }

        static void Check(Scenario sc, Snapshot state, Rating[] complete, int[] input) {
            int unknown = 0;
            for (int i = 0; i < 4; ++i) {
                if (input[i] == -1) ++unknown;
            }

            int combinations = 1;
            for (int i = 0; i < unknown; ++i) combinations *= 7;
            Rating expected = null;
            bool allEqual = true;

            // 完整补全的所有结果直接取已由 Synergy.Rate 验证过的缓存，避免重复评价同一完整数组。
            for (int choice = 0; choice < combinations; ++choice) {
                int rest = choice;
                int code = 0;
                for (int i = 0; i < 4; ++i) {
                    code *= 7;
                    if (input[i] == -1) {
                        code += rest % 7;
                        rest /= 7;
                    } else {
                        code += input[i];
                    }
                }
                Rating r = complete[code];
                if (choice == 0) expected = r;
                else if (!Same(expected, r)) allEqual = false;
            }

            state.Player.AbilityRanks = input;
            Rating actual = Synergy.Rate(state, sc.Card);
            string label = sc.Label + " 部分加点 " + RankText(input);
            if (allEqual && expected != null) {
                Require(actual != null && Same(actual, expected),
                    label + " 所有完整补全一致，期望=" + Show(expected) + "，实际=" + Show(actual));
            } else {
                Require(actual == null,
                    label + " 的完整补全评分不一致，部分输入不得评分，实际=" + Show(actual));
            }
        }

        static void Sweep(Scenario sc) {
            var state = State(sc);
            Rating[] complete = CompleteTable(sc, state);
            int partial = 0;
            var input = new int[4];
            for (int encoded = 0; encoded < AllCount; ++encoded) {
                int value = encoded;
                bool hasUnknown = false;
                for (int i = 3; i >= 0; --i) {
                    int digit = value % 8;
                    value /= 8;
                    if (digit == 7) {
                        input[i] = -1;
                        hasUnknown = true;
                    } else {
                        input[i] = digit;
                    }
                }
                if (!hasUnknown) continue;
                Check(sc, state, complete, input);
                ++partial;
            }
            Require(partial == AllCount - FullCount, sc.Label + " 应穷举全部含未知槽的数组");
        }

        public static void Run() {
            // 先确认四个技能卡确实依次绑定 Q/W/E/R，避免用错测试对象。
            for (int i = 0; i < 4; ++i) {
                AugInfo info = GameData.Augments[Cards[i]];
                Require(info.Key == "GoH_PentakillAug_" + Slots[i] &&
                    info.Text.StartsWith(Slots[i] + "技能", StringComparison.Ordinal),
                    "技能卡绑定错误：" + Cards[i]);
            }

            var none = new string[0];
            var soul = new string[] { "吞噬灵魂" };
            var seal = new string[] { "回归基本功" };
            var both = new string[] { "吞噬灵魂", "回归基本功" };
            var scenarios = new System.Collections.Generic.List<Scenario>();

            // 两个英雄的四张技能卡：无已选项、仅封印大招；外加芮尔 Q 的吞噬灵魂及组合已选。
            foreach (string champion in new string[] { "Rell", "Leona" }) {
                for (int i = 0; i < 4; ++i) scenarios.Add(new Scenario(champion, i, none));
                for (int i = 0; i < 4; ++i) scenarios.Add(new Scenario(champion, i, seal));
            }
            for (int i = 0; i < 4; ++i) scenarios.Add(new Scenario("Rell", i, soul));
            for (int i = 0; i < 4; ++i) scenarios.Add(new Scenario("Rell", i, both));

            foreach (Scenario sc in scenarios) Sweep(sc);
            Console.WriteLine("四个技能槽：场景={0} 完整={1} 部分={2}",scenarios.Count,scenarios.Count*FullCount,scenarios.Count*(AllCount-FullCount));
        }
    }
}
