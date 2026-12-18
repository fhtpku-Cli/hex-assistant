using System;
using System.Drawing;

namespace HexAssistant {
    internal static class ShopMotionChecks {
        internal static void Run() {
            Replay(1280, 720, 24, 1f);
            Replay(1920, 1080, 36, 1.5f);
        }

        static void Replay(int width, int height, int px, float scale) {
            var engine = new Analysis();
            string sample = AnalysisChecks.Sample("芮尔");
            long time = 0;
            using (var canvas = new Bitmap(width, height))
            using (var shop = RegionReaderChecks.Draw(22*px, 10*px, px, true, "装备商店", "", "出售|购买"))
            using (var owned = RegionReaderChecks.Draw(16*px, 6*px, px, false, "已选强化1", "吞噬灵魂")) {
                var bounds = new Rectangle(Point.Empty, canvas.Size);
                var left = new Rectangle(px, px, shop.Width, shop.Height);
                var middle = new Rectangle((width - shop.Width)/2, 2*px, shop.Width, shop.Height);
                var right = new Rectangle(width - px - shop.Width, px, shop.Width, shop.Height);
                var bottom = new Rectangle(px, height - px - owned.Height, owned.Width, owned.Height);
                var beside = new Rectangle(left.Right + px/2, left.Top, owned.Width, owned.Height);

                Action<Rectangle, Rectangle, bool> step = (store, history, visible) => {
                    using (var g = Graphics.FromImage(canvas)) {
                        g.Clear(Color.SlateGray);
                        if (!store.IsEmpty) g.DrawImageUnscaled(shop, store.Location);
                        g.DrawImageUnscaled(owned, history.Location);
                    }
                    time += 100;
                    string tag = "商店移动 " + width + " t=" + time + " ";
                    var input = engine.Scan(sample, "shop-motion", canvas);
                    if (input == null || input.Owned != history || input.Count != 1 ||
                        input.History == null || input.History.Names.Length != 1 || input.History.Names[0] != "吞噬灵魂" ||
                        (store.IsEmpty ? input.Panel.Phase != Phase.Quiet : input.Panel.Phase != Phase.Shop ||
                        input.Panel.Anchors.Length != 1 || input.Panel.Anchors[0] != store))
                        throw new InvalidOperationException(tag + "面板定位错误");
                    Placement layout;
                    var advice = engine.Commit(input, time, scale, out layout);
                    int expected = visible ? 1 : 0;
                    if (advice.Tips.Length != expected || layout.Strips.Length != expected ||
                        !layout.Summary.IsEmpty || !String.IsNullOrEmpty(advice.Refresh))
                        throw new InvalidOperationException(tag + "预期贴条 " + expected + "，实际 " + layout.Strips.Length);
                    if (!visible) return;
                    var strip = layout.Strips[0];
                    var near = Rectangle.Inflate(store, px, px);
                    if (!near.IntersectsWith(strip) || strip.Width <= 0 || strip.Height <= 0 || !bounds.Contains(strip) ||
                        strip.IntersectsWith(store) || strip.IntersectsWith(history) ||
                        (history == bottom && (store == left ? strip.Left <= store.Right : strip.Right >= store.Left)))
                        throw new InvalidOperationException(tag + "贴条越界、遮挡或未跟随 " + strip);
                };

                // 同一窗口左右拖动，位置变化后等新位置连续两帧一致。
                step(left, bottom, false);
                step(left, bottom, true);
                step(middle, bottom, false);
                step(right, bottom, false);
                step(right, bottom, true);
                step(left, bottom, false);
                step(left, bottom, true);
                step(Rectangle.Empty, bottom, false);

                // 重新开店时，已选框占用原本可用的右侧，商店下方仍有足够空间。
                step(left, beside, false);
                step(left, beside, true);
                step(Rectangle.Empty, beside, false);
            }
        }
    }
}
