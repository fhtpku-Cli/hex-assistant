using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 质变追加实际奖励，盒子替换整套。被选中的入口卡不能充当随机结果。
    internal enum RandomGrant { None, Box, Gold, Prismatic, Chaos }
    // 输入为同一采样时刻的证据。时间戳使用单调毫秒，切换时间源前调用 Reset。
    public sealed class RoundTracker {
        private const long MaxGapMs = 2000;
        private long last = -1;
        private string session, champion;
        private Snapshot previous;
        // 仅用于排除已见目标。中间独立画面不能作为一次确认。
        private Snapshot interruptedRow;
        private string[] interruptedOwned;
        // 只记住相邻两帧之间的唯一差异。数值只用于排除真实变化，不传给建议层。
        private int missingSlot = -1, observedDigit;
        private long pairStart;
        private string[] previousOwned;
        private int previousCount = -1, minimumCount;
        private bool following;
        private readonly List<string> seen = new List<string>();
        private readonly HashSet<string> rewarded = new HashSet<string>();
        // 冲突后仅用旧记录检查包含关系，不把旧记录交给推荐层。
        private string[] confirmed = new string[0];
        private bool paused, firstPickObserved;
        private bool markedOpening, titanResists;
        private RandomGrant waiting;
        // 单帧只增加限制。稳定后才允许用同排的普通棱彩排除混沌。
        private int chaosBase = -1;
        private string[] chaosRow;

        void ClearChaos() { chaosBase = -1; chaosRow = null; }

        // 暂时中断只撤销展示资格，不允许同一局的历史下限和已见集合倒退。
        public void Interrupt() {
            interruptedRow = null;
            interruptedOwned = null;
            previous = null;
            markedOpening = false;
            missingSlot = -1;
            previousOwned = null;
            previousCount = -1;
            paused = true;
        }

        // 连续多张独立画面只能逐步删去变化栏。原排和下一排必须各有完整的已选读数。
        internal void InterruptColumns(bool[] unchanged) {
            var row = interruptedRow ?? previous;
            var owned = interruptedOwned ?? previousOwned;
            Interrupt();
            if (row == null || owned == null || row.Phase != Phase.Cards || waiting != RandomGrant.None ||
                !owned.SequenceEqual(confirmed) || row.Current.Names.Contains("潘朵拉的盒子") ||
                unchanged.Length != row.Current.Names.Length || row.Current.Names.Intersect(owned).Any()) return;
            for (int i=0; i<unchanged.Length; i++) if (!unchanged[i]) row.Current.Names[i] = null;
            interruptedRow = row;
            interruptedOwned = owned;
        }

        public void Reset() {
            last = -1;
            session = champion = null;
            Interrupt();
            following = false;
            minimumCount = 0;
            firstPickObserved = titanResists = false;
            confirmed = new string[0];
            paused = false;
            waiting = RandomGrant.None;
            ClearChaos();
            seen.Clear();
            rewarded.Clear();
        }

        private static Snapshot Copy(Frame f, Player p) {
            return new Snapshot {
                Phase = f.Phase,
                Current = new Frame {
                    Phase = f.Phase, Tier = f.Tier ?? "", Remaining = f.Remaining, HasAvailableSlot = f.HasAvailableSlot,
                    Names = (f.Names ?? new string[0]).Select(n => (n ?? "").Trim()).ToArray(),
                    Anchors = f.Anchors == null ? new Rectangle[0] : (Rectangle[])f.Anchors.Clone(),
                    ButtonTones = f.ButtonTones == null ? null : (RerollTone[])f.ButtonTones.Clone(),
                    Golden = f.Golden == null ? null : (bool[])f.Golden.Clone(),
                    SlotRemaining = f.SlotRemaining == null ? null : (int[])f.SlotRemaining.Clone(),
                    CanReroll = f.CanReroll == null ? null : (bool[])f.CanReroll.Clone()
                },
                Player = new Player {
                    Session = p.Session, Champion = p.Champion, ExpectedPicks = p.ExpectedPicks,
                    AbilityRanks = p.AbilityRanks == null ? null : (int[])p.AbilityRanks.Clone(),
                    Resource = p.Resource, HighMana = p.HighMana,
                    SpellsKnown = p.SpellsKnown, HasFlash = p.HasFlash, HighHealth = p.HighHealth, HighPower = p.HighPower, HighHaste = p.HighHaste,
                    Level = p.Level, Gold = p.Gold, HasSnowball = p.HasSnowball, Items = p.Items == null ? new int[0] : (int[])p.Items.Clone()
                }
            };
        }

        // 查询方可能原地排序或筛选。只交出独立副本，避免反向改写已经确认的画面及构筑。
        internal static Snapshot PoolRequest(Snapshot state) {
            var copy = Copy(state.Current, state.Player);
            copy.Current.Seen = (string[])state.Current.Seen.Clone();
            copy.Chosen = (string[])state.Chosen.Clone();
            copy.RewardedQuests = (string[])state.RewardedQuests.Clone();
            copy.Ready = state.Ready;
            copy.FirstPickObserved = state.FirstPickObserved;
            copy.TitanResists = state.TitanResists;
            return copy;
        }

        internal static bool SameRequest(Snapshot a, Snapshot b) {
            return a.Phase == b.Phase && a.Ready == b.Ready && a.FirstPickObserved == b.FirstPickObserved && a.TitanResists == b.TitanResists
                && b.Current != null && b.Current.Names != null && b.Current.Anchors != null && SameRow(a,b)
                && a.Player.Gold == b.Player.Gold && EqualSlots(a.Chosen,b.Chosen)
                && EqualSlots(a.RewardedQuests,b.RewardedQuests) && EqualSlots(a.Current.Seen,b.Current.Seen)
                && EqualSlots(a.Current.CanReroll,b.Current.CanReroll)
                && EqualSlots(a.Current.ButtonTones,b.Current.ButtonTones) && EqualSlots(a.Current.SlotRemaining,b.Current.SlotRemaining);
        }

        static bool EqualSlots<T>(T[] x, T[] y) {
            return x == null ? y == null : y != null && x.SequenceEqual(y);
        }

        private static bool SameRow(Snapshot a, Snapshot b, bool compareShop = false) {
            var x = a.Current;
            var y = b.Current;
            return x.Phase == y.Phase && x.HasAvailableSlot == y.HasAvailableSlot && x.Tier == y.Tier && x.Remaining == y.Remaining
                && x.Names.SequenceEqual(y.Names) && x.Anchors.SequenceEqual(y.Anchors)
                && EqualSlots(x.Golden, y.Golden)
                && SameBuild(a.Player,b.Player,compareShop);
        }

        private static int OnlyMissingDigit(Frame a, Frame b) {
            if (b.Phase != Phase.Cards || b.Remaining != -1 || b.Golden == null ||
                a.SlotRemaining == null || b.SlotRemaining == null || a.CanReroll == null || b.CanReroll == null) return -1;
            int missing = -1;
            for (int i = 0; i < b.Names.Length; i++) {
                int x = a.SlotRemaining[i], y = b.SlotRemaining[i];
                if (x < -1 || y < -1 || x > 9 || y > 9 || a.CanReroll[i] != (x > 0) || b.CanReroll[i] != (y > 0)) return -1;
                if (x >= 0 && x == y) continue;
                if (missing >= 0 || (x == -1) == (y == -1)) return -1;
                missing = i;
            }
            return missing;
        }

        // 三帧须确认同一份已选。确认空名单可以用明确的零，正数不能代替名单。
        private bool Alternating(Frame a, Frame b, int slot, long at, long now) {
            int digit = Math.Max(a.SlotRemaining[slot],b.SlotRemaining[slot]);
            bool match = missingSlot == slot && observedDigit == digit && now - pairStart <= 750;
            pairStart = at;
            missingSlot = slot;
            observedDigit = digit;
            if (!match) return false;
            b.SlotRemaining[slot] = -1;
            b.CanReroll[slot] = false;
            return true;
        }

        // 仅在价格两侧且两份英雄、背包等信息已对齐时调用。名单未确认时保守重读。
        internal bool GoldChangesShop(Player a, Player b) {
            if (paused || waiting != RandomGrant.None) return true;
            return ItemPlan.WouldStartTear(a.Gold > b.Gold ? a : b, confirmed.Except(rewarded));
        }

        // 金币不参与选牌，商店按同一局的已选项和背包另行检查。
        internal static bool SameBuild(Player a, Player b, bool shop = false) {
            if (a == null || b == null || a.Session != b.Session || a.Champion != b.Champion ||
                a.HighHealth != b.HighHealth || a.HighPower != b.HighPower || a.Resource != b.Resource ||
                a.Level != b.Level || a.ExpectedPicks != b.ExpectedPicks || !EqualSlots(a.Items,b.Items)) return false;
            // 出装只看上述信息和已选名单。加点、召唤师技能、急速和法力上限仅参与选牌。
            return shop || (EqualSlots(a.AbilityRanks,b.AbilityRanks) && a.HighMana == b.HighMana &&
                a.HighHaste == b.HighHaste && a.SpellsKnown == b.SpellsKnown &&
                a.HasFlash == b.HasFlash && a.HasSnowball == b.HasSnowball);
        }

        private static bool Complete(Frame f, int count) {
            if (f.Names.Any(String.IsNullOrWhiteSpace) || f.Names.Distinct().Count() != f.Names.Length) return false;
            if (f.Phase == Phase.Chosen) return f.Names.Length == count;
            if (f.Anchors.Any(r => r.Width <= 0 || r.Height <= 0)) return false;
            if (f.Phase == Phase.Shop) return f.Anchors.Length == 1;
            int n = f.Names.Length;
            return f.Phase == Phase.Cards && (n == 3 || n == 4) && f.Remaining >= -1
                && f.Anchors.Length == n && f.Anchors.Distinct().Count() == n
                && (f.CanReroll == null || f.CanReroll.Length == n)
                && (f.Golden == null || f.Golden.Length == n)
                && (f.SlotRemaining == null || f.SlotRemaining.Length == n);
        }

        public Snapshot Step(Frame frame, Player player, int visibleOwnedCount, long timestampMs) {
            return Sample(frame, frame != null && frame.Phase == Phase.Chosen ? frame : null,
                          player, visibleOwnedCount, timestampMs, false);
        }

        // 两个区域来自同一帧，分别累积连续读数。双区模式须同时看清已选区和数量。
        public Snapshot Observe(Frame panel, Frame owned, Player player, int visibleOwnedCount, long timestampMs) {
            return Sample(panel, owned, player, visibleOwnedCount, timestampMs, true);
        }

        // 仅在独立数量可核实时用 null 表示本帧只有数量。非空的残缺名单仍是冲突。
        public Snapshot Follow(Frame panel, Frame owned, Player player, int visibleOwnedCount, long timestampMs) {
            return Sample(panel, owned, player, visibleOwnedCount, timestampMs, true, true);
        }

        // 仅来自同一排卡的选中态。普通中断不能使已经失效的旧构筑重新生效。
        internal void HoldGrant(Player player, long timestampMs, RandomGrant selected) {
            Interrupt();
            if (player.Session != session || player.Champion != champion || timestampMs <= last) return;
            last = timestampMs;
            if (selected != RandomGrant.None) waiting = selected;
        }

        internal Snapshot FollowIcons(Frame panel, Frame owned, Player player, int count, long timestampMs, bool justMarked = false) {
            return Sample(panel, owned, player, count, timestampMs, true, true, true, null, justMarked);
        }

        internal static RandomGrant GrantFor(string name) {
            switch (name) {
                case "潘朵拉的盒子": return RandomGrant.Box;
                case "质变：黄金阶": return RandomGrant.Gold;
                case "质变：棱彩阶": return RandomGrant.Prismatic;
                case "质变：混沌": return RandomGrant.Chaos;
                default: return RandomGrant.None;
            }
        }

        // 只有 PickEvidence 已核对原排、卡框、槽位和新增图标后才从这里进入。
        internal Snapshot FollowPick(Frame owned, Player player, int count, long timestampMs, string[] selectedRow) {
            return Sample(new Frame(), owned, player, count, timestampMs, true, true, false, selectedRow);
        }

        bool ValidResult(string[] names, bool direct) {
            int before = confirmed.Length;
            var grant = waiting;
            if (grant == RandomGrant.None) {
                if (confirmed.Except(names).Any()) return false;
                // 单帧附带的数量不是下限。更少的名单仍须满足已确认下限、包含关系和双帧要求。
                if (chaosBase < 0 || names.Length <= chaosBase) return true;
                before = chaosBase;
                // 漏掉整个选中动画时，单个新图标可能只是第一份奖励。
                // 只有直接读到了原排普通候选，才有独立依据把它当成一次普通选择。
                if (names.Length == before + 1 && chaosRow != null && before == confirmed.Length) {
                    var added = names.Except(confirmed).Single();
                    AugInfo item;
                    return chaosRow.Contains(added) && GrantFor(added) == RandomGrant.None &&
                        (direct || (GameData.Augments.TryGetValue(added,out item) && item.Tier == "棱彩"));
                }
                grant = RandomGrant.Chaos;
            }
            bool replace = grant == RandomGrant.Box;
            if (replace) {
                if (names.Length == 0 || names.Intersect(confirmed).Any()) return false;
            } else {
                int added = grant == RandomGrant.Chaos ? 2 : 1;
                if (names.Length != before + added || !names.Take(confirmed.Length).SequenceEqual(confirmed)) return false;
            }
            // 混沌的两项都有银色和金色配置，不能凭品质推算具体名字。
            for (int i = replace ? 0 : before; i < names.Length; i++) {
                AugInfo item;
                if (GrantFor(names[i]) != RandomGrant.None || !GameData.Augments.TryGetValue(names[i],out item)) return false;
                if (grant == RandomGrant.Chaos) {
                    if (item.Tier != "金色" && item.Tier != "银色") return false;
                } else if (item.Tier != (grant == RandomGrant.Gold ? "金色" : "棱彩")) return false;
            }
            return true;
        }

        void RememberColumns(Frame prior, Frame current) {
            for (int i = 0; i < current.Names.Length; i++) {
                if (prior.Anchors[i] == current.Anchors[i] && prior.Names[i] == current.Names[i] && !seen.Contains(current.Names[i]))
                    seen.Add(current.Names[i]);
            }
        }

        private Snapshot Sample(Frame frame, Frame owned, Player player, int visibleOwnedCount, long timestampMs,
                                bool dual, bool follow = false, bool independentIcons = false, string[] selectedRow = null, bool justMarked = false) {
            // 不跨模式拼两帧，也不把单区模拟赛程当作独立数量证据。
            if (following != follow) Interrupt();
            if (frame == null || player == null || String.IsNullOrWhiteSpace(player.Session)
                || String.IsNullOrWhiteSpace(player.Champion)) {
                Interrupt();
                return new Snapshot();
            }
            if (timestampMs <= last) {
                if (follow) Interrupt();
                else {
                    previous = null;
                    previousOwned = null;
                }
                return new Snapshot();
            }
            if (session != player.Session || champion != player.Champion) Reset();
            else if (last >= 0 && timestampMs - last > (waiting != RandomGrant.None ? 750 : MaxGapMs)) Interrupt();
            if (follow && !following) paused = true;
            following = follow;
            long priorTime = last;
            bool recent = last >= 0 && timestampMs - last <= 750;
            last = timestampMs;
            session = player.Session;
            champion = player.Champion;

            var interrupted = interruptedRow;
            var oldOwned = interruptedOwned;
            interruptedRow = null;
            interruptedOwned = null;
            var result = Copy(frame, player);
            var f = result.Current;
            int expected = player.ExpectedPicks;
            int count = visibleOwnedCount == -1 ? expected : visibleOwnedCount;
            bool conflict = expected < -1 || visibleOwnedCount < -1 || (expected >= 0 && count != expected);
            bool known = count >= minimumCount && !conflict && (!dual || visibleOwnedCount >= 0);
            bool complete = known && f.Phase != Phase.Chosen && Complete(f, count);
            // 盒子可能整套替换，数量不变也不能沿用旧名单。出现过候选本身不证明选中。
            if (follow && previous != null && previous.Phase == Phase.Cards &&
                previous.Current.Names.Contains("潘朵拉的盒子") &&
                (!complete || f.Phase != Phase.Cards || !f.Names.Contains("潘朵拉的盒子"))) Interrupt();
            var prior = complete && previous != null && previousCount == count ? previous.Current : null;
            bool aligned = prior != null && SameRow(previous, result, f.Phase == Phase.Shop);
            if (aligned && f.Phase == Phase.Shop && ItemPlan.EarlyTear(previous.Player) != ItemPlan.EarlyTear(player) &&
                GoldChangesShop(previous.Player,player)) aligned = false;
            bool stable = aligned && EqualSlots(prior.CanReroll,f.CanReroll) && EqualSlots(prior.SlotRemaining,f.SlotRemaining);
            int missing = aligned && !stable && recent && dual ? OnlyMissingDigit(prior, f) : -1;
            // 保存原始读数，输出中的未知栏不能阻止下一对完整读数重新确认。
            previous = complete ? Copy(f, result.Player) : null;
            // 只在两帧整排一致后逐个核对颜色。悬停和特效不影响卡名及已选的确认。
            f.ButtonTones = null;
            // 跟踪模式下即使面板静默或变化，连续两次可核实的数量也能防止轮次倒退。
            if (stable || (follow && known && previousCount == count)) minimumCount = count;
            previousCount = known ? count : -1;
            if (conflict || (count >= 0 && count != confirmed.Length)) paused = true;
            bool checkOverlap = follow && complete && f.Phase == Phase.Cards;
            if (waiting != RandomGrant.None && !independentIcons) { Interrupt(); return result; }
            bool matched = false;
            // 短动画结束后的第一帧只能作为待确认记录。下一帧还要独立读到相同图案。
            bool afterMark = markedOpening && independentIcons && recent;
            markedOpening = false;
            if (follow && known && owned == null && count == 0) {
                // 明确的零本身就是完整空名单，仍须连续两帧。
                owned = new Frame { Phase = Phase.Chosen };
            }
            if (follow && owned == null) {
                previousOwned = null;
                if (!known || (checkOverlap && f.Names.Intersect(confirmed).Any())) paused = true;
            } else if (dual || owned != null) {
                var record = known && owned != null && owned.Phase == Phase.Chosen && owned.Names != null
                    ? Copy(owned, player).Current : null;
                bool valid = record != null && Complete(record, count)
                    && ValidResult(record.Names,selectedRow != null)
                    && !(checkOverlap && f.Names.Intersect(record.Names).Any());
                if (valid && recent && checkOverlap && interrupted != null && count == confirmed.Length &&
                    oldOwned.SequenceEqual(record.Names) &&
                    SameBuild(interrupted.Player,player) && interrupted.Current.Names.Length == f.Names.Length &&
                    interrupted.Current.HasAvailableSlot == f.HasAvailableSlot)
                    RememberColumns(interrupted.Current,f);
                matched = valid && previousOwned != null && previousOwned.SequenceEqual(record.Names);
                markedOpening = justMarked && valid && count == 1 && confirmed.Length == 0;
                previousOwned = valid ? record.Names : null;
                bool unchanged = follow && valid && count == confirmed.Length && confirmed.SequenceEqual(record.Names);
                paused = !matched && (paused || !unchanged);
                if (matched) {
                    // 盒子可能一换一。只有在空栏看过完整首排，又确实读到其中一项时才计入第二项收益。
                    if (waiting != RandomGrant.None || count != 1) firstPickObserved = false;
                    else if (confirmed.Length == 0) {
                        // 名单和旧候选同名也可能来自漏拍的随机替换，只有选中标记能证明普通首选。
                        firstPickObserved = afterMark || (selectedRow != null && selectedRow.Contains(record.Names[0]) &&
                            selectedRow.All(n => GrantFor(n) == RandomGrant.None));
                    }
                    // 保持坚定与另外五项共用图案。只采纳原排标记已消歧、已有前缀且只追加一项的双帧证据。
                    const string titan = "保持坚定";
                    if (waiting == RandomGrant.Box || !record.Names.Contains(titan)) titanResists = false;
                    else if (waiting == RandomGrant.None && selectedRow != null && selectedRow.Contains(titan) &&
                        confirmed.Length > 0 && count == confirmed.Length + 1 && record.Names[count - 1] == titan &&
                        confirmed.SequenceEqual(record.Names.Take(confirmed.Length)) && GameData.Augments[titan].LaterResists > 0)
                        titanResists = true;
                    // 已选数量增加不撤销同局的已见记录：曾有两帧证据的候选在整局都可用于保守排除。
                    if (waiting != RandomGrant.None || (chaosBase >= 0 && count > chaosBase)) ClearChaos();
                    else if (count < chaosBase) chaosBase = count;
                    // 重连或随机奖励可能只在已选区出现过。整套替换确认后，它们不再参与构筑，
                    // 仍和本局见过的候选一样，不作为未来的追刷目标。
                    if (waiting == RandomGrant.Box) {
                        foreach (string old in confirmed) if (!seen.Contains(old)) seen.Add(old);
                    }
                    waiting = RandomGrant.None;
                    confirmed = record.Names;
                    minimumCount = count;
                }
            } else {
                previousOwned = null;
                // 单区输入的数量可独立证明为空，正数仍需另行读到完整名单。
                if (stable && count == 0) {
                    if (chaosBase > 0) chaosBase = 0;
                    paused = false;
                }
            }
            if (missing >= 0 && matched && !paused) stable = Alternating(prior,f,missing,priorTime,timestampMs);
            else missingSlot = -1;
            // 各入口共用同一限制。仅记录当时数量，不能据此填充已选。
            // 重连时已有的名单可能尚未确认，不能把其中的最后一项错算为新奖励。
            if (complete && f.Phase == Phase.Cards && f.Names.Contains("质变：混沌") &&
                !f.Names.Intersect(confirmed).Any() && chaosBase < 0 && waiting == RandomGrant.None)
                chaosBase = count;
            if (!paused) result.Chosen = (string[])confirmed.Clone();
            if (paused || count != confirmed.Length || prior == null) return result;

            // 连刷时相邻槽可能先变化。只记下连续同位读到的名字，不据此认定已选或放行贴条。
            if (f.Phase == Phase.Cards && prior.Phase == Phase.Cards && prior.Names.Length == f.Names.Length &&
                !prior.Names.Intersect(confirmed).Any() && !f.Names.Intersect(confirmed).Any()) {
                RememberColumns(prior,f);
            }
            if (!stable) return result;
            if (f.Phase == Phase.Cards && !f.Names.Intersect(confirmed).Any()) {
                if (f.Names.Contains("质变：混沌")) chaosRow = (string[])f.Names.Clone();
                else ClearChaos();
                if (recent && prior.ButtonTones != null && prior.ButtonTones.Length == f.Names.Length &&
                    previous.Current.ButtonTones != null && previous.Current.ButtonTones.Length == f.Names.Length) {
                    var tones = previous.Current.ButtonTones;
                    f.ButtonTones = new RerollTone[tones.Length];
                    for (int i = 0; i < tones.Length; i++)
                        if (tones[i] == prior.ButtonTones[i]) f.ButtonTones[i] = tones[i];
                }
                result.FirstPickObserved = firstPickObserved;
                result.TitanResists = titanResists;
                f.Seen = seen.ToArray();
                result.Ready = true;
            } else if (f.Phase == Phase.Shop) result.Ready = true;
            if (result.Ready) {
                result.Player.ExpectedPicks = count;
                // 同一局稳定看见已选任务和奖励后，即使卖掉奖励也不再为它追材料。
                foreach (int id in result.Player.Items) {
                    string quest = ItemPlan.RewardFor(id);
                    if (quest != null && confirmed.Contains(quest)) rewarded.Add(quest);
                }
                if (rewarded.Count > 0) result.RewardedQuests = rewarded.ToArray();
            }
            return result;
        }
    }
}
