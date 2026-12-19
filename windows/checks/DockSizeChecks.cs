using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 只验证双列底部的尺寸几何和图案完整性。独立按 16:9 测量常量画裁出的已选栏，
    // 不调用生产定位；客户端尺寸只作为 Decode 的输入，不分配整屏 4K 画布。
    internal static class DockSizeChecks {
        static readonly string[] Picks = { "钢化你心", "升级：献祭", "黎明使者的坚决", "吞噬灵魂" };
        static readonly string[] Faults = { "额外", "下方额外", "缺格", "遮挡", "未知" };
        static readonly string[] Keys = GameData.Augments.Values.Select(a => a.SmallIcon).Distinct().ToArray();
        static readonly Size[] Sizes = {
            new Size(1280,800), new Size(1440,900), new Size(1680,1050), new Size(1920,1200),
            new Size(2560,1600), new Size(3840,2400), new Size(1024,768), new Size(1600,1200),
            new Size(1280,1024), new Size(2256,1504), new Size(2160,1440), new Size(2560,1080),
            new Size(3440,1440), new Size(3840,1600), new Size(5120,1440)
        };

        static int Icon(string name) { return Array.IndexOf(Keys, GameData.Augments[name].SmallIcon) + 1; }
        static void Check(bool ok, string tag) { if (!ok) throw new Exception("双列底部尺寸：" + tag); }

        // 16:9 基准下外框左边缘为中心减 676*H/1200；换到右边只平移 1089*H/1200。
        static Rectangle Box(Size client, bool right) {
            double scale = client.Height / 1200.0;
            int width = (int)Math.Round(228 * scale);
            int height = (int)Math.Round(159 * scale);
            int x = (int)Math.Round(client.Width * .5 - 676 * scale + (right ? 1089 * scale : 0));
            return new Rectangle(x, client.Height - height, width, height);
        }

        // 宽高比变化时只平移 16:9 测量帧以对齐窗口水平中心，不横向拉伸，也不镜像格序。
        static Rectangle[] Cells(Size client, Rectangle box, bool right) {
            double scale = client.Height / 1200.0;
            double frameWidth = client.Height * 16.0 / 9.0;
            double frameLeft = (client.Width - frameWidth) * .5 + (right ? 1089 * scale : 0);
            int side = (int)Math.Round(client.Height * .05);
            var cells = new Rectangle[4];
            for (int i = 0; i < 4; i++) {
                int x = (int)Math.Round(frameLeft + frameWidth * (i % 2 == 0 ? .23595 : .26795) - side * .5) - box.X;
                int y = (int)Math.Round(client.Height * (i < 2 ? .9049 : .9618) - side * .5) - box.Y;
                cells[i] = new Rectangle(x, y, side, side);
            }
            return cells;
        }

        static Bitmap Scene(Size client, bool right, int count, string fault) {
            var box = Box(client, right);
            var cells = Cells(client, box, right);
            double scale = client.Height / 1200.0;
            int side = (int)Math.Round(client.Height * .05);
            var image = new Bitmap(box.Width, box.Height);
            using (var g = Graphics.FromImage(image)) {
                g.Clear(Color.Ivory);
                for (int i = 0; i < 4; i++) {
                    int key = i < count ? Icon(Picks[i]) : 0;
                    // 中间留空但后面仍有已选图案，不能被压缩成较少的已选数量。
                    if (fault == "缺格" && i == 1) key = 0;
                    if (fault == "未知" && i == 3) key = 1357;
                    using (var tile = GridChecks.Tile(key, 60, true))
                        g.DrawImage(tile, cells[i].X, cells[i].Y, cells[i].Width, cells[i].Height);
                }
                if (fault == "额外" || fault == "下方额外")
                    using (var tile = GridChecks.Tile(Icon("不动如山"), 60, true))
                        g.DrawImage(tile, (int)(15 * scale), (int)((fault == "额外" ? 12 : 81) * scale), side, side);
                if (fault == "遮挡") g.FillRectangle(Brushes.SlateGray, cells[3]);
            }
            return image;
        }

        internal static void Matrix() {
            var watch = Stopwatch.StartNew();
            var grid = OpeningStream.References();
            int positives = 0, negatives = 0, shifted = 0;
            foreach (var client in Sizes) foreach (bool right in new[] { false, true }) {
                var box = Box(client, right);
                string where = client.Width + "×" + client.Height + (right ? " 右" : " 左");
                for (int count = 0; count <= 4; count++) using (var panel = Scene(client, right, count, "")) {
                    string[] keys; bool pending, compact;
                    var seen = grid.Decode(panel, null, out keys, out pending, box, client, out compact);
                    Check(compact, where + " 正常双列定位 数量=" + count);
                    Check(!pending && seen != null && seen.Phase == Phase.Chosen &&
                        seen.Names.SequenceEqual(Picks.Take(count)), where + " 正常已选 数量=" + count);
                    Check(keys != null && keys.Length == count, where + " 正常图案键 数量=" + count);
                    positives++;
                }
                using (var panel = Scene(client, right, 4, "")) {
                    // 同一面板在可接受的外框误差内整体平移，不能改变格内采样。
                    double anchor=client.Width*.5+(right ? 413 : -676)*client.Height/1200.0;
                    foreach (int dx in new[] {-1,1}) {
                        var moved = box; moved.Offset(dx,0);
                        if (Math.Abs(moved.Left-anchor)>1) continue;
                        string[] keys; bool pending, compact;
                        var seen = grid.Decode(panel, null, out keys, out pending, moved, client, out compact);
                        Check(compact && seen!=null && seen.Names.SequenceEqual(Picks), where + " 整栏取整 " + dx);
                        shifted++;
                    }
                    foreach (var shift in new[] { new Point(4,0), new Point(-4,0), new Point(0,-2) }) {
                        var moved = box; moved.Offset(shift);
                        string[] keys; bool pending, compact;
                        var seen = grid.Decode(panel, null, out keys, out pending, moved, client, out compact);
                        Check(!compact && seen == null && keys == null, where + " 锚点错位 " + shift);
                        negatives++;
                    }
                }
                foreach (string fault in Faults) using (var panel = Scene(client, right, 4, fault)) {
                    string[] keys; bool pending, compact;
                    var seen = grid.Decode(panel, null, out keys, out pending, box, client, out compact);
                    bool marginFault = fault == "额外" || fault == "下方额外";
                    Check(seen == null && keys == null && !pending, where + " 反例误认 " + fault);
                    Check(compact == !marginFault, where + " 反例定位路径 " + fault);
                    negatives++;
                }
            }
            Console.WriteLine("双列底部尺寸：非16:9分辨率={0} 左右={1} 正例={2} 反例={3} 平移={4} 耗时={5} ms",
                Sizes.Length, 2, positives, negatives, shifted, watch.ElapsedMilliseconds);
        }
    }
}
