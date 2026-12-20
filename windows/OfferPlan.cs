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
            return Plan(s, pool, null, rate);
        }

        public static Advice BySlot(Snapshot s, string[][] pools) {
            return BySlot(s, pools, Synergy.Rate);
        }

        internal static Advice BySlot(Snapshot s, string[][] pools, Func<Snapshot, string, Rating> rate) {
            return Plan(s, null, pools, rate);
        }

        static string NextTier(string tier) {
            return tier == "银色" ? "金色" : tier == "金色" ? "棱彩" : null;
        }

        static bool ValidCounters(Frame frame, int count, out bool partial) {
            bool valid = frame.Remaining >= -1 && frame.CanReroll != null && frame.CanReroll.Length == count
                && (frame.Golden == null || frame.Golden.Length == count)
                && (frame.SlotRemaining == null || frame.SlotRemaining.Length == count);
            partial = false;
            if (valid && frame.SlotRemaining != null) {
                for (int i = 0; i < count; i++) {
                    if (frame.SlotRemaining[i] >= 0) continue;
                    if (partial || frame.SlotRemaining[i] != -1 || frame.CanReroll[i] || frame.Golden == null) {
                        valid = false;
                        break;
                    }
                    partial = true;
                }
            }
            // 两种计数同时出现时，无法判断是否共用额度。
            if (frame.SlotRemaining != null && frame.Remaining >= 0) valid = false;
            return valid;
        }

        static bool SameTier(Frame frame) {
            return KnownTier(frame.Tier) && frame.Names.All(n => GameData.Augments[n].Tier == frame.Tier);
        }

        // 只在已确认的牌面上调用。只见按钮、没有可用次数或共享品质不明时，
        // 查询结果不可能改变建议，不应占住下一排的查询机会。
        internal static bool CanQuery(Snapshot state) {
            if (state == null || !state.Ready || state.Phase != Phase.Cards) return false;
            var frame = state.Current;
            int count = frame.Names.Length;
            bool partial;
            if (!ValidCounters(frame, count, out partial)) return false;
            if (frame.SlotRemaining == null && frame.Golden == null && !SameTier(frame)) return false;
            for (int i = 0; i < count; i++) {
                int remaining = frame.SlotRemaining == null ? frame.Remaining : frame.SlotRemaining[i];
                if (frame.CanReroll[i] && remaining > 0) return true;
            }
            return false;
        }

        static Advice Plan(Snapshot s, string[] pool, string[][] pools, Func<Snapshot, string, Rating> rate) {
            if (s == null || !s.Ready || s.Phase != Phase.Cards || s.Current == null ||
                s.Current.Phase != Phase.Cards || s.Player == null || s.Player.Items == null ||
                String.IsNullOrWhiteSpace(s.Player.Champion) || s.Chosen == null ||
                s.Player.ExpectedPicks != s.Chosen.Length) return new Advice();

            var frame = s.Current;
            var names = frame.Names;
            // 音乐大师会给四张候选；只接受三或四张，其他数量无法确认面板而隐藏。
            if (names == null || (names.Length != 3 && names.Length != 4)) return new Advice();
            var excluded = new HashSet<string>();
            foreach (string name in s.Chosen.Concat(names)) {
                if (String.IsNullOrWhiteSpace(name) || !excluded.Add(name) ||
                    !GameData.Augments.ContainsKey(name)) return new Advice();
            }
            var scores = names.Select(n => rate(s, n)).ToArray();
            if (!scores.All(Valid)) return new Advice();

            bool separate = frame.SlotRemaining != null || frame.Golden != null;
            int count = names.Length;
            bool partial;
            bool valid = ValidCounters(frame,count,out partial);
            Func<int,int> left = i => frame.SlotRemaining == null ? frame.Remaining : frame.SlotRemaining[i];
            var slots = Enumerable.Range(0, names.Length);
            // 等价项优先保留锁定槽位，避免仅因界面顺序不同而浪费唯一可换的槽。
            Func<int,bool> available = i => valid && frame.CanReroll[i] && left(i) != 0;
            int best = slots.Where(i => !scores[i].Inactive).OrderByDescending(i => scores[i].Value).ThenByDescending(i => scores[i].Floor)
                .ThenBy(available).ThenBy(i => names[i], StringComparer.Ordinal).DefaultIfEmpty(-1).First();
            // 整排都无法触发时，不选在场牌。只有查到值得刷的目标才展示。
            int bestValue = best < 0 ? 0 : scores[best].Value;
            int safe = slots.Where(i => !scores[i].Inactive && scores[i].Value >= 70 && bestValue - scores[i].Value <= 20)
                .OrderByDescending(i => scores[i].Floor).ThenByDescending(i => scores[i].Value).ThenBy(available)
                .ThenBy(i => names[i], StringComparer.Ordinal).DefaultIfEmpty(-1).First();
            // 先选最稳者，避免为凑分差推荐被另一张全面超过的卡。
            if (safe >= 0 && !IsAlternative(scores[best], scores[safe])) safe = -1;
            var tips = slots.Select(i => new Tip {
                Title = names[i], Reason = scores[i].Reason, Highlight = i == best || i == safe,
                Label = scores[i].Inactive ? "不适合" : i == best ? (safe < 0 ? "推荐" : "上限") : i == safe ? "稳健" : "备选"
            }).ToArray();
            var advice = new Advice();
            if (best >= 0) advice.Tips = tips;
            if ((!separate || valid) && slots.All(i => left(i) == 0)) {
                if (best >= 0) advice.Refresh = "刷新已用完";
                return advice;
            }
            if (!valid) return advice;
            // 逐槽证据只匹配逐槽池。旧接口仅接受已核实的同品质共享池。
            if (separate ? pools == null || pools.Length != count
                : pool == null || !SameTier(frame))
                return advice;
            HeroInfo hero;
            if (frame.Seen == null || !GameData.Heroes.TryGetValue(s.Player.Champion, out hero)) return advice;
            foreach (var seen in frame.Seen) {
                if (String.IsNullOrWhiteSpace(seen) || !GameData.Augments.ContainsKey(seen)) return advice;
                excluded.Add(seen);
            }

            // 评分可以跨槽复用，入池资格不可以。只考虑下一次操作，保留所有推荐项。
            var cache = new Dictionary<string, Rating>();
            int swap = -1, bestGain = -1, bestCushion = -1;
            string target = null;
            int replacement = -1;
            // 未知栏可能存在更好的机会，只能就已证实的栏给出正向建议。
            bool complete = !partial, considered = false;
            foreach (int i in slots) {
                if (!available(i) || left(i) <= 0) continue;
                // 独立池的机会不同，仅在另一槽能完整保留同分、同保底的推荐时考虑换掉原槽。
                int keep = -1;
                if (tips[i].Highlight) {
                    if (!separate) continue;
                    keep = slots.Where(j => !tips[j].Highlight && !scores[j].Inactive && scores[j].Value == scores[i].Value &&
                        scores[j].Floor == scores[i].Floor).OrderBy(available)
                        .ThenBy(j => names[j], StringComparer.Ordinal).DefaultIfEmpty(-1).First();
                    if (keep < 0) continue;
                }
                var candidates = separate ? pools[i] : pool;
                string tier = GameData.Augments[names[i]].Tier;
                bool upgrade = frame.Golden != null && frame.Golden[i];
                if (upgrade) tier = NextTier(tier);
                if (!KnownTier(tier) || candidates == null || candidates.Length == 0) {
                    complete = false;
                    continue;
                }
                // 失去一张可用牌的代价，以剩下某一张能同时保住的上限与保底计算。
                // 一项更高不抵消另一项的损失。整排都失效时没有需要保留的收益。
                int loss = scores[i].Inactive ? 0 : slots.Where(j => j != i && !scores[j].Inactive)
                    .Min(j => Math.Max(0, scores[i].Value - scores[j].Value) + Math.Max(0, scores[i].Floor - scores[j].Floor));
                int gap = bestValue - scores[i].Value;
                int cost = loss == 0 ? 0 : loss + Math.Max(0, 10 - gap);
                // 升阶标记只证明下一刷。剩余刷新数不能证明有多次升阶机会。
                int margin = upgrade || left(i) == 1 ? 15 : left(i) == 2 ? 10 : 7;
                bool scored = false, known = true;
                int required = Math.Max(70,bestValue + margin + cost);
                string local = null;
                int lowest = 101;
                foreach (var name in candidates) {
                    // 保守排除已见项不能证明它不会再次出现，也不能提高该栏的最低收益。
                    if (name != null && excluded.Contains(name)) {
                        known=false;
                        // 已经离场且未选的候选可能再次出现，不能用剩下的弱项得出“不刷”。
                        if (!names.Contains(name) && !s.Chosen.Contains(name)) complete=false;
                        continue;
                    }
                    AugInfo info;
                    if (String.IsNullOrWhiteSpace(name) || !GameData.Augments.TryGetValue(name, out info) || info.Tier != tier) {
                        known = complete = false;
                        continue;
                    }
                    // 已经出现的牌按实际内容评估。未来目标若与英雄排除标签相交，
                    // 不用它建议追刷，也不按删去它后的结果断言不刷或整栏都有收益。
                    // 16.24 五杀乐队说明仅在18级提到大招，更早时不主动建议追刷。
                    // 达到等级也不能自行将厄运加入池中。
                    if ((hero.ExcludedTags & info.Tags) != 0 ||
                        (info.Key == "GoH_PentakillAug_R" && s.Player.Level < 18)) {
                        known = complete = false;
                        continue;
                    }
                    Rating candidate;
                    if (!cache.TryGetValue(name, out candidate)) cache[name] = candidate = rate(s, name);
                    if (!Valid(candidate)) { known = complete = false; continue; }
                    scored = true;
                    lowest = Math.Min(lowest,candidate.Value);
                    if (candidate.Inactive || candidate.Value < required) continue;
                    if (local != null) {
                        int order = candidate.Value.CompareTo(cache[local].Value);
                        if (order == 0) order = candidate.Floor.CompareTo(cache[local].Floor);
                        if (order == 0) order = String.CompareOrdinal(local,name);
                        if (order <= 0) continue;
                    }
                    local = name;
                }
                considered |= scored;
                complete &= scored;
                if (local == null) continue;
                // 上限和目标保底相同才比较整栏。只认可每种结果都能达到本次门槛的优势。
                // 不计票、不平均，不从目标数量推断概率。
                int cushion = known && lowest >= required ? lowest-required : -1;
                int gain = cache[local].Value - bestValue - margin - cost;
                if (swap >= 0) {
                    int order = gain.CompareTo(bestGain);
                    if (order == 0) order = cache[local].Floor.CompareTo(cache[target].Floor);
                    if (order == 0) order = cushion.CompareTo(bestCushion);
                    if (order == 0) order = scores[swap].Value.CompareTo(scores[i].Value);
                    if (order == 0) order = tips[swap].Highlight.CompareTo(tips[i].Highlight);
                    if (order == 0) order = String.CompareOrdinal(target, local);
                    if (order == 0) order = String.CompareOrdinal(names[swap], names[i]);
                    if (order <= 0) continue;
                }
                replacement = keep;
                swap = i;
                bestGain = gain;
                bestCushion = cushion;
                target = local;
            }
            if (swap >= 0) {
                advice.Tips = tips;
                if (replacement >= 0) {
                    tips[replacement].Highlight = true;
                    tips[replacement].Label = tips[swap].Label;
                    tips[swap].Highlight = false;
                }
                tips[swap].Label = "可刷新";
                bool upgrading = frame.Golden != null && frame.Golden[swap];
                string action = upgrading ? "升阶" : "刷新";
                advice.Refresh = (count == 3 ? "左中右"[swap].ToString() : "第" + (swap + 1)) + "栏" + action + "找" + target;
                string rest = (upgrading && left(swap) > 1 ? "，刷新余" : "，余") + left(swap) + "次";
                if (advice.Refresh.Length + rest.Length <= 26) advice.Refresh += rest;
            } else if (best >= 0 && complete && considered) {
                advice.Refresh = !separate && frame.Remaining == 1 ? "留住最后一次刷新" : "暂不刷新";
            }
            return advice;
        }

        // 两张都值得选，且上限与保底各自有明显优势时才双推。
        static bool IsAlternative(Rating best, Rating other) {
            return other.Floor >= 72 && other.Floor - best.Floor >= 12 && best.Value - other.Value >= 5;
        }
    }
}
