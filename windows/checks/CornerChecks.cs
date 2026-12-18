using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 五格外右下角的原生跨帧回归。只用原创图案和 Analysis.Scan / Commit 的公开结果，
    // 不直接调用角落检查函数，避免把某一版实现细节当成验收预期。
    internal static class CornerChecks {
        const int Width = 1920, Height = 1080;
        static readonly Size CanvasSize = new Size(Width, Height);
        static readonly string[] CardTitles = { "火上浇油", "循环往复", "坦克引擎", "吞噬灵魂" };
        // 五项都对应只含一个名称的图案组；用来确认整块五格确实已读满。
        static readonly string[] ShopPicks = { "钢化你心", "升级：献祭", "黎明使者的坚决", "不动如山", "吞噬灵魂" };
        const string ExtraName = "灵巧";

        static void Check(bool pass, string message) {
            if (!pass) throw new InvalidOperationException("右下角验证失败：" + message);
        }

        static void Expect(Advice advice, Placement placement, int expected, string tag) {
            Check(advice.Tips.Length == expected && placement.Strips.Length == expected,
                tag + " 建议=" + advice.Tips.Length + " 贴条=" + placement.Strips.Length + " 预期=" + expected);
        }

        // 在 1920x1080 的自绘场景里，以 228x159 面板左上角为基准补右下角图案。
        // (153,81) 是实验中额外图案的起点；五格样例保持不动。
        static Bitmap Corner(Bitmap source, int left, int top, int tile) {
            Bitmap copy = new Bitmap(source.Width, source.Height);
            try {
                using (Graphics g = Graphics.FromImage(copy))
                using (Bitmap icon = GridChecks.Tile(tile, 60, false)) {
                    g.DrawImageUnscaled(source, 0, 0);
                    g.DrawImageUnscaled(icon, left + 153, top + 81);
                }
                return copy;
            } catch {
                copy.Dispose();
                throw;
            }
        }

        // 与待选槽、已选变化检查相同的商店和五格面板位置。
        static Bitmap ShopScene(int[] tiles) {
            Bitmap canvas = new Bitmap(Width, Height);
            try {
                using (Graphics g = Graphics.FromImage(canvas))
                using (Bitmap store = RegionReaderChecks.Draw(720, 300, 32, true, "装备商店", "", "出售|购买"))
                using (Bitmap panel = GridChecks.Panel(60, tiles)) {
                    g.Clear(Color.SlateGray);
                    g.DrawImageUnscaled(store, 600, 100);
                    g.DrawImageUnscaled(panel, 20, 900);
                }
                return canvas;
            } catch {
                canvas.Dispose();
                throw;
            }
        }

        // 从一个全新的 Analysis 开始：空白右下两帧正常显示，冲突帧撤回，
        // 再回到原样后仍须先撤销一帧、第二帧才重新确认候选。
        static void PendingConflict(OwnedGrid grid, Bitmap normal, Bitmap conflict, string[] titles, string tag) {
            var app = new Analysis(grid);
            long time = 0;
            Action<Bitmap, int, bool> step = (scene, expected, rejected) => {
                var input = app.Scan(AnalysisChecks.Sample("芮尔"), "右下边界", scene);
                Check(rejected ? input == null : input != null,
                    tag + (rejected ? " 冲突帧应被拒绝" : " 正常帧应被识别"));
                Placement placement;
                var advice = app.Commit(input, time += 100, 1, out placement);
                Expect(advice, placement, expected, tag);
                if (expected > 0)
                    Check(advice.Tips.Select(v => v.Title).SequenceEqual(titles), tag + " 候选顺序");
            };
            step(normal, 0, false);
            step(normal, titles.Length, false);
            step(conflict, 0, true);
            step(normal, 0, false);
            step(normal, titles.Length, false);
        }

        // 右下角显式空槽是合法图案，换用它不能中断已确认的待选建议。
        static void PendingEmptyAllowed(OwnedGrid grid, Bitmap normal, Bitmap emptySlot, string[] titles, string tag) {
            var app = new Analysis(grid);
            long time = 0;
            Action<Bitmap, int> step = (scene, expected) => {
                var input = app.Scan(AnalysisChecks.Sample("芮尔"), "右下边界", scene);
                Check(input != null && input.Panel != null && input.Panel.HasAvailableSlot && input.Count == 0,
                    tag + " 合法空槽应保持待选可读");
                Placement placement;
                var advice = app.Commit(input, time += 100, 1, out placement);
                Expect(advice, placement, expected, tag);
                if (expected > 0)
                    Check(advice.Tips.Select(v => v.Title).SequenceEqual(titles), tag + " 候选顺序");
            };
            step(normal, 0);
            step(normal, titles.Length);
            step(emptySlot, titles.Length);
            step(emptySlot, titles.Length);
        }

        // 连续三帧出现额外图案，不能继续显示基于原五项的推荐。
        static void ShopSixth(OwnedGrid grid, Bitmap five, Bitmap six) {
            var app = new Analysis(grid);
            long time = 0;
            foreach (var scene in new[]{five,five,six,six,six,five,five}) {
                var input=app.Scan(AnalysisChecks.Sample("芮尔"),"右下商店",scene);
                if (scene==six) Check(input==null,"商店多出图案应拒绝");
                else Check(input!=null && input.Count==5 && input.History!=null &&
                    input.History.Names.SequenceEqual(ShopPicks),"商店五项应逐个确认");
                Placement placement;
                var advice=app.Commit(input,time+=100,1,out placement);
                Expect(advice,placement,time==200 || time==700 ? 1 : 0,"商店五项撤回和恢复 "+time);
            }
        }

        internal static void Run() {
            var groups = GameData.Augments.Values.GroupBy(a => a.SmallIcon).ToArray();
            var ids = groups.Select((g, i) => new { g.Key, Id = i + 1 }).ToDictionary(x => x.Key, x => x.Id);
            Func<string, int> code = name => {
                AugInfo info;
                Check(GameData.Augments.TryGetValue(name, out info), "目录缺少 " + name);
                var group = groups.FirstOrDefault(g => g.Key == info.SmallIcon);
                Check(group != null && group.Count() == 1, name + " 必须是可单独确认的唯一图案");
                return ids[info.SmallIcon];
            };
            Check(ShopPicks.Distinct().Count() == ShopPicks.Length, "商店五项需互不相同");
            int[] shopTiles = ShopPicks.Select(code).ToArray();
            Check(shopTiles.Distinct().Count() == 5, "商店五项需使用不同图案");
            int extra = code(ExtraName);
            Check(!shopTiles.Contains(extra), "第六个图案须不同于商店五项");

            var grid = OpeningStream.References();
            int conflicts = 0, legal = 0;
            for (int columns = 3; columns <= 4; columns++) {
                string[] titles = CardTitles.Take(columns).ToArray();
                using (Bitmap normal = OpeningStream.Pending(CanvasSize, columns)) {
                    // 1920x1080 时 Pending 的高度与原图一致，面板左上角为 (10, 911)。
                    int panelTop = Height - (int)Math.Round(159 * (Width / 1920.0)) - 10;
                    using (Bitmap extraChosen = Corner(normal, 10, panelTop, extra))
                    using (Bitmap extraPending = Corner(normal, 10, panelTop, OpeningStream.AvailableTile))
                    using (Bitmap unknown = Corner(normal, 10, panelTop, 999))
                    using (Bitmap emptySlot = Corner(normal, 10, panelTop, 0)) {
                        string label = columns + "栏 ";
                        PendingConflict(grid, normal, extraChosen, titles, label + "额外已选"); conflicts++;
                        PendingConflict(grid, normal, extraPending, titles, label + "额外待选"); conflicts++;
                        PendingConflict(grid, normal, unknown, titles, label + "未知图案"); conflicts++;
                        PendingEmptyAllowed(grid, normal, emptySlot, titles, label + "显式空槽"); legal++;
                    }
                }
            }

            using (Bitmap five = ShopScene(shopTiles))
            using (Bitmap six = Corner(five, 20, 900, extra)) {
                ShopSixth(grid, five, six);
            }
            Console.WriteLine("右下角通过：三/四栏冲突 {0} 组，合法空槽 {1} 组，商店五项后第六图案 1 组", conflicts, legal);
        }
    }
}
