using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace HexAssistant {
    internal static class PresenceChecks {
        static void Check(bool ok, string label) {
            if (!ok) throw new InvalidOperationException("面板消失检测：" + label);
        }

        static Rectangle[] Locate(Bitmap canvas, int cards) {
            Rectangle panel, owned, proof;
            Rectangle[] detached;
            Check(PanelLocator.Locate(canvas, out panel, out owned, true, out detached, out proof, true), "样本未定位");
            if (cards == 0) {
                Check(detached == null && !panel.IsEmpty, "缺少整块面板");
                return new[] { panel };
            }
            Check(detached != null && detached.Length == cards, "分立卡数量");
            return detached;
        }

        static void Panel(int px, bool shop, bool textured) {
            var size = new Size(px * 48, px * 27);
            string label = (shop ? "商店" : "选卡") + px + (textured ? "纹理" : "纯色");
            using (var panel = shop ? RegionReaderChecks.Draw(px*22, px*10, px, true, "装备商店", "", "出售|购买")
                : RegionReaderChecks.Draw(px*30, px*12, px, false, "选择强化", "火上浇油|循环往复|坦克引擎",
                    "可刷新|已刷新|可刷新", "剩余刷新2次"))
            using (var owned = RegionReaderChecks.Draw(px*20, px*6, px, false, "已选强化0")) {
                if (textured) {
                    var bounds = new Rectangle(Point.Empty, panel.Size);
                    using (var g = Graphics.FromImage(panel))
                    using (var tint = new LinearGradientBrush(bounds, Color.FromArgb(40, Color.Black),
                        Color.FromArgb(40, Color.White), 27f))
                    using (var grain = new HatchBrush(HatchStyle.Percent10, Color.FromArgb(5, Color.White), Color.Transparent)) {
                        g.FillRectangle(tint, bounds);
                        g.FillRectangle(grain, bounds);
                    }
                }
                using (var canvas = SessionChecks.Compose(size, panel, owned))
                using (var closed = SessionChecks.Compose(size, null, owned)) {
                    Rectangle[] regions = Locate(canvas, 0);
                    Check(!PanelPresence.Missing(canvas, regions), label + "未变误撤");
                    Check(PanelPresence.Missing(closed, regions), label + "关闭未撤");
                    using (var g = Graphics.FromImage(closed))
                        g.DrawImageUnscaled(panel, regions[0].X + px, regions[0].Y);
                    Check(PanelPresence.Missing(closed, regions), label + "水平移动未撤");
                    Check(!PanelPresence.Missing(closed, Locate(closed, 0)), label + "新位置误撤");
                }
            }
        }

        internal static void Run() {
            foreach (int px in new[] { 24, 36 })
                foreach (bool shop in new[] { false, true })
                    foreach (bool textured in new[] { false, true }) Panel(px, shop, textured);

            foreach (int n in new[] { 3, 4 })
            foreach (int width in new[] { 1280, 1920 }) {
                int height = width * 9 / 16;
                double scale = width == 1280 ? .75 : 1;
                using (var canvas = SeparateChecks.Draw(width, height, n, scale, "")) {
                    Rectangle[] cards = Locate(canvas, n);
                    Check(!PanelPresence.Missing(canvas, cards), "分立卡误撤 " + width + "/" + n);
                    for (int i = 0; i < n; i++)
                        using (var fewer = SeparateChecks.Draw(width, height, n, scale, "缺" + i))
                            Check(PanelPresence.Missing(fewer, cards), "漏撤单卡 " + i);
                }
            }

            using (var canvas = new Bitmap(640, 480))
            using (var panel = RegionReaderChecks.Draw(528, 240, 24, true, "装备商店", "", "出售|购买"))
            using (var owned = RegionReaderChecks.Draw(360, 80, 24, false, "已选强化0")) {
                using (var g = Graphics.FromImage(canvas)) {
                    g.Clear(Color.FromArgb(26, 26, 113));
                    g.DrawImageUnscaled(panel, 0, 0);
                    g.DrawImageUnscaled(owned, 12, 380);
                }
                Rectangle[] regions = Locate(canvas, 0);
                Check(!PanelPresence.Missing(canvas, regions), "贴边低对比度误撤");
                using (var g = Graphics.FromImage(canvas)) {
                    g.FillRectangle(Brushes.SlateGray, regions[0]);
                    g.DrawImageUnscaled(panel, 0, 24);
                }
                Check(PanelPresence.Missing(canvas, regions), "垂直移动未撤");
                Check(PanelPresence.Missing(canvas, new[] { new Rectangle(500, 0, 200, 60) }), "越界未撤");
                Check(PanelPresence.Missing(canvas, new Rectangle[0]), "空区域未撤");
            }
        }
    }
}
