using System;
using System.Drawing;

namespace HexAssistant {
    public static class Layout {
        public static Placement Place(Rectangle bounds, Phase phase, Rectangle[] anchors, float scale, bool showRefresh = true,
            Rectangle owned = default(Rectangle), Rectangle proof = default(Rectangle), Rectangle toggle = default(Rectangle)) {
            int count = phase == Phase.Cards ? (anchors == null ? 0 : anchors.Length) : phase == Phase.Shop ? 1 : 0;
            if (count == 0 || anchors == null || (phase == Phase.Cards && count != 3 && count != 4) ||
                (phase == Phase.Shop && anchors.Length != 1) || !Valid(bounds) ||
                !(scale > 0 && scale <= Int32.MaxValue / 1024)) return new Placement();

            foreach (Rectangle a in anchors)
                if (!Valid(a) || !bounds.Contains(a)) return new Placement();

            return count == 1 ? Shop(bounds, anchors[0], scale, owned, proof) : Cards(bounds, anchors, scale, showRefresh, toggle, owned, proof);
        }

        static bool Valid(Rectangle r) {
            return r.Width > 0 && r.Height > 0 && (long)r.X + r.Width <= Int32.MaxValue &&
                   (long)r.Y + r.Height <= Int32.MaxValue;
        }

        static int Px(int value, float scale) {
            return (int)Math.Ceiling(value * (double)scale);
        }

        static int Centered(int center, int length, int start, int end) {
            return (int)Math.Max(start, Math.Min((long)center - length / 2, end - length));
        }

        static Placement Cards(Rectangle b, Rectangle[] a, float scale, bool showRefresh, Rectangle toggle, Rectangle owned, Rectangle proof) {
            int n = a.Length;
            int top = a[0].Top, bottom = a[0].Bottom, commonTop = top, commonBottom = bottom;
            int gap = Px(6, scale), width = Px(300, scale);
            int[] centers = new int[n];
            // 按相邻卡片中心的中点分栏，贴近窗口边缘时只在本栏内调整。
            int[] edges = new int[n + 1];
            edges[0] = b.Left; edges[n] = b.Right;
            for (int i = 0; i < n; ++i) {
                top = Math.Min(top, a[i].Top);
                bottom = Math.Max(bottom, a[i].Bottom);
                commonTop = Math.Max(commonTop, a[i].Top);
                commonBottom = Math.Min(commonBottom, a[i].Bottom);
                centers[i] = a[i].Left + a[i].Width / 2;
                if (i == 0) continue;
                if (a[i-1].Right > a[i].Left) return new Placement();
                int distance = centers[i] - centers[i-1];
                edges[i] = centers[i-1] + distance / 2;
                width = Math.Min(width, distance - gap);
            }
            for (int i = 0; i < n; ++i)
                width = Math.Min(width, edges[i+1] - edges[i] - gap);
            if (commonTop >= commonBottom) return new Placement();
            int[] left = new int[n];
            int minWidth = Px(112, scale);
            bool expanded = width < minWidth;
            if (!expanded) {
                for (int i = 0; i < n; ++i)
                    left[i] = Centered(centers[i], width, edges[i] + gap / 2, edges[i+1] - (gap - gap / 2));
            } else {
                // 紧排卡片两边有空位时，等距向外分开。卡心和贴条中心必须互相落在对方范围内。
                width = minWidth;
                int span = n * width + (n - 1) * gap;
                if (b.Width < span) return new Placement();
                int mid = centers[0] + (centers[n-1] - centers[0]) / 2;
                int start = Centered(mid, span, b.Left, b.Right);
                for (int i = 0; i < n; ++i) {
                    left[i] = start + i * (width + gap);
                    int center = left[i] + width / 2;
                    if (center < a[i].Left || center >= a[i].Right ||
                        centers[i] < left[i] || centers[i] >= left[i] + width) return new Placement();
                }
            }

            int above = top - b.Top, below = b.Bottom - bottom;
            int summaryHeight = Px(34, scale), summarySpace = showRefresh ? summaryHeight + gap : 0;
            int summaryWidth = Math.Min(b.Width, Px(520, scale));
            // 优先同侧放在卡下。若只容得下三条，刷新提示可独立放在另一侧。
            // 先贴近刷新键，再尝试移到切换键下方，最后再试卡面上方。四栏中缝够宽时无需移动。
            for (int side = 0; side < 3; ++side) {
                if (side==1 && (toggle.IsEmpty || toggle.Bottom<=bottom || toggle.Bottom>=b.Bottom)) continue;
                bool down = side != 2;
                int baseY = side==1 ? toggle.Bottom : bottom;
                int room = down ? b.Bottom-baseY : above, other = down ? above : below;
                // 有余量时给窄栏理由留两行，仍以不挤掉刷新或跨到另一侧为先。
                bool twoLines = expanded && room >= gap + Px(76, scale) + summarySpace;
                int height = width < Px(216, scale) && !twoLines ? Px(54, scale) : Px(76, scale);
                bool together = room >= gap + height + summarySpace || other < summarySpace;
                height = Math.Min(height, room - gap - (together ? summarySpace : 0));
                if (height < Px(54, scale)) continue;
                int y = down ? baseY + gap : top - gap - height;
                int sy = together ? (down ? y + height + gap : y - summarySpace)
                                  : (down ? top - summarySpace : bottom + gap);
                // 三栏沿用中间列中心，四栏取首末列中心的中点，摘要总居中。
                int mid = n == 3 ? centers[1] : centers[0] + (centers[n-1] - centers[0]) / 2;
                int sx = Centered(mid, summaryWidth, b.Left, b.Right);
                Placement p = new Placement { Strips = new Rectangle[n],
                    Summary = showRefresh ? new Rectangle(sx, sy, summaryWidth, summaryHeight) : Rectangle.Empty,
                    Compact = width < Px(216, scale) || height < Px(70, scale) };
                for (int i = 0; i < n; ++i) {
                    var strip = new Rectangle(left[i], y, width, height);
                    // 下移后边栏可能擦到已选区。只裁靠外一侧，仍须保留最小宽度和卡片中心。
                    if (side==1 && !owned.IsEmpty && strip.IntersectsWith(owned) && (i==0 || i==n-1)) {
                        int start=i==0 ? owned.Right+gap : strip.Left;
                        int end=i==0 ? strip.Right : owned.Left-gap;
                        if (end-start>=minWidth && start<=centers[i] && centers[i]<end &&
                            start+(end-start)/2>=a[i].Left && start+(end-start)/2<a[i].Right) {
                            strip=Rectangle.FromLTRB(start,y,end,y+height);
                            if (strip.Width<Px(216,scale)) p.Compact=true;
                        }
                    }
                    p.Strips[i] = strip;
                }
                if (!toggle.IsEmpty && ((!p.Summary.IsEmpty && Blocked(p.Summary,toggle,proof)) ||
                    Array.Exists(p.Strips, r=>Blocked(r,toggle,proof)))) continue;
                return p;
            }
            return new Placement();
        }

