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
            internal string[] IconKeys;
            internal int Pick = -1;
            internal bool Compact;
            internal Player Player;
            internal Rectangle Owned, Proof;
            internal Rectangle[] Regions, Buttons;
#if !RECOGNITION_ONLY
            internal CardChanges Changes, Records, Markers;
#endif
            internal int Count;
            internal Point Origin;
            internal Size Client;
        }

        // 工作线程只提取证据，不接触跨帧状态。过期结果在提交前丢弃。
        internal Observation Scan(string response, string session, Bitmap canvas) {
            return Scan(PlayerParser.Parse(response, session, true), canvas);
        }

        internal Observation Scan(Player player, Bitmap canvas) {
            Rectangle panel, owned, proof;
            Rectangle[] detached, buttons;
            if (canvas == null || player == null || !GameData.Heroes.ContainsKey(player.Champion) ||
                !PanelLocator.Locate(canvas, out panel, out owned, true, out detached, out proof, grid != null, out buttons)) return null;
            using (var section = panel.IsEmpty ? null : canvas.Clone(panel, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var history = canvas.Clone(owned, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                Frame text = null;
                if (!proof.IsEmpty) using (var area = canvas.Clone(proof, System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
                    int visible;
                    text = reader.Read(area, out visible);
                    if (text.Phase != Phase.Chosen || visible != text.Names.Length || !RegionReader.ExactOwned(area,text)) return null;
                }
                var input = Extract(player, canvas.Size, section, panel.Location, history, owned, text);
                if (input != null) {
                    if (!proof.IsEmpty) input.Proof = proof;
                    input.Regions = detached ?? (panel.IsEmpty || input.Panel.Phase == Phase.Quiet ? null : new[] { panel });
                }
                if (input != null && detached != null) {
                    input.Buttons = buttons;
                    bool available = input.Panel.HasAvailableSlot;
                    input.Panel = reader.ReadSeparate(canvas, detached, buttons);
                    input.Panel.HasAvailableSlot = available;
                    if (input.IconKeys!=null && grid.HasStates) {
                        if (input.Panel.Phase!=Phase.Cards) return null;
                        input.Pick=grid.Selection(canvas,detached,input.Panel);
                        if (input.Pick == -2) return null;
                    }
                }
                if (input != null && input.Panel.HasAvailableSlot &&
                    (detached == null || !grid.HasStates || input.Panel.Phase != Phase.Cards)) return null;
                return input;
            }
        }

        Observation Extract(Player player, Size client, Bitmap panel, Point offset, Bitmap owned, Rectangle badge, Frame text = null) {
            int panelCount = -1, count;
            var f = panel == null ? new Frame() : reader.Read(panel, out panelCount);
            bool icons = grid != null && OwnedGrid.Possible(badge);
            // 只有图标和一块两行三列或四列区域时，几何上无法区分候选和已选。
            // 以文字标题为准，不能因区域被归作主面板就漏掉冲突。
            if (icons && panel != null && f.Phase == Phase.Quiet) return null;
            bool secondary = icons && f.Phase == Phase.Chosen;
            if (secondary) {
                if (text != null || panelCount != f.Names.Length || !RegionReader.ExactOwned(panel,f)) return null;
                text = f;
            }
            if (text != null && !icons) return null;
            count = -1;
            string[] keys=null;
            bool available=false;
            bool compact=false;
            var history = icons ? grid.Decode(owned,text,out keys,out available,badge,client,out compact) : reader.Read(owned, out count);
            if (icons) {
                if (keys==null || (history==null && !grid.HasStates)) return null;
                count=keys.Length;
            } else if (history.Phase != Phase.Chosen || history.Names.Length != count ||
                history.Names.Any(n => !GameData.Augments.ContainsKey(n))) {
                history = null; count = badge.IsEmpty ? -1 : reader.ReadBadge(owned);
            }
            if (f.Phase != Phase.Cards && f.Phase != Phase.Shop) f = new Frame();
            f.HasAvailableSlot = available;
            for (int i = 0; i < f.Anchors.Length; i++) f.Anchors[i].Offset(offset);
            // 避让整个面板，不能把贴条盖在按钮或说明上。
            if (f.Phase == Phase.Shop) f.Anchors = new[] { new Rectangle(offset, panel.Size) };
            if (!badge.IsEmpty && f.Phase == Phase.Cards) {
                for (int i = 0; i < f.Anchors.Length; i++) {
                    f.Anchors[i].Y = offset.Y;
                    f.Anchors[i].Height = panel.Height;
                }
            }
            return new Observation { Panel = f, History = history, Count = count, Player = player,
                Origin = offset, Client = client, Owned = badge, IconKeys = keys,
                Compact = compact,
                Proof = secondary ? new Rectangle(offset,panel.Size) : Rectangle.Empty };
        }
    }
}
