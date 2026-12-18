using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 只分析同一采样时刻的内存输入；不获取窗口、不缓存像素、不做联网查询。
    public sealed partial class Analysis {
        readonly RegionReader reader = new RegionReader();
        readonly OwnedGrid grid;
        public Analysis() { }
        internal Analysis(OwnedGrid references) { grid = references; }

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
            return Scan(PlayerParser.Parse(response, session, true), canvas);
        }

        internal Observation Scan(Player player, Bitmap canvas) {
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
    }
}
