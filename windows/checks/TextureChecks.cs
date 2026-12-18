using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    // 全部为内存中独立绘制的合成输入。统计单位是一对连续采样，不代表实局准确率。
    internal static class TextureChecks {
        enum Scene { CardsZero, CardsOne, ShopZero, ShopOne, Missing, Duplicate, Conflict, Competing, NoBuy }
        const string Options = "火上浇油|循环往复|坦克引擎";

        static void Surface(Graphics g, Rectangle box, Color from, Color to) {
            using (var fill = new LinearGradientBrush(box, from, to, 27f))
            using (var grain = new HatchBrush(HatchStyle.Percent10, Color.FromArgb(5, Color.White), Color.Transparent)) {
                g.FillRectangle(fill, box);
                g.FillRectangle(grain, box);
            }
        }

        static void Block(Graphics g, Font font, Rectangle box, params string[] rows) {
            Surface(g, box, Color.FromArgb(23, 35, 48), Color.FromArgb(37, 49, 62));
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center }) {
                for (int r = 0; r < rows.Length; r++) {
                    var cells = rows[r].Split('|');
                    float y = box.Top + (r + .5f) * box.Height / rows.Length - .65f * font.Size;
                    for (int c = 0; c < cells.Length; c++)
                        g.DrawString(cells[c], font, Brushes.Ivory, box.Left + (c + .5f) * box.Width / cells.Length, y, fmt);
                }
            }
        }

        static bool Shop(Scene scene) {
            return scene == Scene.ShopOne || scene == Scene.ShopZero || scene == Scene.NoBuy;
        }

        static void Paint(Bitmap canvas, int px, int shift, Scene scene, Rectangle panel, Rectangle owned) {
            using (var g = Graphics.FromImage(canvas))
            using (var font = new Font("Microsoft YaHei", px, FontStyle.Regular, GraphicsUnit.Pixel)) {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Surface(g, new Rectangle(Point.Empty, canvas.Size), Color.LightSlateGray, Color.Silver);
                g.DrawString("北岸 07", font, Brushes.White, 2, 1);
                g.DrawString("晴转多云", font, Brushes.Black, 3, canvas.Height - 2 * px);
                if (Shop(scene)) Block(g, font, panel, "装备商店", "", scene == Scene.NoBuy ? "出售|寄存" : "出售|购买");
                else {
                    string names = scene == Scene.Missing ? "火上浇油|山间茶馆|坦克引擎" :
                        scene == Scene.Duplicate ? "火上浇油|循环往复|循环往复" : Options;
                    Block(g, font, panel, "选择强化", names, "可刷新|已刷新|可刷新", "剩余刷新2次");
                }
                if (scene == Scene.Conflict) Block(g, font, owned, "已选强化1", "火上浇油");
                else if (scene == Scene.ShopOne || scene == Scene.CardsOne) Block(g, font, owned, "已选强化1", "吞噬灵魂");
                else Block(g, font, owned, "已选强化0");
                if (scene == Scene.Competing)
                    Block(g, font, new Rectangle(5 * px + shift, owned.Y, owned.Width, owned.Height), "已选强化1", "吞噬灵魂");
            }
        }

        static bool Exact(Analysis.Observation input, Scene scene) {
            int count = scene == Scene.ShopOne || scene == Scene.CardsOne ? 1 : 0;
            if (input == null || input.Count != count || input.History == null ||
                !input.History.Names.SequenceEqual(count == 0 ? new string[0] : new[] { "吞噬灵魂" })) return false;
            var f = input.Panel;
            if (Shop(scene)) return f.Phase == Phase.Shop;
            return f.Phase == Phase.Cards && string.Join("|", f.Names) == Options && f.Tier == "金色" &&
                f.Remaining == 2 && f.CanReroll != null && f.CanReroll.SequenceEqual(new[] { true, false, true });
        }

        enum Result { Hit, Miss, Wrong, Rejected }

        static Result Test(int width, int px, int shift, Scene scene, bool positive) {
            int height = width * 9 / 16;
            var panel = new Rectangle(width / 10 + shift, height / 8 - shift,
                Shop(scene) ? width * 55 / 100 : width * 3 / 4, height * 2 / 5);
            var owned = new Rectangle(width * 3 / 5 - shift, height * 3 / 4 + shift, width * 35 / 100, height * 18 / 100);
            var engine = new Analysis();
            string json = AnalysisChecks.Sample("芮尔");
            using (var canvas = new Bitmap(width, height)) {
                Paint(canvas, px, shift, scene, panel, owned);
                for (int i = 1; i <= 2; i++) {
                    var input = engine.Scan(json, "texture", canvas);
                    Placement layout;
                    var advice = engine.Commit(input, i * 100, 1f, out layout);
                    bool silent = advice.Tips.Length == 0 && layout.Strips.Length == 0 && layout.Summary.IsEmpty;
                    if (i == 1 || !positive) {
                        if (!silent) return Result.Wrong;
                        continue;
                    }
                    if (silent) return Result.Miss;
                    int expected = Shop(scene) ? 1 : 3;
                    if (!Exact(input, scene) || advice.Tips.Length != expected || layout.Strips.Length != expected ||
                        layout.Strips.Any(r => !new Rectangle(Point.Empty, canvas.Size).Contains(r) ||
                            r.IntersectsWith(panel) || r.IntersectsWith(owned))) return Result.Wrong;
                    return Result.Hit;
                }
                return Result.Rejected;
            }
        }

        internal static void Run() {
            int errors = 0;
            foreach (Scene scene in Enum.GetValues(typeof(Scene))) {
                bool positive = scene == Scene.CardsZero || scene == Scene.CardsOne ||
                    scene == Scene.ShopZero || scene == Scene.ShopOne;
                int hits = 0, misses = 0, wrong = 0, rejected = 0;
                foreach (var size in new[] { new[] { 960, 24 }, new[] { 1280, 28 }, new[] { 1920, 36 } })
                    foreach (int shift in new[] { -13, 17 }) {
                        var result = Test(size[0], size[1], shift, scene, positive);
                        if (result == Result.Hit) hits++;
                        if (result == Result.Rejected) rejected++;
                        if (result == Result.Miss) misses++;
                        if (result == Result.Wrong) wrong++;
                        if (result == Result.Miss || result == Result.Wrong)
                            Console.WriteLine("  {0} 宽{1} 字号{2} 偏移{3} {4}", scene, size[0], size[1], shift, result);
                    }
                if (positive) Console.WriteLine("纹理正例 {0} 命中{1} 未命中{2} 误判{3}", scene, hits, misses, wrong);
                else Console.WriteLine("纹理反例 {0} 正确静默{1} 误报{2}", scene, rejected, wrong);
                errors += misses + wrong;
            }
            if (errors != 0) throw new InvalidOperationException("合成纹理画布未通过，漏识别及误判合计 " + errors);
        }
    }
}