        static Placement Single(Rectangle tip) {
            return new Placement { Compact = true, Strips = new[] { tip } };
        }

        static bool Blocked(Rectangle tip, Rectangle owned, Rectangle proof) {
            return (!owned.IsEmpty && tip.IntersectsWith(owned)) || (!proof.IsEmpty && tip.IntersectsWith(proof));
        }

        static Placement Shop(Rectangle b, Rectangle a, float scale, Rectangle owned, Rectangle proof) {
            int gap = Px(6, scale), height = Px(82, scale), maxWidth = Px(340, scale);
            if (b.Height < height) return new Placement();
            int[] space = { b.Right - a.Right, a.Top - b.Top, a.Left - b.Left, b.Bottom - a.Bottom };
            for (int side = 0; side < 4; ++side) {
                bool horizontal = side == 0 || side == 2;
                int width = Math.Min(maxWidth, horizontal ? space[side] - gap : b.Width);
                if (width < Px(124, scale) || (!horizontal && space[side] < height + gap)) continue;
                int x = horizontal ? (side == 0 ? a.Right + gap : a.Left - gap - width)
                                   : Centered(a.Left + a.Width / 2, width, b.Left, b.Right);
                int y = horizontal ? Math.Min(a.Top, b.Bottom - height)
                                   : (side == 1 ? a.Top - gap - height : a.Bottom + gap);
                // 沿同一边避开已选图标和文字，仍要贴住店面。没有空位再换边。
                var tip = new Rectangle(x, y, width, height);
                if (!Blocked(tip, owned, proof)) return Single(tip);
                foreach (var box in new[] { owned, proof }) {
                    if (box.IsEmpty) continue;
                    foreach (bool after in new[] { true, false }) {
                        if (horizontal) {
                            tip.Y = after ? box.Bottom + gap : box.Top - height - gap;
                            if (tip.Top >= a.Bottom || tip.Bottom <= a.Top) continue;
                        } else {
                            tip.X = after ? box.Right + gap : box.Left - width - gap;
                            if (tip.Left >= a.Right || tip.Right <= a.Left) continue;
                        }
                        if (b.Contains(tip) && !Blocked(tip, owned, proof)) return Single(tip);
                    }
                }
            }
            return new Placement();
        }
    }
}
