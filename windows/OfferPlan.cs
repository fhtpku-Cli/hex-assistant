using System;
using System.Collections.Generic;
using System.Linq;

namespace HexAssistant {
    public static class OfferPlan {
        public static Advice Cards(Snapshot s, string[] eligiblePool) {
            return Cards(s, eligiblePool, Synergy.Rate);
        }

        static bool Valid(Rating r) {
            return r != null && r.Value >= 0 && r.Value <= 100 && r.Floor >= 0 && r.Floor <= 100
                && !String.IsNullOrWhiteSpace(r.Reason);
        }

        static bool KnownTier(string tier) {
            return tier == "银色" || tier == "金色" || tier == "棱彩";
        }

        internal static Advice Cards(Snapshot s, string[] pool, Func<Snapshot, string, Rating> rate) {
            if (s == null || !s.Ready || s.Phase != Phase.Cards || s.Current == null ||
                s.Current.Phase != Phase.Cards || s.Player == null || s.Player.Items == null ||
                String.IsNullOrWhiteSpace(s.Player.Champion) || s.Chosen == null ||
                s.Player.ExpectedPicks != s.Chosen.Length) return new Advice();

            var frame = s.Current;
            var names = frame.Names;
            if (names == null || names.Length != 3) return new Advice();
            var excluded = new HashSet<string>();
            foreach (string name in s.Chosen.Concat(names)) {
                if (String.IsNullOrWhiteSpace(name) || !excluded.Add(name) ||
                    !GameData.Augments.ContainsKey(name)) return new Advice();
            }
            var scores = names.Select(n => rate(s, n)).ToArray();
            if (!scores.All(Valid)) return new Advice();

            var slots = Enumerable.Range(0, names.Length);
            // 等价项优先保留锁定槽位，避免仅因界面顺序不同而浪费唯一可换的槽。
            Func<int,bool> available = i => frame.CanReroll != null && frame.CanReroll.Length == 3 && frame.CanReroll[i];
            int best = slots.OrderByDescending(i => scores[i].Value).ThenByDescending(i => scores[i].Floor)
                .ThenBy(available).ThenBy(i => names[i], StringComparer.Ordinal).First();
            int safe = slots.Where(i => scores[i].Value >= 70 && scores[best].Value - scores[i].Value <= 20)
                .OrderByDescending(i => scores[i].Floor).ThenByDescending(i => scores[i].Value).ThenBy(available)
                .DefaultIfEmpty(-1).First();
            // 先选最稳者，避免为凑分差推荐被另一张全面超过的卡。
            if (safe >= 0 && !IsAlternative(scores[best], scores[safe])) safe = -1;
            var tips = slots.Select(i => new Tip {
                Title = names[i], Reason = scores[i].Reason, Highlight = i == best || i == safe,
                Label = i == best ? (safe < 0 ? "推荐" : "上限") : i == safe ? "稳健" : "备选"
            }).ToArray();
            var advice = new Advice { Tips = tips };
            if (frame.Remaining == 0) advice.Refresh = "刷新已用完";
            if (frame.Remaining <= 0 || pool == null || frame.CanReroll == null ||
                frame.CanReroll.Length != names.Length || !KnownTier(frame.Tier) || frame.Seen == null ||
                names.Any(n => GameData.Augments[n].Tier != frame.Tier) ||
                !slots.Any(i => !tips[i].Highlight && frame.CanReroll[i])) return advice;

            foreach (var seen in frame.Seen) {
                if (String.IsNullOrWhiteSpace(seen) || !GameData.Augments.ContainsKey(seen)) return advice;
                excluded.Add(seen);
            }
            // 仅查外部核实的本轮合法池。已见、已选、在场和同名重复项都不参与比较。
            string target = null;
            Rating upgrade = null;
            foreach (var name in pool) {
                AugInfo info;
                if (String.IsNullOrWhiteSpace(name) || !excluded.Add(name) ||
                    !GameData.Augments.TryGetValue(name, out info) || info.Tier != frame.Tier) continue;
                var candidate = rate(s, name);
                if (!Valid(candidate)) continue;
                if (upgrade == null || candidate.Value > upgrade.Value ||
                    (candidate.Value == upgrade.Value && candidate.Floor > upgrade.Floor)) {
                    upgrade = candidate;
                    target = name;
                }
            }
            if (upgrade == null) return advice;

            // 只建议下一次操作，保留两条已推荐路线。每次刷新后按新画面重新计算。
            int swap = -1, lowestCost = Int32.MaxValue;
            foreach (int i in slots) {
                if (tips[i].Highlight || !frame.CanReroll[i]) continue;
                int retainedFloor = slots.Where(j => j != i).Max(j => scores[j].Floor);
                int lostFloor = Math.Max(0, scores[i].Floor - retainedFloor);
                int gap = scores[best].Value - scores[i].Value;
                int cost = lostFloor + Math.Max(0, 10 - gap);
                if (cost < lowestCost || (cost == lowestCost && scores[i].Value < scores[swap].Value)) {
                    lowestCost = cost;
                    swap = i;
                }
            }
            if (swap < 0) return advice;
            int left = frame.Remaining;
            int margin = left == 1 ? 15 : left == 2 ? 10 : 7;
            // 启发式分差，不代表抽取概率。收益必须超过当前首选，并抵消放弃备选的代价。
            if (upgrade.Value >= 70 && upgrade.Value - scores[best].Value >= margin + lowestCost) {
                tips[swap].Label = "可刷新";
                advice.Refresh = "余" + left + "次，换掉" + names[swap] + "找" + target;
            } else {
                advice.Refresh = left == 1 ? "留住最后一次刷新" : "保留当前选择，暂不刷新";
            }
            return advice;
        }

        // 两张都值得选，且上限与保底各自有明显优势时才双推。
        static bool IsAlternative(Rating best, Rating other) {
            return other.Floor >= 72 && other.Floor - best.Floor >= 12 && best.Value - other.Value >= 5;
        }
    }
}
