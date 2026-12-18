using System;
using System.Drawing;

namespace HexAssistant {
    public static class PanelLocatorChecks {
        static void Check(Bitmap canvas, Rectangle panel, Rectangle owned) {
            Rectangle a, b;
            bool ok = PanelLocator.Locate(canvas, out a, out b);
            if (ok != !panel.IsEmpty || a != panel || b != owned)
                throw new Exception(String.Format("画布定位失败，预期 {0} / {1}，得到 {2} / {3}", panel, owned, a, b));
        }

        static Rectangle Paste(Bitmap canvas, Bitmap block, int x, int y) {
            using (var g = Graphics.FromImage(canvas)) g.DrawImageUnscaled(block, x, y);
            return new Rectangle(x, y, block.Width, block.Height);
        }

        public static void Run() {
            Check(null, Rectangle.Empty, Rectangle.Empty);
            foreach (bool dark in new[] { false, true }) {
                using (var canvas = new Bitmap(1440, 810))
                using (var cards = RegionReaderChecks.Draw(960, 380, 32, dark, "选择强化",
                    "火上浇油|循环往复|坦克引擎", "可刷新|已刷新|可刷新", "剩余刷新2次"))
                using (var empty = RegionReaderChecks.Draw(640, 120, 32, dark, "已选强化0")) {
                    using (var g = Graphics.FromImage(canvas)) g.Clear(Color.SlateGray);
                    Check(canvas, Rectangle.Empty, Rectangle.Empty);
                    var a = Paste(canvas, cards, 359, 59);
                    Check(canvas, Rectangle.Empty, Rectangle.Empty);
                    var b = Paste(canvas, empty, 0, 690);
                    Check(canvas, a, b);
                    Paste(canvas, empty, 721, 612);
                    Check(canvas, Rectangle.Empty, Rectangle.Empty);
                }
                using (var canvas = new Bitmap(1440, 810))
                using (var shop = RegionReaderChecks.Draw(720, 300, 32, dark, "装备商店", "", "出售|购买"))
                using (var owned = RegionReaderChecks.Draw(640, 210, 32, dark, "已选强化1", "火上浇油")) {
                    var b = Paste(canvas, owned, 27, 16);
                    var a = Paste(canvas, shop, 720, 34);
                    Check(canvas, a, b);
                }
            }
            using (var canvas = new Bitmap(833, 1011))
            using (var cards = RegionReaderChecks.Draw(581, 237, 19, true, "山间茶馆", "梅花|桂花|桃花", "早|中|晚", ""))
            using (var owned = RegionReaderChecks.Draw(421, 149, 21, false, "收藏册", "山川|湖泊")) {
                using (var g = Graphics.FromImage(canvas)) {
                    g.Clear(Color.SteelBlue);
                    g.FillRectangle(Brushes.Orange, 351, 445, 340, 110);
                }
                var b = Paste(canvas, owned, 114, 121);
                var a = Paste(canvas, cards, 31, 685);
                Check(canvas, a, b);
            }
            using (var canvas = new Bitmap(1007, 793))
            using (var cards = RegionReaderChecks.Draw(611, 221, 20, true, "航线", "东岸|北港|西湾", "今日出发"))
            using (var owned = RegionReaderChecks.Draw(537, 175, 20, false, "收藏", "春|夏|秋")) {
                foreach (var tile in new[] { cards, owned }) {
                    int bg = tile.GetPixel(0, 0).ToArgb();
                    for (int y = 0; y < tile.Height; y++)
                        for (int x = 0; x < tile.Width; x++)
                            if (tile.GetPixel(x, y).ToArgb() == bg)
                                tile.SetPixel(x, y, tile == cards ? Color.DarkSlateGray : Color.LightPink);
                }
                var a = Paste(canvas, cards, 396, 0);
                var b = Paste(canvas, owned, 470, 618);
                Check(canvas, a, b);
            }
            using (var canvas = new Bitmap(1081, 619))
            using (var three = RegionReaderChecks.Draw(612, 181, 23, false, "站点", "东|南|北")) {
                Paste(canvas, three, 0, 0);
                Paste(canvas, three, 300, 275);
                Check(canvas, Rectangle.Empty, Rectangle.Empty);
            }
        }
    }
}
