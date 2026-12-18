using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 输入为同一采样时刻的证据。时间戳使用单调毫秒，切换时间源前调用 Reset。
    public sealed class RoundTracker {
        private const long MaxGapMs = 2000;
        private long last = -1;
        private string session, champion;
        private Snapshot previous;
        private string[] previousOwned;
        private int previousCount, minimumCount;
        private readonly List<string> seen = new List<string>();
        // 冲突后仅用旧记录检查包含关系，不把旧记录交给推荐层。
        private string[] confirmed = new string[0];
        private bool paused;

        // 暂时中断只撤销展示资格，不允许同一局的历史下限和已见集合倒退。
        public void Interrupt() {
            previous = null;
            previousOwned = null;
            paused = true;
        }

        public void Reset() {
            last = -1;
            session = champion = null;
            previous = null;
            previousOwned = null;
            minimumCount = 0;
            confirmed = new string[0];
            paused = false;
            seen.Clear();
        }

        private static Snapshot Copy(Frame f, Player p) {
            return new Snapshot {
                Phase = f.Phase,
                Current = new Frame {
                    Phase = f.Phase, Tier = f.Tier ?? "", Remaining = f.Remaining,
                    Names = (f.Names ?? new string[0]).Select(n => (n ?? "").Trim()).ToArray(),
                    Anchors = f.Anchors == null ? new Rectangle[0] : (Rectangle[])f.Anchors.Clone(),
                    Golden = f.Golden == null ? null : (bool[])f.Golden.Clone(),
                    SlotRemaining = f.SlotRemaining == null ? null : (int[])f.SlotRemaining.Clone(),
                    CanReroll = f.CanReroll == null ? null : (bool[])f.CanReroll.Clone()
                },
                Player = new Player {
                    Session = p.Session, Champion = p.Champion, ExpectedPicks = p.ExpectedPicks,
                    AbilityRanks = p.AbilityRanks == null ? null : (int[])p.AbilityRanks.Clone(),
                    Level = p.Level, Gold = p.Gold, HasSnowball = p.HasSnowball, Items = p.Items == null ? new int[0] : (int[])p.Items.Clone()
                }
            };
        }

        static bool EqualSlots<T>(T[] x, T[] y) {
            return x == null ? y == null : y != null && x.SequenceEqual(y);
        }

        private static bool Same(Snapshot a, Snapshot b) {
            var x = a.Current;
            var y = b.Current;
            return x.Phase == y.Phase && x.Tier == y.Tier && x.Remaining == y.Remaining
                && x.Names.SequenceEqual(y.Names) && x.Anchors.SequenceEqual(y.Anchors)
                && EqualSlots(x.CanReroll, y.CanReroll) && EqualSlots(x.Golden, y.Golden)
                && EqualSlots(x.SlotRemaining, y.SlotRemaining)
                && EqualSlots(a.Player.AbilityRanks,b.Player.AbilityRanks)
                && a.Player.HasSnowball == b.Player.HasSnowball && a.Player.Level == b.Player.Level && a.Player.ExpectedPicks == b.Player.ExpectedPicks
                && a.Player.Items.SequenceEqual(b.Player.Items);
        }

        private static bool Complete(Frame f, int count) {
            if (f.Names.Any(String.IsNullOrWhiteSpace) || f.Names.Distinct().Count() != f.Names.Length) return false;
            if (f.Phase == Phase.Chosen) return f.Names.Length == count;
            if (f.Anchors.Any(r => r.Width <= 0 || r.Height <= 0)) return false;
            if (f.Phase == Phase.Shop) return f.Anchors.Length == 1;
            return f.Phase == Phase.Cards && f.Names.Length == 3 && f.Remaining >= -1
                && f.Anchors.Length == 3 && f.Anchors.Distinct().Count() == 3
                && (f.CanReroll == null || f.CanReroll.Length == 3);
        }

        public Snapshot Step(Frame frame, Player player, int visibleOwnedCount, long timestampMs) {
            return Sample(frame, frame != null && frame.Phase == Phase.Chosen ? frame : null,
                          player, visibleOwnedCount, timestampMs, false);
        }

        // 两个区域来自同一帧，分别累积连续读数。双区模式须同时看清已选区和数量。
        public Snapshot Observe(Frame panel, Frame owned, Player player, int visibleOwnedCount, long timestampMs) {
            return Sample(panel, owned, player, visibleOwnedCount, timestampMs, true);
        }

        private Snapshot Sample(Frame frame, Frame owned, Player player, int visibleOwnedCount, long timestampMs, bool dual) {
            if (frame == null || player == null || String.IsNullOrWhiteSpace(player.Session)
                || String.IsNullOrWhiteSpace(player.Champion)) {
                Interrupt();
                return new Snapshot();
            }
            if (timestampMs <= last) {
                previous = null;
                previousOwned = null;
                return new Snapshot();
            }
            if (session != player.Session || champion != player.Champion) Reset();
            else if (last >= 0 && timestampMs - last > MaxGapMs) Interrupt();
            last = timestampMs;
            session = player.Session;
            champion = player.Champion;

            var result = Copy(frame, player);
            var f = result.Current;
            int expected = player.ExpectedPicks;
            int count = visibleOwnedCount == -1 ? expected : visibleOwnedCount;
            bool conflict = expected < -1 || visibleOwnedCount < -1 || (expected >= 0 && count != expected);
            bool known = count >= minimumCount && !conflict && (!dual || visibleOwnedCount >= 0);
            bool complete = known && f.Phase != Phase.Chosen && Complete(f, count);
            bool stable = complete && previous != null && previousCount == count && Same(previous, result);
            previous = complete ? Copy(f, result.Player) : null;
            previousCount = count;

            // 面板和独立数量已稳定时，缺失的名单不能使后续读数退回较早轮次。
            if (stable) minimumCount = count;
            if (conflict || (count >= 0 && count != confirmed.Length)) paused = true;
            if (dual || owned != null) {
                var record = known && owned != null && owned.Phase == Phase.Chosen && owned.Names != null
                    ? Copy(owned, player).Current : null;
                bool valid = record != null && Complete(record, count) && !confirmed.Except(record.Names).Any();
                bool matched = valid && previousOwned != null && previousOwned.SequenceEqual(record.Names);
                previousOwned = valid ? record.Names : null;
                paused = !matched;
                if (matched) {
                    if (count != confirmed.Length) seen.Clear();
                    confirmed = record.Names;
                    minimumCount = count;
                }
            } else {
                previousOwned = null;
                // 单区输入的数量可独立证明为空，正数仍需另行读到完整名单。
                if (stable && count == 0) paused = false;
            }
            if (!paused) result.Chosen = (string[])confirmed.Clone();
            if (!stable || paused || count != confirmed.Length) return result;

            if (f.Phase == Phase.Cards && !f.Names.Intersect(confirmed).Any()) {
                foreach (string name in f.Names) if (!seen.Contains(name)) seen.Add(name);
                f.Seen = seen.ToArray();
                result.Ready = true;
            } else if (f.Phase == Phase.Shop) result.Ready = true;
            if (result.Ready) result.Player.ExpectedPicks = count;
            return result;
        }
    }
}
