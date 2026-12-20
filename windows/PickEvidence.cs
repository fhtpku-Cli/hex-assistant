using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 只保存文字、图标键和位置。所有输入都由主线程在检查时间和窗口之后提交。
    internal sealed class PickEvidence {
        string session, champion;
        Rectangle area;
        long last = -1, readyAt = -1;
        string[] row, prior, confirmed, extension;
        Rectangle[] anchors;
        int pending = -1, expected = -1;
        bool boxVisible, readySlot;
        int leadingMarks;
        // 仅提示下一次读取提前。标记本身不增加已选名单的确认次数。
        internal bool AwaitingPick {
            get {
                int slot = expected >= 0 ? expected : pending;
                return row != null && confirmed == null && slot >= 0 && slot < row.Length &&
                    RoundTracker.GrantFor(row[slot]) == RandomGrant.None;
            }
        }
        internal bool MarkedOpening { get; private set; }
        internal RandomGrant PendingGrant { get; private set; }

        internal void Clear() {
            row = prior = confirmed = extension = null;
            anchors = null;
            pending = expected = -1;
            last = readyAt = -1;
            boxVisible = readySlot = MarkedOpening = false;
            leadingMarks = 0;
            PendingGrant = RandomGrant.None;
        }

        // 只有在原排和选中结果都已确认时，迟到的同槽重复帧才不构成冲突。
        // 它不能证明新的选择，也不能把已确认记录的时间向后推。
        bool RepeatedMark(Analysis.Observation frame) {
            return pending >= 0 && frame.Pick == pending && row != null && pending < row.Length &&
                frame.Panel.Phase == Phase.Cards && !frame.Panel.HasAvailableSlot &&
                row.SequenceEqual(frame.Panel.Names) && anchors.SequenceEqual(frame.Panel.Anchors) &&
                prior != null && !prior.Contains(row[pending]) && confirmed.Length == prior.Length + 1 &&
                prior.SequenceEqual(confirmed.Take(prior.Length)) && confirmed[prior.Length] == row[pending] &&
                RoundTracker.GrantFor(row[pending]) == RandomGrant.None;
        }

        internal bool Pause(Player player, long time, Rectangle icons, Analysis.Observation frame, bool closingScan) {
            if (confirmed == null || extension != null || boxVisible || expected >= 0 ||
                PendingGrant != RandomGrant.None || session != player.Session || champion != player.Champion ||
                icons != area || last < 0 || time < last || time - last > 750) return false;
            // 仍有一张画面在识别。宿主不会接收下一张，等它返回再核对并清掉原排。
            if (closingScan && frame == null && pending >= 0) {
                readyAt = -1;
                readySlot = MarkedOpening = false;
                leadingMarks = 0;
                return true;
            }
            if (frame != null) {
                if (frame.IconKeys == null || !Matches(confirmed,frame) ||
                    frame.Panel.Names.Contains("潘朵拉的盒子")) return false;
                if (frame.Pick >= 0) {
                    if (!closingScan || time <= last || !RepeatedMark(frame)) return false;
                } else if (frame.Panel.Names.Intersect(confirmed).Any()) return false;
            }
            var names = confirmed;
            long stamp = last;
            Clear();
            confirmed = names;
            last = stamp;
            return true;
        }

        // 拒收的动画只限制随后允许确认的槽位，不能代替两帧正面证据。
        internal void Expect(int slot) {
            if (slot < 0 || row == null || pending >= 0 || (expected >= 0 && expected != slot)) {
                Clear();
                return;
            }
            confirmed = null;
            leadingMarks = 0;
            expected = slot;
        }

        static bool Matches(string[] names, Analysis.Observation input) {
            return names != null && names.Length == input.Count &&
                names.Select(n => GameData.Augments[n].SmallIcon).SequenceEqual(input.IconKeys) &&
                (input.History == null || input.History.Names.SequenceEqual(names));
        }

        // 旧名单中的同图异名已由选中态消歧。仅在刚确认的一排普通候选后，
        // 允许末尾多出一个全目录独享的图案。完整前缀仍需在每一帧重读。
        bool Extend(Analysis.Observation input, long time) {
            if (readyAt < 0 || time - readyAt > 750 || input.Count != confirmed.Length + 1 ||
                input.IconKeys.Length != input.Count) return false;
            if (extension != null) return Matches(extension,input);
            if (row == null || prior == null || !prior.SequenceEqual(confirmed) ||
                row.Any(n => RoundTracker.GrantFor(n) != RandomGrant.None)) return false;
            string key = input.IconKeys[confirmed.Length];
            var names = GameData.Augments.Values.Where(a => a.SmallIcon == key).Select(a => a.Name).Take(2).ToArray();
            if (names.Length != 1 || !row.Contains(names[0]) || confirmed.Contains(names[0])) return false;
            var proposed = confirmed.Concat(names).ToArray();
            if (!Matches(proposed,input)) return false;
            extension = proposed;
            return true;
        }

        internal bool Read(Analysis.Observation input, long time, out Frame history) {
            MarkedOpening = false;
            history = input.History;
            if (input.IconKeys == null) {
                // 数量标志无法核对任何一个图案，不能让上一帧跨帧消歧的结果进入数量复用路径。
                if (confirmed != null || pending >= 0) return false;
                Clear();
                return true;
            }
            if (session != input.Player.Session || champion != input.Player.Champion || area != input.Owned ||
                last < 0 || time <= last || time - last > 750) Clear();
            last = time;
            session = input.Player.Session;
            champion = input.Player.Champion;
            area = input.Owned;

            if (expected >= 0 && input.Pick != expected) {
                // 标记先消失时只接受连续两次同槽读数。首选仍须独立认出完整名单。
                if (input.Pick >= 0 || leadingMarks < 2 || time - readyAt > 750 ||
                    input.Panel.Names.Contains(row[expected]) || row.Any(n => RoundTracker.GrantFor(n) != RandomGrant.None)) return false;
                if (prior.Length == 0) {
                    if (history == null || input.Count != 1 || !Matches(new[]{row[expected]},input) ||
                        GameData.Augments.Values.Count(a => a.SmallIcon == input.IconKeys[0]) != 1) return false;
                    MarkedOpening = true;
                } else {
                    // 旧名单已由完整候选帧确认，且两帧标记均核对过原图标。
                    // 只允许该槽的独享图案追加到末尾，仍须在原排确认后 750 毫秒内复核两次。
                    if (boxVisible || extension != null || pending >= 0 || PendingGrant != RandomGrant.None ||
                        input.Count != prior.Length + 1 || input.IconKeys.Length != input.Count ||
                        input.IconKeys[prior.Length] != GameData.Augments[row[expected]].SmallIcon) return false;
                    confirmed = prior;
                }
            }
            expected = -1;
            if (input.Pick >= 0) {
                // 选中态必须与刚才完整可见的一排逐字、逐位置一致，普通选卡要求旧图标顺序不变且只多一格。
                if (row == null || input.Pick >= row.Length || !row.SequenceEqual(input.Panel.Names) ||
                    !anchors.SequenceEqual(input.Panel.Anchors) || (pending >= 0 && pending != input.Pick)) return false;
                string picked = row[input.Pick];
                if (prior.Contains(picked)) return false;
                var grant = RoundTracker.GrantFor(picked);
                // 就绪标志可能晚于点击消失。只保留原排同一栏的约束，不计入选中或奖励证据。
                if (input.Panel.HasAvailableSlot && (!readySlot || pending >= 0 ||
                    grant != RandomGrant.None || !Matches(prior,input))) return false;
                if (grant != RandomGrant.None) {
                    // 动画中可能还是旧图标。只核对原排同槽的选中态，独立名单另行验证。
                    // 追加类即使只看见一次，也要挡住残缺奖励。名字仍须从后续两帧完整图标独立取得。
                    // 整套替换会推翻已确认的旧记录，必须另有第二帧同槽选中证据。
                    PendingGrant = grant == RandomGrant.Box && pending != input.Pick ? RandomGrant.None : grant;
                    pending = input.Pick;
                    confirmed = null;
                    return true;
                }
                // 普通选中态可能先于新图标。原名单完整未变时只约束槽位，
                // 计时仍从候选确认起算，不能用一串旧图标延长有效期。
                if (pending < 0 && (readyAt < 0 || time - readyAt > 750)) return false;
                if (pending < 0 && Matches(prior,input)) {
                    leadingMarks = input.Panel.HasAvailableSlot ? 0 : Math.Min(2,leadingMarks+1);
                    expected = input.Pick;
                    confirmed = null;
                    history = null;
                    return true;
                }
                leadingMarks = 0;
                var names = prior.Concat(new[]{picked}).ToArray();
                if (!Matches(names,input)) return false;
                boxVisible = false;
                pending = input.Pick;
                history = new Frame { Phase=Phase.Chosen, Names=names };
                return true;
            }

            leadingMarks = 0;
            // 一帧选中态不能跨关窗补成两帧。独立文字或图案有冲突时，不回退到数量。
            if (pending >= 0 && confirmed == null && PendingGrant == RandomGrant.None) return false;
            PendingGrant = RandomGrant.None;
            if (confirmed != null) {
                if ((extension != null || !Matches(confirmed,input)) && !Extend(input,time)) return false;
                var current = extension ?? confirmed;
                if (input.Panel.Phase == Phase.Cards && input.Panel.Names.Intersect(current).Any()) return false;
                if (boxVisible && !input.Panel.Names.Contains("潘朵拉的盒子")) return false;
                history = new Frame { Phase=Phase.Chosen, Names=(string[])current.Clone() };
            }
            boxVisible = input.Panel.Phase == Phase.Cards && input.Panel.Names.Contains("潘朵拉的盒子");
            pending = -1;
            row = prior = null;
            anchors = null;
            return history != null;
        }

        internal void Remember(Analysis.Observation input, Snapshot state, Frame history) {
            if (input.IconKeys == null) return;
            if (extension != null && state.Chosen.SequenceEqual(extension)) {
                confirmed = extension;
                extension = null;
            }
            if (input.Pick >= 0) {
                // RoundTracker 仍须独立确认两次完整名单；选卡过渡帧本身不能用于推荐。
                confirmed = state.Chosen.SequenceEqual(history.Names) ? (string[])state.Chosen.Clone() : null;
            } else if (state.Ready && state.Phase == Phase.Cards && Matches(state.Chosen,input)) {
                readyAt = last;
                readySlot = input.Panel.HasAvailableSlot;
                row = (string[])state.Current.Names.Clone();
                anchors = (Rectangle[])state.Current.Anchors.Clone();
                prior = (string[])state.Chosen.Clone();
            }
        }
    }
}
