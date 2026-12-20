using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 在识别之后合并跨帧证据并计算建议。只读识别程序不编译此部分。
    public sealed partial class Analysis {
#if CHECKS
        // 测试只观察副本，不能为读取已选历史而发起刷新查询。
        internal event Action<Snapshot> CardsConfirmed;
#endif
        readonly RoundTracker tracker = new RoundTracker();
        readonly PickEvidence picks = new PickEvidence();
        Size lastSize;
        Point lastOrigin;
        Rectangle lastIcons;
        bool located, lastCompact;
        float lastScale;

        public void Reset() { tracker.Reset(); picks.Clear(); lastSize = Size.Empty; }

        internal bool AwaitingPick { get { return picks.AwaitingPick; } }
        internal bool GoldChangesShop(Player a, Player b) { return tracker.GoldChangesShop(a,b); }
        internal void Interrupt() { tracker.Interrupt(); picks.Clear(); }
        internal void InterruptColumns(bool[] unchanged) { tracker.InterruptColumns(unchanged); picks.Clear(); }

        internal bool PausePanel(Player player, long time, Rectangle icons, Observation frame = null, bool closingScan = false) {
            if (icons.IsEmpty || lastIcons != icons || (frame != null && frame.Compact != lastCompact) ||
                !picks.Pause(player,time,icons,frame,closingScan)) return false;
            tracker.Interrupt();
            return true;
        }

        // 只保留已经确认的候选位置。被拒绝的输入不能确认一次选择，也不能作为下一轮名单。
        internal void SkipSelection(int slot) { tracker.Interrupt(); picks.Expect(slot); }

        public Advice Read(string response, string session, long sampledMs, Size client, float scale,
            Bitmap panel, Point offset, Bitmap owned, string[] verifiedPool, out Placement placement,
            Func<Snapshot,string[][]> slotPools = null) {
            placement = new Placement();
            var player = PlayerParser.Parse(response, session, true);
            if (panel == null || owned == null || player == null || !GameData.Heroes.ContainsKey(player.Champion) ||
                !(scale > 0 && scale <= 8) || offset.X < 0 || offset.Y < 0 ||
                (long)offset.X + panel.Width > client.Width || (long)offset.Y + panel.Height > client.Height) {
                Interrupt();
                return new Advice();
            }
            return Commit(Extract(player, client, panel, offset, owned, Rectangle.Empty), sampledMs, scale,
                out placement, verifiedPool, slotPools);
        }

        // 可刷范围是可选证据。来源暂不可用时保留本排比较，不重用上一份结果。
        internal static T Query<T>(Snapshot state, Func<Snapshot,T> lookup) where T : class {
            if (lookup == null) return null;
            var request = RoundTracker.PoolRequest(state);
            T result;
            try { result = lookup(request); }
            catch (TimeoutException) { return null; }
            catch (OperationCanceledException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (System.IO.IOException) { return null; }
            catch (FormatException) { return null; }
            return result != null && RoundTracker.SameRequest(state,request) ? result : null;
        }

        internal Advice Commit(Observation input, long sampledMs, float scale, out Placement placement,
            string[] verifiedPool = null, Func<Snapshot,string[][]> slotPools = null,
            Func<Snapshot,string[]> sharedPool = null) {
            var state=Confirm(input,sampledMs,scale);
            if (!OfferPlan.CanQuery(state)) return Compare(input,state,scale,out placement,null,null);
            if (NeedsSlots(state)) return Compare(input,state,scale,out placement,null,Query(state,slotPools));
            if (sharedPool!=null) verifiedPool=Query(state,sharedPool);
            return Compare(input,state,scale,out placement,verifiedPool,null);
        }

        // 一帧只提交一次历史证据。查询完成或超时都只消费这个结果。
        internal Snapshot Confirm(Observation input,long sampledMs,float scale) {
            if (input == null || !(scale > 0 && scale <= 8)) { Interrupt(); return null; }
            var f = input.Panel;
            bool whole = !input.Owned.IsEmpty;
            Size client = input.Client;
            var icons = input.IconKeys == null ? Rectangle.Empty : input.Owned;
            if (located != whole || lastSize != client || lastScale != scale || (!whole && lastOrigin != input.Origin) ||
                (!lastIcons.IsEmpty && !icons.IsEmpty && (lastIcons != icons || lastCompact != input.Compact)))
                Interrupt();
            lastIcons = icons;
            lastCompact = input.Compact;
            located = whole; lastSize = client; lastScale = scale; lastOrigin = input.Origin;
            Frame history;
            if (!picks.Read(input,sampledMs,out history)) {
                picks.Clear();
                // 名字和选中态有矛盾时，完整图标格仍能证明数量。空的非名单帧明确禁止复用。
                if (whole && input.IconKeys != null)
                    tracker.Follow(new Frame(),new Frame(),input.Player,input.Count,sampledMs);
                else tracker.Interrupt();
                return null;
            }
            if (input.Pick >= 0 && RoundTracker.GrantFor(f.Names[input.Pick]) != RandomGrant.None) {
                tracker.HoldGrant(input.Player,sampledMs,picks.PendingGrant);
                return null;
            }
            if (input.Pick >= 0 && history == null) {
                // 仅动画没有新的已选图标。取消推荐资格，不累计已选确认。
                tracker.Interrupt();
                return null;
            }
            Snapshot state;
            if (input.Pick >= 0) state = tracker.FollowPick(history,input.Player,input.Count,sampledMs,f.Names);
            else if (!whole) state = tracker.Observe(f,history,input.Player,input.Count,sampledMs);
            else if (input.IconKeys != null && input.History != null)
                state = tracker.FollowIcons(f,history,input.Player,input.Count,sampledMs,picks.MarkedOpening);
            else state = tracker.Follow(f,history,input.Player,input.Count,sampledMs);
            picks.Remember(input,state,history);
#if CHECKS
            if (state.Ready && state.Phase==Phase.Cards && CardsConfirmed!=null)
                CardsConfirmed(RoundTracker.PoolRequest(state));
#endif
            return state.Ready ? state : null;
        }

        internal static bool NeedsSlots(Snapshot state) {
            return state!=null && state.Phase==Phase.Cards && (state.Current.SlotRemaining!=null || state.Current.Golden!=null);
        }

        internal static Advice Compare(Observation input,Snapshot state,float scale,out Placement placement,
            string[] verifiedPool,string[][] slotPools) {
            placement=new Placement();
            if (state==null) return new Advice();
            var f=input.Panel;
            bool whole=!input.Owned.IsEmpty;
            var client=input.Client;
            Advice advice;
            if (state.Phase==Phase.Shop) advice=ItemPlan.Shop(state);
            else if (NeedsSlots(state)) advice=OfferPlan.BySlot(state,slotPools);
            else advice=OfferPlan.Cards(state,verifiedPool);
            if (advice.Tips.Length == 0 || advice.Tips.Length != f.Anchors.Length) return new Advice();
            var toggle = input.Buttons==null ? Rectangle.Empty : PanelLocator.ToggleBounds(client);
            if (!toggle.IsEmpty) toggle.Inflate(2,2);
            var layout = Layout.Place(new Rectangle(Point.Empty, client), f.Phase, f.Anchors, scale,
                !String.IsNullOrWhiteSpace(advice.Refresh), input.Owned, input.Proof, toggle);
            // 已选区挤占下方时优先压紧贴条，空间仍不足再由布局器尝试上方。
            if (whole && f.Phase == Phase.Cards && input.Owned.Top >= f.Anchors.Max(a => a.Top) &&
                (layout.Strips.Any(r => r.IntersectsWith(input.Owned)) || layout.Summary.IntersectsWith(input.Owned))) {
                // 已选栏可能紧邻按钮侧面。保留完整锚点高度，让布局器改放卡片上方。
                int limit = Math.Max(input.Owned.Top,f.Anchors.Max(a => a.Bottom));
                var free = new Rectangle(0,0,client.Width,limit);
                layout = Layout.Place(free,f.Phase,f.Anchors,scale,!String.IsNullOrWhiteSpace(advice.Refresh),proof:input.Proof,toggle:toggle);
            }
            if (layout.Strips.Length != advice.Tips.Length || (whole &&
                (layout.Strips.Any(r => r.IntersectsWith(input.Owned)) || layout.Summary.IntersectsWith(input.Owned)))) return new Advice();
            if (!input.Proof.IsEmpty && (layout.Strips.Any(r => r.IntersectsWith(input.Proof)) ||
                layout.Summary.IntersectsWith(input.Proof))) return new Advice();
            placement = layout;
            return advice;
        }
    }
}
