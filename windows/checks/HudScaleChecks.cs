using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 只验证双列已选栏在窗口宽高不变时按底部中心单独缩放。
    // 与 DockSizeChecks 一样用原创图标独立画裁图，不调用生产定位器；
    // 设计高度只决定自绘坐标，Decode 收到的仍是实际窗口与整栏外框。
    internal static class HudScaleChecks {
        static readonly string[] Picks = { "钢化你心", "升级：献祭", "黎明使者的坚决", "吞噬灵魂" };
        static readonly int[] DesignHeights = { 720, 810, 864, 900, 972, 1080, 1188, 1260 };
        static readonly Size[] Clients = {
            new Size(1920, 1080), new Size(2560, 1440), new Size(1600, 900),
            new Size(1920, 1200), new Size(3440, 1440), new Size(1600, 1200),
            new Size(2560, 1080), new Size(3840, 2160)
        };
        static readonly string[] Faults = { "额外", "下方额外", "缺格", "缺字", "未知", "遮挡", "重复" };
        static readonly string[] Keys = GameData.Augments.Values.Select(a => a.SmallIcon).Distinct().ToArray();

        static int Icon(string name) { return Array.IndexOf(Keys, GameData.Augments[name].SmallIcon) + 1; }
        static void Check(bool ok, string tag) { if (!ok) throw new Exception("已选栏独立缩放：" + tag); }

        // s 为设计高度相对 1200 的比例，不是窗口高度相对 1200 的比例。
        static Rectangle Box(Size client, double designHeight, bool right) {
            double scale = designHeight / 1200.0;
            int width = (int)Math.Round(228 * scale);
            int height = (int)Math.Round(159 * scale);
            int x = (int)Math.Round(client.Width * .5 + (right ? 413 : -676) * scale);
            return new Rectangle(x, client.Height - height, width, height);
        }

        // 把窗口宽度和设计高度代入 DockSizeChecks 的测量公式，求得设计画布里的四格，
        // 再随外框平移到实际窗口底边；不读取窗口高度来缩放格子。
        static Rectangle[] Cells(Size client, double designHeight, Rectangle box, bool right) {
            double scale = designHeight / 1200.0;
            double frameWidth = designHeight * 16.0 / 9.0;
            double frameLeft = (client.Width - frameWidth) * .5 + (right ? 1089 * scale : 0);
            int side = (int)Math.Round(designHeight * .05);
            double virtualTop = designHeight - box.Height;
            var cells = new Rectangle[4];
            for (int i = 0; i < 4; i++) {
                int x = (int)Math.Round(frameLeft + frameWidth * (i % 2 == 0 ? .23595 : .26795) - side * .5) - box.X;
                int y = (int)Math.Round(designHeight * (i < 2 ? .9049 : .9618) - side * .5 - virtualTop);
                cells[i] = new Rectangle(x, y, side, side);
            }
            return cells;
        }

        static Bitmap Scene(Size client, bool right, double designHeight, int count, string fault) {
            var box = Box(client, designHeight, right);
            var cells = Cells(client, designHeight, box, right);
            double scale = designHeight / 1200.0;
            int side = (int)Math.Round(designHeight * .05);
            var image = new Bitmap(box.Width, box.Height);
            using (var g = Graphics.FromImage(image)) {
                g.Clear(Color.Ivory);
                for (int i = 0; i < 4; i++) {
                    int key = i < count ? Icon(Picks[i]) : 0;
                    if (fault == "缺格" && i == 1) key = 0;
                    if (fault == "未知" && i == 3) key = 1357;
                    if (fault == "重复" && i == 1) key = Icon(Picks[0]);
                    using (var tile = GridChecks.Tile(key, 60, true))
                        g.DrawImage(tile, cells[i].X, cells[i].Y, cells[i].Width, cells[i].Height);
                }
                if (fault == "额外" || fault == "下方额外")
                    using (var tile = GridChecks.Tile(Icon("不动如山"), 60, true))
                        g.DrawImage(tile, (int)(15 * scale), (int)((fault == "额外" ? 12 : 81) * scale), side, side);
                if (fault == "遮挡") g.FillRectangle(Brushes.SlateGray, cells[3]);
                // 遮住一半的图案既不是空槽，也不能被当成完整已选图标。
                if (fault == "缺字") g.FillRectangle(Brushes.Ivory, cells[0].X + cells[0].Width / 2, cells[0].Y, cells[0].Width - cells[0].Width / 2, cells[0].Height);
            }
            return image;
        }

        // 外框大小不匹配时，连裁图尺寸也一并改成错误外框，避免只测到 box.Size!=panel.Size。
        static Bitmap Resize(Bitmap source, int widthDelta, int heightDelta) {
            var image = new Bitmap(source.Width + widthDelta, source.Height + heightDelta);
            using (var g = Graphics.FromImage(image)) {
                g.Clear(Color.Ivory);
                int y = heightDelta > 0 ? heightDelta : 0;
                g.DrawImageUnscaled(source, 0, y);
            }
            return image;
        }

        // 窗口保持不变。外框整数尺寸恰好等于默认值但偏离默认锚点时，按错位处理。
        static void Fractional(OwnedGrid grid) {
            var client = new Size(1920, 1080);
            int valid = 0, rejected = 0;
            foreach (bool right in new[] { false, true }) {
                var normal = Box(client, client.Height, right);
                for (double h = 610; h < 1651; h += .25) using (var panel = Scene(client, right, h, 4, "")) {
                    var box = Box(client, h, right);
                    string[] keys; bool pending, compact;
                    var seen = grid.Decode(panel, null, out keys, out pending, box, client, out compact);
                    string tag = (right ? "右" : "左") + h;
                    if (box.Size == normal.Size && Math.Abs(box.X - (right ? 1331.7 : 351.6)) > 1) {
                        Check(!compact && seen == null && keys == null, tag + " 默认大小但位置错误");
                        rejected++;
                    } else {
                        Check(compact && !pending && seen != null && seen.Names.SequenceEqual(Picks), tag + " 非整数比例漏读");
                        valid++;
                    }
                }
            }
            Console.WriteLine("连续缩放：完整读回={0} 原大小错位拒绝={1}", valid, rejected);
        }

        internal static void Matrix() {
            var watch = Stopwatch.StartNew();
            var grid = OpeningStream.References();
            Fractional(grid);
            int positives = 0, negatives = 0;
            foreach (var client in Clients) foreach (bool right in new[] { false, true })
            foreach (int designHeight in DesignHeights) {
                var box = Box(client, designHeight, right);
                string where = client.Width + "×" + client.Height + " 设计高度=" + designHeight + (right ? " 右" : " 左");
                for (int count = 0; count <= 4; count++) using (var panel = Scene(client, right, designHeight, count, "")) {
                    string[] keys; bool pending, compact;
                    var seen = grid.Decode(panel, null, out keys, out pending, box, client, out compact);
                    Check(compact, where + " 正常双列定位 数量=" + count);
                    Check(!pending && seen != null && seen.Phase == Phase.Chosen &&
                        seen.Names.SequenceEqual(Picks.Take(count)), where + " 正常已选 数量=" + count);
                    Check(keys != null && keys.Length == count &&
                        keys.SequenceEqual(Picks.Take(count).Select(n => GameData.Augments[n].SmallIcon)), where + " 正常图案键 数量=" + count);
                    positives++;
                }
                foreach (string fault in Faults) using (var panel = Scene(client, right, designHeight, 4, fault)) {
                    string[] keys; bool pending, compact;
                    var seen = grid.Decode(panel, null, out keys, out pending, box, client, out compact);
                    bool marginFault = fault == "额外" || fault == "下方额外";
                    Check(seen == null && keys == null && !pending, where + " 反例误认 " + fault);
                    Check(compact == !marginFault, where + " 反例定位路径 " + fault);
                    negatives++;
                }
                using (var panel = Scene(client, right, designHeight, 4, "")) {
                    foreach (var shift in new[] { new Point(4, 0), new Point(-4, 0), new Point(0, -1), new Point(0, -2), new Point(0, 1) }) {
                        var moved = box; moved.Offset(shift);
                        string[] keys; bool pending, compact;
                        var seen = grid.Decode(panel, null, out keys, out pending, moved, client, out compact);
                        Check(!compact && seen == null && keys == null && !pending, where + " 锚点错位 " + shift);
                        negatives++;
                    }
                    // 同一张可用裁图换用错误外框，必须被拒绝。
                    foreach (int delta in new[] { -2, 2 }) {
                        var wider = box; wider.Width += delta;
                        string[] keys; bool pending, compact;
                        var seen = grid.Decode(panel, null, out keys, out pending, wider, client, out compact);
                        Check(!compact && seen == null && keys == null && !pending, where + " 外框宽不匹配 " + delta);
                        negatives++;
                    }
                }
                foreach (int delta in new[] { -2, 2 }) {
                    var wrong = box; wrong.Width += delta;
                    using (var original = Scene(client, right, designHeight, 4, ""))
                    using (var panel = Resize(original, delta, 0)) {
                        string[] keys; bool pending, compact;
                        var seen = grid.Decode(panel, null, out keys, out pending, wrong, client, out compact);
                        Check(!compact && seen == null && keys == null && !pending, where + " 裁图宽不匹配 " + delta);
                        negatives++;
                    }
                    using (var source = Scene(client, right, designHeight, 4, "")) {
                        var wrongHeight = box; wrongHeight.Height += delta; wrongHeight.Y -= delta;
                        using (var panel = Resize(source, 0, delta)) {
                            string[] keys; bool pending, compact;
                            var seen = grid.Decode(panel, null, out keys, out pending, wrongHeight, client, out compact);
                            Check(!compact && seen == null && keys == null && !pending, where + " 裁图高不匹配 " + delta);
                            negatives++;
                        }
                    }
                }
            }
            Console.WriteLine("已选栏独立缩放：窗口={0} 设计高度={1} 左右={2} 正例={3} 反例={4} 耗时={5} ms",
                Clients.Length, DesignHeights.Length, 2, positives, negatives, watch.ElapsedMilliseconds);
        }
    }
}
