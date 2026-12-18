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
            if (expected == 3 || expected == 4) {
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

        // 四张候选对称铺开：左缘 4% 起每 24%，卡宽 20%，中心 14/38/62/86%。
        static Rectangle[] Cards4(Rectangle b, int y, int h) {
            Rectangle[] cards = new Rectangle[4];
            for (int i = 0; i < 4; ++i)
                cards[i] = new Rectangle(b.X + b.Width*(4 + 24*i)/100, y, b.Width*20/100, h);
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

            // 四张候选：每张贴条都压在自己卡的中心，摘要居中且完整可见，三栏行为不变。
            foreach (Size size in sizes)
            foreach (float s in new[] { 1f, 1.25f, 1.5f, 1.75f, 2f }) {
                Placement original4 = null;
                foreach (Point origin in new[] { Point.Empty, new Point(-4017,-211), new Point(1719,97) }) {
                    Rectangle b = new Rectangle(origin, size);
                    int w = b.Width, h = b.Height;
                    Rectangle[] cards = Cards4(b, b.Top + h*16/100, h*41/100);
                    Placement row = Check(ref count, b, Phase.Cards, cards, s, 4);
                    Require(row.Strips[0].Top > cards[0].Bottom, "四栏未优先放卡下");
                    int mid = cards[0].Left + cards[0].Width/2
                        + ((cards[3].Left + cards[3].Width/2) - (cards[0].Left + cards[0].Width/2)) / 2;
                    Require(Math.Abs(row.Summary.Left + row.Summary.Width/2 - mid) <= 1, "四栏摘要未居中");
                    if (original4 == null) original4 = row;
                    else {
                        for (int i = 0; i < 4; ++i)
                            Require(row.Strips[i] == Shift(original4.Strips[i], origin), "四栏移动后贴条漂移");
                        Require(row.Summary == Shift(original4.Summary, origin), "四栏移动后刷新提示漂移");
                    }
                    cards = Cards4(b, b.Bottom - h/2, h/2);
                    row = Check(ref count, b, Phase.Cards, cards, s, 4);
                    Require(row.Strips[0].Bottom < cards[0].Top, "四栏卡片触底未上移");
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
            // 右侧上、下两块都被占用，换到下方。四周都没有空间时必须隐藏。
            var store = new[] { new Rectangle(10,10,800,420) };
            var upper = new Rectangle(816,10,384,200);
            var lower = new Rectangle(816,210,384,220);
            var edge = Layout.Place(area,Phase.Shop,store,1,false,upper,lower);
            Require(edge.Strips.Length==1 && edge.Strips[0].Top>store[0].Bottom,"两个已选区同时避让");
            Require(Layout.Place(new Rectangle(0,0,1200,430),Phase.Shop,store,1,false,upper,lower).Strips.Length==0,
                "没有空间时隐藏商店提示");
            count+=2;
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
            // 四栏的异常输入同样拒绝；5 个锚点不是四栏也不该硬挤。
            Rectangle[] ok4 = Cards4(area, 120, 300);
            Check(ref count, area, Phase.Cards, ok4, 1, 4);
            Check(ref count, area, Phase.Cards, new[] { ok4[3], ok4[0], ok4[1], ok4[2] }, 1, 0);
            Check(ref count, area, Phase.Cards,
                new[] { ok4[0], ok4[1], ok4[2], ok4[3], ok4[3] }, 1, 0);
            foreach (Rectangle bad in new[] { Rectangle.Empty, ok4[0], new Rectangle(450,500,100,50),
                new Rectangle(450,100,-10,50), new Rectangle(450,-1,100,200) })
                Check(ref count, area, Phase.Cards, new[] { ok4[0], ok4[1], bad, ok4[3] }, 1, 0);
            Check(ref count, area, Phase.Cards, Cards4(area, 0, area.Height), 1, 0);
            // 只有能一一对应的窄栏才允许向外借位，负坐标、大字号与左右边界均应一致。
            foreach (int n in new[]{3,4}) foreach (int s in new[]{1,2}) {
                Rectangle client=new Rectangle(-3000,-210,1200*s,720*s);
                foreach (int spacing in new[]{60,90,105,116}) {
                    var anchors=new Rectangle[n];
                    int start=client.Left+(client.Width-n*spacing*s)/2;
                    for (int i=0;i<n;i++) anchors[i]=new Rectangle(start+i*spacing*s,0,spacing*s,110*s);
                    var row=Check(ref count,client,Phase.Cards,anchors,s,spacing==60 ? 0 : n);
                    for (int i=0;i<row.Strips.Length;i++) {
                        int x=row.Strips[i].Left+row.Strips[i].Width/2;
                        Require(x>=anchors[i].Left && x<anchors[i].Right,"窄栏错位");
                        Require(row.Strips[i].Height>=76*s,"窄栏没有为两行理由留出高度");
                    }
                }
                foreach (bool right in new[]{true,false}) {
                    var anchors=new Rectangle[n];
                    int start=right ? client.Right-n*90*s : client.Left;
                    for (int i=0;i<n;i++) anchors[i]=new Rectangle(start+i*90*s,0,90*s,110*s);
                    Check(ref count,client,Phase.Cards,anchors,s,0);
                }
            }
            return count;
        }

        static Rectangle Shift(Rectangle r, Point delta) {
            r.Offset(delta);
            return r;
        }
    }
}
