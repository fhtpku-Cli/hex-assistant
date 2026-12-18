using System;
using System.Drawing;

namespace HexAssistant {
    public static class LayoutChecks {
        static void Require(bool ok, string detail) {
            if (!ok) throw new InvalidOperationException("布局检查失败 " + detail);
        }

        static Placement Check(ref int count, Rectangle b, Phase phase, Rectangle[] a, float s, int expected) {
            Placement p = Layout.Place(b, phase, a, s);
            string detail = (++count) + " " + phase + " " + b + " scale=" + s;
            Require(p.Strips.Length == expected, detail);
            if (expected == 3) {
                Require(p.Summary.Width > 0 && p.Summary.Height > 0 && b.Contains(p.Summary), detail);
                foreach (Rectangle anchor in a) Require(!anchor.IntersectsWith(p.Summary), detail);
            } else Require(p.Summary == Rectangle.Empty, detail);
            for (int i = 0; i < expected; ++i) {
                Rectangle r = p.Strips[i];
                Require(b.Contains(r) && r.Width >= 112*s && r.Height >= 54*s, detail);
                foreach (Rectangle anchor in a) Require(!r.IntersectsWith(anchor), detail);
                if (expected == 1) Require(p.Compact, detail);
                else {
                    Require(!r.IntersectsWith(p.Summary) && (i == 0 || r.Left > p.Strips[i-1].Right), detail);
                    Require(r.Left <= a[i].Left + a[i].Width/2 && r.Right > a[i].Left + a[i].Width/2, detail);
                    Require(p.Compact == (r.Width < 216*s || r.Height < 70*s), detail);
                }
            }
            return p;
        }

        static Rectangle[] Cards(Rectangle b, int y, int h) {
            Rectangle[] cards = new Rectangle[3];
            for (int i = 0; i < 3; ++i)
                cards[i] = new Rectangle(b.X + b.Width*(15 + 24*i)/100, y, b.Width*22/100, h);
            return cards;
        }

        public static int Run() {
            int count = 0;
            Size[] sizes = { new Size(1024,576), new Size(1280,720), new Size(1366,768),
                new Size(1440,900), new Size(1920,1080), new Size(2560,1440), new Size(3840,2160),
                new Size(2520,1080), new Size(3440,1440) };
            foreach (Size size in sizes)
            foreach (float s in new[] { 1f, 1.25f, 1.5f, 1.75f, 2f }) {
                Placement original = null;
                foreach (Point origin in new[] { Point.Empty, new Point(-4017,-211), new Point(1719,97) }) {
                    Rectangle b = new Rectangle(origin, size);
                    int w = b.Width, h = b.Height;
                    Rectangle[] cards = Cards(b, b.Top + h*16/100, h*41/100);
                    Placement row = Check(ref count, b, Phase.Cards, cards, s, 3);
                    Require(row.Strips[0].Top > cards[0].Bottom, "未优先放卡下");
                    if (original == null) original = row;
                    else {
                        for (int i = 0; i < 3; ++i)
                            Require(row.Strips[i] == Shift(original.Strips[i], origin), "移动后贴条漂移");
                        Require(row.Summary == Shift(original.Summary, origin), "移动后刷新提示漂移");
                    }
                    Rectangle shop = new Rectangle(b.X+w*13/100, b.Y+h*18/100, w*52/100, h*60/100);
                    Placement tip = Check(ref count, b, Phase.Shop, new[] { shop }, s, 1);
                    Require(tip.Strips[0].Left > shop.Right, "未优先放商店右侧");
                    cards = Cards(b, b.Bottom - h/2, h/2);
                    row = Check(ref count, b, Phase.Cards, cards, s, 3);
                    Require(row.Strips[0].Bottom < cards[0].Top, "卡片触底未上移");
                }
            }

            Rectangle area = new Rectangle(0, 0, 1200, 720);
            Rectangle[] shops = { new Rectangle(100,150,1100,570), new Rectangle(300,0,900,720),
                                  new Rectangle(0,0,1200,500) };
            foreach (Rectangle shop in shops) {
                Rectangle tip = Check(ref count, area, Phase.Shop, new[] { shop }, 1, 1).Strips[0];
                Require(shop.Top > 0 ? tip.Bottom < shop.Top : shop.Left > 0 ? tip.Right < shop.Left
                        : tip.Top > shop.Bottom, "商店边缘回退");
            }
            // 正好只容纳卡下方三条，未知刷新不应为不存在的提示占位。
            foreach (float scale in new[] {1f, 1.25f, 1.5f, 1.75f, 2f}) {
                var row = Cards(area, 0, area.Height-(int)Math.Ceiling(62*scale));
                var lean = Layout.Place(area, Phase.Cards, row, scale, false);
                Require(lean.Summary.IsEmpty && lean.Strips.Length == 3, "无刷新错误占位");
                foreach (var r in lean.Strips) Require(r.Top > row[0].Bottom && area.Contains(r), "无刷新越界");
                Require(Layout.Place(area, Phase.Cards, row, scale, true).Strips.Length == 0, "有刷新时不能遮挡");
                count++;
            }
            Placement split = Check(ref count, area, Phase.Cards, Cards(area, 50, 600), 1, 3);
            Require(split.Compact && split.Summary.Bottom < 50 && split.Strips[0].Top > 650, "上下分放");
            Check(ref count, area, Phase.Shop, new[] { area }, 1, 0);
            Check(ref count, area, Phase.Cards, Cards(area, 0, area.Height), 1, 0);
            Rectangle[] ok = Cards(area, 120, 300);
            foreach (Phase phase in new[] { Phase.Quiet, Phase.Chosen, Phase.Shop, (Phase)99 })
                Check(ref count, area, phase, ok, 1, 0);
            foreach (float bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, float.MaxValue })
                Check(ref count, area, Phase.Cards, ok, bad, 0);
            Check(ref count, area, Phase.Cards, null, 1, 0);
            Check(ref count, area, Phase.Cards, new[] { ok[0], ok[1] }, 1, 0);
            Check(ref count, area, Phase.Cards, new[] { ok[1], ok[0], ok[2] }, 1, 0);
            foreach (Rectangle bad in new[] { Rectangle.Empty, ok[0], new Rectangle(450,500,100,50),
                new Rectangle(450,100,-10,50), new Rectangle(450,-1,100,200),
                new Rectangle(450,100,Int32.MaxValue,50) })
                Check(ref count, area, Phase.Cards, new[] { ok[0], bad, ok[2] }, 1, 0);
            Check(ref count, area, Phase.Shop, new[] { new Rectangle(1199,0,2,100) }, 1, 0);
            Check(ref count, Rectangle.Empty, Phase.Cards, ok, 1, 0);
            return count;
        }

        static Rectangle Shift(Rectangle r, Point delta) {
            r.Offset(delta);
            return r;
        }
    }
}
