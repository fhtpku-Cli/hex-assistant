using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 一次输入必须是同一时刻的两块内存区域；不获取窗口、不缓存像素、不做联网查询。
    public sealed class Analysis {
        readonly RegionReader reader = new RegionReader();
        readonly RoundTracker tracker = new RoundTracker();
        Size lastSize;
        Point lastOrigin;
        float lastScale;

        public void Reset() { tracker.Reset(); lastSize = Size.Empty; }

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
            if (lastSize != client || lastScale != scale || lastOrigin != offset) tracker.Interrupt();
            lastSize = client; lastScale = scale; lastOrigin = offset;
            int unused, count;
            var f = reader.Read(panel, out unused);
            var history = reader.Read(owned, out count);
            if (history.Phase != Phase.Chosen || history.Names.Length != count ||
                history.Names.Any(n => !GameData.Augments.ContainsKey(n))) {
                history = null; count = -1;
            }
            if (f.Phase != Phase.Cards && f.Phase != Phase.Shop) f = new Frame();
            for (int i = 0; i < f.Anchors.Length; i++) f.Anchors[i].Offset(offset);
            var state = tracker.Observe(f, history, player, count, sampledMs);
            if (!state.Ready) return new Advice();
            // 各槽目标取决于当下画面，只有读数稳定后才询问本轮的独立候选源，不缓存上一轮结果。
            Advice advice;
            if (state.Phase == Phase.Shop) advice = ItemPlan.Shop(state);
            else if (f.SlotRemaining != null || f.Golden != null)
                advice = OfferPlan.BySlot(state, slotPools == null ? null : slotPools(state));
            else advice = OfferPlan.Cards(state, verifiedPool);
            if (advice.Tips.Length == 0 || advice.Tips.Length != f.Anchors.Length) return new Advice();
            var layout = Layout.Place(new Rectangle(Point.Empty, client), f.Phase, f.Anchors, scale);
            if (layout.Strips.Length != advice.Tips.Length) return new Advice();
            if (String.IsNullOrWhiteSpace(advice.Refresh)) layout.Summary = Rectangle.Empty;
            placement = layout;
            return advice;
        }
    }
}
