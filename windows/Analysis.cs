using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 只分析同一采样时刻的内存输入；不获取窗口、不缓存像素、不做联网查询。
    public sealed class Analysis {
        readonly RegionReader reader = new RegionReader();
        readonly RoundTracker tracker = new RoundTracker();
        readonly OwnedGrid grid;
        public Analysis() { }
        internal Analysis(OwnedGrid references) { grid = references; }
        Size lastSize;
        Point lastOrigin;
        bool located;
        float lastScale;

        public void Reset() { tracker.Reset(); lastSize = Size.Empty; }

        internal void Interrupt() { tracker.Interrupt(); }

        internal sealed class Observation {
            internal Frame Panel, History;
            internal Player Player;
            internal Rectangle Owned;
            internal int Count;
            internal Point Origin;
            internal Size Client;
        }

        // 工作线程只提取证据，不接触跨帧状态。过期结果在提交前丢弃。
        internal Observation Scan(string response, string session, Bitmap canvas) {
            var player = PlayerParser.Parse(response, session, true);
            Rectangle panel, owned;
            Rectangle[] detached;
            if (canvas == null || player == null || !GameData.Heroes.ContainsKey(player.Champion) ||
                !PanelLocator.Locate(canvas, out panel, out owned, true, out detached, grid != null)) return null;
            using (var section = panel.IsEmpty ? null : canvas.Clone(panel, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var history = canvas.Clone(owned, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                var input = Extract(player, canvas.Size, section, panel.Location, history, owned);
                if (input != null && detached != null) input.Panel = reader.ReadSeparate(canvas, detached);
                return input;
            }
        }

        Observation Extract(Player player, Size client, Bitmap panel, Point offset, Bitmap owned, Rectangle badge) {
            int unused, count;
            var f = panel == null ? new Frame() : reader.Read(panel, out unused);
            bool icons = grid != null && OwnedGrid.Possible(badge);
            count = -1;
            var history = icons ? grid.Decode(owned) : reader.Read(owned, out count);
            if (icons && history == null) return null;
            if (icons) count = history.Names.Length;
            if (history.Phase != Phase.Chosen || history.Names.Length != count ||
                history.Names.Any(n => !GameData.Augments.ContainsKey(n))) {
                history = null; count = badge.IsEmpty ? -1 : reader.ReadBadge(owned);
            }
            if (f.Phase != Phase.Cards && f.Phase != Phase.Shop) f = new Frame();
            for (int i = 0; i < f.Anchors.Length; i++) f.Anchors[i].Offset(offset);
            // 避让整个面板，不能把贴条盖在按钮或说明上。
            if (!badge.IsEmpty && f.Phase == Phase.Shop) f.Anchors = new[] { new Rectangle(offset, panel.Size) };
            if (!badge.IsEmpty && f.Phase == Phase.Cards) {
                for (int i = 0; i < f.Anchors.Length; i++) {
                    f.Anchors[i].Y = offset.Y;
                    f.Anchors[i].Height = panel.Height;
                }
            }
            return new Observation { Panel = f, History = history, Count = count, Player = player,
                Origin = offset, Client = client, Owned = badge };
        }

        public Advice Read(string response, string session, long sampledMs, Size client, float scale,
            Bitmap panel, Point offset, Bitmap owned, string[] verifiedPool, out Placement placement,
            Func<Snapshot,string[][]> slotPools = null) {
            placement = new Placement();
            var player = PlayerParser.Parse(response, session, true);
            if (panel == null || owned == null || player == null || !GameData.Heroes.ContainsKey(player.Champion) ||
                !(scale > 0 && scale <= 8) || offset.X < 0 || offset.Y < 0 ||
                (long)offset.X + panel.Width > client.Width || (long)offset.Y + panel.Height > client.Height) {
                tracker.Interrupt();
                return new Advice();
            }
            return Commit(Extract(player, client, panel, offset, owned, Rectangle.Empty), sampledMs, scale,
                out placement, verifiedPool, slotPools);
        }

        internal Advice Commit(Observation input, long sampledMs, float scale, out Placement placement,
            string[] verifiedPool = null, Func<Snapshot,string[][]> slotPools = null,
            Func<Snapshot,string[]> sharedPool = null) {
            placement = new Placement();
            if (input == null || !(scale > 0 && scale <= 8)) { Interrupt(); return new Advice(); }
            var f = input.Panel;
            bool whole = !input.Owned.IsEmpty;
            Size client = input.Client;
            if (located != whole || lastSize != client || lastScale != scale || (!whole && lastOrigin != input.Origin))
                Interrupt();
            located = whole; lastSize = client; lastScale = scale; lastOrigin = input.Origin;
            var state = whole ? tracker.Follow(f, input.History, input.Player, input.Count, sampledMs)
                              : tracker.Observe(f, input.History, input.Player, input.Count, sampledMs);
            if (!state.Ready) return new Advice();
            // 各槽目标取决于当下画面，只有读数稳定后才询问本轮的独立候选源，不缓存上一轮结果。
            Advice advice;
            if (state.Phase == Phase.Shop) advice = ItemPlan.Shop(state);
            else if (f.SlotRemaining != null || f.Golden != null)
                advice = OfferPlan.BySlot(state, slotPools == null ? null : slotPools(state));
            else advice = OfferPlan.Cards(state, sharedPool == null ? verifiedPool : sharedPool(state));
            if (advice.Tips.Length == 0 || advice.Tips.Length != f.Anchors.Length) return new Advice();
            var layout = Layout.Place(new Rectangle(Point.Empty, client), f.Phase, f.Anchors, scale,
                !String.IsNullOrWhiteSpace(advice.Refresh));
            // 已选区挤占下方时优先压紧贴条，空间仍不足再由布局器尝试上方。
            if (whole && f.Phase == Phase.Cards && input.Owned.Top >= f.Anchors.Max(a => a.Bottom) &&
                (layout.Strips.Any(r => r.IntersectsWith(input.Owned)) || layout.Summary.IntersectsWith(input.Owned))) {
                var free = new Rectangle(0,0,client.Width,input.Owned.Top);
                layout = Layout.Place(free,f.Phase,f.Anchors,scale,!String.IsNullOrWhiteSpace(advice.Refresh));
            }
            if (layout.Strips.Length != advice.Tips.Length || (whole &&
                (layout.Strips.Any(r => r.IntersectsWith(input.Owned)) || layout.Summary.IntersectsWith(input.Owned)))) return new Advice();
            placement = layout;
            return advice;
        }
    }
}
