using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    public static class RegionReaderChecks {
        internal static Bitmap Draw(int width, int height, int pixels, bool dark, params string[] rows) {
            var bitmap = new Bitmap(width, height);
            using (var g = Graphics.FromImage(bitmap))
            using (var font = new Font("Microsoft YaHei", pixels, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center }) {
                g.Clear(dark ? Color.MidnightBlue : Color.Ivory);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                for (int y = 0; y < rows.Length; y++) {
                    var cells = rows[y].Split('|');
                    for (int x = 0; x < cells.Length; x++)
                        g.DrawString(cells[x], font, dark ? Brushes.White : Brushes.Black,
                            width * (x + .5f) / cells.Length, (y + .5f) * height / rows.Length - pixels * .65f, format);
                }
            }
            return bitmap;
        }

        static void Check(bool success, string reason) {
            if (!success) throw new Exception("局部识别失败：" + reason);
        }

        public static void Run() {
            var timer = Stopwatch.StartNew();
            var reader = new RegionReader();
            int count;
            const string options = "火上浇油|循环往复|坦克引擎";
            using (var b = Draw(960, 380, 32, false, "选择强化", options, "可刷新|已刷新|可刷新", "剩余刷新2次")) {
                var f = reader.Read(b, out count);
                Check(count == -1 && f.Phase == Phase.Cards && f.Tier == "金色" && string.Join("|", f.Names) == options, "三列名称与品质");
                Check(f.Remaining == 2 && f.CanReroll != null && f.CanReroll.SequenceEqual(new[] { true, false, true }), "总次数和各列状态");
                Check(f.Anchors.Length == 3 && f.Anchors[0].Contains(160, 142) && f.Anchors[2].Contains(800, 237), "卡片位置");
            }
            using (var b = Draw(1152, 248, 36, true, "选择强化", options, "剩余刷新")) {
                var f = reader.Read(b, out count);
                Check(f.Phase == Phase.Cards && f.Remaining == -1 && f.CanReroll == null, "深底宽图无清晰数字");
            }
            using (var b = Draw(640, 210, 32, false, "已选强化2", "火上浇油|坦克引擎")) {
                var f = reader.Read(b, out count);
                Check(count == 2 && f.Phase == Phase.Chosen && f.Names.Contains("火上浇油") && f.Names.Contains("坦克引擎"), "已选完整记录");
            }
            using (var b = Draw(640, 210, 32, false, "已选强化2", "火上浇油"))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "已选缺项");
            using (var b = Draw(720, 300, 32, true, "装备商店", "", "出售|购买")) {
                var f = reader.Read(b, out count);
                Check(f.Phase == Phase.Shop && f.Anchors.Length == 1 && f.Anchors[0].Contains(540, 250) && count == -1, "商店锚点");
            }
            using (var b = Draw(720, 300, 32, true, "装备商店", "", ""))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "商店证据消失");
            using (var b = Draw(960, 220, 32, false, "选择强化", "火上浇油|循环往复|循环往复"))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "重复候选");
            using (var b = Draw(640, 120, 32, false, "已选强化0")) {
                var f = reader.Read(b, out count);
                Check(count == 0 && f.Phase == Phase.Chosen && f.Names.Length == 0, "首轮明确零项");
            }
            using (var b = Draw(640, 210, 32, false, "已选强化1", "火上浇油")) {
                var f = reader.Read(b, out count);
                Check(count == 1 && f.Phase == Phase.Chosen && f.Names.SequenceEqual(new[] { "火上浇油" }), "完整单项");
            }
            using (var b = Draw(640, 210, 32, false, "已选强化", "火上浇油"))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "已选无数量");
            using (var b = Draw(960, 260, 32, false, "选择强化", "火上浇油|测试专用|坦克引擎"))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "未知词不能补齐");
            using (var b = Draw(960, 220, 32, false, options))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "孤立名称不能推导面板");
            Console.WriteLine("原创局部位图 12 张（含初始化）共 {0} ms", timer.ElapsedMilliseconds);
        }
    }
}
