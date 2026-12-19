using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HexAssistant {
    // 只处理调用方提供的自绘画布。分离的纯色或渐变矩形须有完整边缘，文字按等高行、等宽列居中。
    // 这里只判断版式，文字含义仍由 RegionReader 对裁剪后的局部图确认。
    public static partial class PanelLocator {
        [Flags]
        enum Role { None = 0, Panel = 1, Owned = 2 }

        // 单行悬停底色可能形成独立矩形，只有完整覆盖一个店面标签且紧贴它时才归入该控件。
        // 先核对店面外框、页签行与三个按钮是否有笔画，后续仍须识别六个词。
        static bool ShopChild(int[] pixels, int stride, List<Rectangle> matches, List<Role> roles, Rectangle box, Role role) {
            if (role != Role.Owned) return false;
            for (int i=0; i<matches.Count; i++) {
                var shop=matches[i];
                if (roles[i]!=Role.Panel || !ShopShape(shop.Size) || !shop.Contains(box)) continue;
                if (TabBackground(pixels,stride,shop,box) && ShopMarks(pixels,stride,shop)) return true;
                var controls=ShopControls(shop);
                for (int j=1;j<controls.Length;j++) {
                    var area=controls[j];
                    if (!box.Contains(area)) continue;
                    var limit=Rectangle.Inflate(area,Math.Max(2,area.Height/2),Math.Max(2,area.Height/3));
                    if (limit.Contains(box) && ShopMarks(pixels,stride,shop)) return true;
                }
            }
            return false;
        }

        public static bool Locate(Bitmap canvas, out Rectangle panel, out Rectangle owned) {
            return Locate(canvas, out panel, out owned, false);
        }

        internal static bool Locate(Bitmap canvas, out Rectangle panel, out Rectangle owned, bool allowHistoryOnly) {
            Rectangle[] detached;
            Rectangle proof;
            return Locate(canvas, out panel, out owned, allowHistoryOnly, out detached, out proof, false) && detached == null;
        }

        internal static bool Locate(Bitmap canvas, out Rectangle panel, out Rectangle owned, bool allowHistoryOnly, out Rectangle[] detached, out Rectangle proof, bool acceptGrid) {
            Rectangle[] buttons;
            return Locate(canvas,out panel,out owned,allowHistoryOnly,out detached,out proof,acceptGrid,out buttons);
        }

        internal static bool Locate(Bitmap canvas, out Rectangle panel, out Rectangle owned, bool allowHistoryOnly,
            out Rectangle[] detached, out Rectangle proof, bool acceptGrid, out Rectangle[] buttons) {
            buttons = null;
            proof = Rectangle.Empty;
            detached = null;
            panel = owned = Rectangle.Empty;
            if (canvas == null) return false;
            int w = canvas.Width, h = canvas.Height;
            var pixels = new int[checked(w * h)];
            var data = canvas.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, data.Stride * y), pixels, y * w, w);
            } finally { canvas.UnlockBits(data); }

            var shapes = new List<Rectangle>();
            var matches = new List<Rectangle>();
            var roles = new List<Role>();
            foreach (var box in Rectangles(pixels, w, h)) {
                if (Collect(shapes, box, canvas.Size)) continue;
                Role role = acceptGrid && OwnedGrid.Possible(box) ? Role.Owned : Classify(pixels, w, box);
                if (role == Role.None || ShopChild(pixels,w,matches,roles,box,role)) continue;
                if (matches.Count == (acceptGrid ? 3 : 2)) return false;
                matches.Add(box);
                roles.Add(role);
            }
            var outlines = ContrastBoxes(pixels,w,h,acceptGrid);
            if (outlines == null) return false;
            foreach (var box in outlines) {
                // 同一条边的内外轮廓合并，避免描边被计为第二组候选。
                if (matches.Exists(r => Math.Abs(r.Left-box.Left)<=4 && Math.Abs(r.Top-box.Top)<=4 &&
                    Math.Abs(r.Bottom-box.Bottom)<=4 && Math.Abs(r.Right-box.Right)<=4)) continue;
                if (Collect(shapes, box, canvas.Size)) continue;
                Role role = acceptGrid && OwnedGrid.Possible(box) ? Role.Owned : Classify(pixels,w,box,true);
                if (role == Role.None || ShopChild(pixels,w,matches,roles,box,role)) continue;
                if (matches.Count == (acceptGrid ? 3 : 2)) return false;
                matches.Add(box);
                roles.Add(role);
            }
            // 中央开关的图案可能被归作单行已选标题。必须另有候选框与独立已选区。
            if (shapes.Count>=3 && matches.Count>=2) {
                for (int i=matches.Count-1;i>=0;i--) if (roles[i]==Role.Owned && ToggleIcon(pixels,canvas.Size,matches[i])) {
                    matches.RemoveAt(i); roles.RemoveAt(i);
                }
            }
            // 图标和明确的已选文字可以同时出现。仅接受唯一配对，另一个区域须通过完整文字校验。
            if (acceptGrid && matches.Count >= 2) {
                int index = matches.FindIndex(OwnedGrid.Possible);
                if (index >= 0) {
                    if (matches.FindLastIndex(OwnedGrid.Possible) != index) return false;
                    var grid = matches[index];
                    for (int i = 0; i < matches.Count; i++)
                        if (i != index && matches[i].IntersectsWith(grid)) return false;
                    int label = -1;
                    for (int i = 0; i < matches.Count; i++) {
                        if (i == index || (roles[i] & Role.Owned) == 0) continue;
                        if (matches.Count == 2 && roles[i] != Role.Owned && shapes.Count == 0) continue;
                        // 三个互异下标为 0、1、2，剩余一块必须能单独作为候选或商店。
                        if (matches.Count == 3 && (roles[3-index-i] & Role.Panel) == 0) continue;
                        if (label != -1) return false;
                        label = i;
                    }
                    if (label != -1) {
                        proof = matches[label];
                        matches.RemoveAt(label); roles.RemoveAt(label);
                    }
                }
            }
            // 选卡结束到开店之间可能只有已选区；完整名单仍由文字识别复核。
            if (allowHistoryOnly && matches.Count == 1 && (roles[0] & Role.Owned) != 0) {
                if (shapes.Count > 0 && !Detached(pixels,shapes,canvas.Size,matches[0],proof,out detached,out buttons)) return false;
                owned = matches[0];
                return true;
            }
            if (shapes.Count > 0 || matches.Count != 2 || matches[0].IntersectsWith(matches[1])) return false;
            bool forward = (roles[0] & Role.Panel) != 0 && (roles[1] & Role.Owned) != 0;
            bool reverse = (roles[1] & Role.Panel) != 0 && (roles[0] & Role.Owned) != 0;
            if (forward == reverse) return false;
            panel = matches[forward ? 0 : 1];
            owned = matches[forward ? 1 : 0];
            return proof.IsEmpty || !panel.IntersectsWith(proof);
        }

        // 从每段连续同色像素的左上角沿两侧向下，核对底边。贴画布边的矩形同样有效。
        static IEnumerable<Rectangle> Rectangles(int[] p, int w, int h) {
            for (int y = 0; y < h; y++) {
                int row = y * w;
                for (int x = 0; x < w;) {
                    int left = x, bg = p[row + x++];
                    while (x < w && p[row + x] == bg) x++;
                    if (x - left < 3 || (y > 0 && p[row - w + left] == bg)) continue;
                    int bottom = y + 1;
                    while (bottom < h && p[bottom * w + left] == bg && p[bottom * w + x - 1] == bg)
                        bottom++;
                    if (bottom - y < 3 || (x - left == w && bottom - y == h)) continue;
                    int last = (bottom - 1) * w, i = left;
                    while (i < x && p[last + i] == bg) i++;
                    if (i != x) continue;
                    // 文字内部也可能形成小矩形，四边外侧必须与内部底色分离。
                    for (i = left; i < x; i++)
                        if ((y > 0 && p[row - w + i] == bg) || (bottom < h && p[bottom * w + i] == bg)) break;
                    if (i != x) continue;
                    for (i = y; i < bottom; i++)
                        if ((left > 0 && p[i * w + left - 1] == bg) || (x < w && p[i * w + x] == bg)) break;
                    if (i == bottom) yield return Rectangle.FromLTRB(left, y, x, bottom);
                }
            }
        }

        internal static bool Ink(int pixel, int bg, int threshold = 32) {
            return Math.Abs((pixel & 255) - (bg & 255)) > threshold ||
                Math.Abs(((pixel >> 8) & 255) - ((bg >> 8) & 255)) > threshold ||
                Math.Abs(((pixel >> 16) & 255) - ((bg >> 16) & 255)) > threshold;
        }

        // 梯度背景不要求同色边框。配对两条平行的长边，再核验左右两侧，避免把文字当外框。
        static List<Rectangle> ContrastBoxes(int[] p, int w, int h, bool acceptGrid) {
            // 沿用原先 128 条边两两配对、每对最多扫四条纵边的工作上界。
            // 单纯横纹不应耗尽所有配对机会。超过上界则拒绝整帧，不能只采信纯色框。
            const int edgeLimit = 128, pairLimit = edgeLimit*(edgeLimit-1)/2;
            long budget = pairLimit*(1+4L*h) + 2L*edgeLimit*h;
            var boxes = new List<Rectangle>();
            var edges = new List<Rectangle>();
            int minimum = Math.Max(96, w / 16);
            for (int y = 1; y < h; y++) {
                int row = y * w, first = -1, end = 0;
                for (int x = 0; x <= w; x++) {
                    if (x < w && Ink(p[row+x], p[row+x-w])) {
                        if (first < 0) first = x;
                        end = x + 1;
                    } else if (first >= 0 && (x - end > 2 || x == w)) {
                        // 超宽窗口中已选栏按高度缩放，可能比普通面板的最短边还短。
                        // 只补查符合贴底比例且两侧连续的外框，不放宽其它面板的筛选。
                        if (end-first>=minimum || (acceptGrid && minimum>114 &&
                            OwnedGrid.Possible(Rectangle.FromLTRB(first,y,end,h))))
                            edges.Add(new Rectangle(first,y,end-first,1));
                        first = -1;
                    }
                }
                if ((long)edges.Count*(edges.Count-1)/2 > budget) return null;
            }
            budget -= (long)edges.Count*(edges.Count-1)/2;
            for (int i = 0; i < edges.Count; ++i) {
                var a = edges[i];
                if (a.Left == 0 || a.Right == w) continue;
                // 已选栏紧贴画布底部时不存在下方像素。限定外框比例、双侧连续性和底部位置，
                // 只补齐这种已选栏，不把普通悬浮面板或卡框当成贴底栏。
                var dock=Rectangle.FromLTRB(a.Left,a.Top,a.Right,h);
                if (acceptGrid && OwnedGrid.Possible(dock)) {
                    budget -= 2L*dock.Height;
                    if (budget<0) return null;
                    if (DockEdge(p,w,a.Left,a.Top,h) && DockEdge(p,w,a.Right,a.Top,h)) boxes.Add(dock);
                }
                if (boxes.Count>pairLimit+edgeLimit) return null;
                if (a.Width<minimum) continue;
                for (int j = i+1; j < edges.Count; j++) {
                    var b = edges[j];
                    if (b.Width<minimum || b.Top-a.Top < 26 || Math.Abs(a.Left-b.Left)>3 || Math.Abs(a.Right-b.Right)>3) continue;
                    budget -= 4L*(b.Top-a.Top);
                    if (budget<0) return null;
                    if (Vertical(p,w,a.Left,a.Top,b.Top) && Vertical(p,w,a.Right,a.Top,b.Top)) {
                        if (boxes.Count>=pairLimit+edgeLimit) return null;
                        boxes.Add(Rectangle.FromLTRB(a.Left,a.Top,a.Right,b.Top));
                        continue;
                    }
                    // 抗锯齿描边的四角会各缺一像素。只对独立卡框向外检查相邻的完整双边。
                    var rim=Rectangle.FromLTRB(a.Left-1,a.Top,a.Right+1,b.Top);
                    if (rim.Left>0 && rim.Right<w && IsCard(rim,new Size(w,h)) &&
                        Vertical(p,w,rim.Left,rim.Top,rim.Bottom) && Vertical(p,w,rim.Right,rim.Top,rim.Bottom)) {
                        if (boxes.Count>=pairLimit+edgeLimit) return null;
                        boxes.Add(rim);
                    }
                }
            }
            return boxes;
        }

        static bool DockEdge(int[] p, int w, int x, int top, int bottom) {
            int fade=bottom-(bottom-top)/4;
            if (!Vertical(p,w,x,top,fade)) return false;
            // 下四分之一可以渐隐至底色，但不能有大片断边。
            int distinct=0;
            for (int y=fade; y<bottom; ++y) {
                int i=y*w+x;
                if (p[i]!=p[i-1]) distinct++;
            }
            return distinct >= (bottom-fade)*.86;
        }

        static bool Vertical(int[] p, int w, int x, int top, int bottom) {
            int n = 0;
            for (int k = top*w+x; k < bottom*w+x; k+=w)
                if (Ink(p[k],p[k-1])) n++;
            return n >= (bottom-top)*.86;
        }

        static bool Letter(int[] p, int w, int i, int bg, bool textured) {
            if (!textured) return Ink(p[i],bg);
            // 排除底色的缓慢变化。笔画在相邻像素内有明显跳变。
            return Ink(p[i],p[i-1]) || Ink(p[i],p[i-w]);
        }

        struct Band {
            public int Start, End;
            public int Length { get { return End - Start; } }
            public double Center { get { return Start + Length * .5; } }
        }

        // 按文字投影合并同一短语内的空隙，再检查各列的实际中心。
        static List<Band> Bands(bool[] hits, int gap) {
            var result = new List<Band>();
            int start = -1, end = 0;
            for (int i = 0; i < hits.Length; i++) {
                if (!hits[i]) continue;
                if (start >= 0 && i - end > gap) {
                    result.Add(new Band { Start = start, End = end });
                    start = -1;
                }
                if (start < 0) start = i;
                end = i + 1;
            }
            if (start >= 0) result.Add(new Band { Start = start, End = end });
            return result;
        }

        static bool Centered(List<Band> cells, int width) {
            for (int i = 0; i < cells.Count; i++) {
                double expected = (i + .5) * width / cells.Count;
                if (Math.Abs(cells[i].Center - expected) > width * .07 / cells.Count) return false;
            }
            return true;
        }

        static Role Classify(int[] p, int w, Rectangle box, bool textured = false) {
            // 已选标题至少容纳数个汉字。回、目等字形内圈也可能形成闭合边界。
            if (box.Width < 36 || box.Height < 12) return Role.None;
            if (ShopMarks(p,w,box)) return Role.Panel;
            int padding = textured ? 5 : 0;
            int bg = p[box.Top * w + box.Left];
            var vertical = new bool[box.Height];
            for (int y = padding; y < box.Height - padding; y++) {
                int start = (box.Top + y) * w + box.Left;
                for (int x = padding; x < box.Width - padding; x++)
                    if (Letter(p, w, start + x, bg, textured)) { vertical[y] = true; break; }
            }
            var rows = Bands(vertical, box.Height / 50);
            if (rows.Count == 0 || rows.Count > 4) return Role.None;
            var columns = new int[rows.Count];
            for (int r = 0; r < rows.Count; r++) {
                var band = rows[r];
                var horizontal = new bool[box.Width];
                for (int y = band.Start; y < band.End; y++) {
                    int start = (box.Top + y) * w + box.Left;
                    for (int x = padding; x < box.Width - padding; x++)
                        horizontal[x] |= Letter(p, w, start + x, bg, textured);
                }
                // 全角标点可能把单个已选名切成两列。原分列偏离中心时按字高重试，
                // 后续仍须核实已选标题、数量、完整名称及图标。
                var cells = Bands(horizontal, band.Length / 2);
                if (r==1 && rows.Count==2 && cells.Count>1 && Fits(rows,box.Height,2) &&
                    (cells[cells.Count-1].End-cells[0].Start < box.Width/2 || !Centered(cells,box.Width)))
                    cells = Bands(horizontal,band.Length);
                // 候选行的全角冒号也会分开两侧汉字。只在原分列不成立时重试，
                // 合并后仍须三或四栏各自居中，名称和刷新按钮另由识别器核对。
                if (r == 1 && rows.Count >= 3 && (cells.Count > 4 || !Centered(cells,box.Width)))
                    cells = Bands(horizontal,band.Length);
                columns[r] = cells.Count;
                if (cells.Count > (rows.Count==2 && r==1 ? 5 : 4) || (r == 0 && cells.Count != 1) ||
                    !Centered(cells,box.Width)) return Role.None;
            }
            if (rows.Count == 1) return Fits(rows, box.Height, 1) ? Role.Owned : Role.None;
            if (rows.Count == 2 && Fits(rows, box.Height, 2)) {
                // 三或四项已选与只有标题和同样项数的候选几何相同，交由配对消歧。
                return (columns[1] == 3 || columns[1] == 4) ? Role.Owned | Role.Panel : Role.Owned;
            }
            if (rows.Count == 2 && columns[1] == 2 && Fits(rows, box.Height, 3)) return Role.Panel;
            if (rows.Count >= 3 && (columns[1] == 3 || columns[1] == 4) &&
                (Fits(rows, box.Height, rows.Count) || Fits(rows, box.Height, 4) ||
                (!textured && rows.Count==3 && columns[2]==1 && GrayControls(p,w,box,bg,rows,columns[1])))) return Role.Panel;
            return Role.None;
        }

        // 仅当强边缘已识别出四行中的标题、候选和底部计数，才在第三行找灰字。
        // 找到每列也只允许送往完整识别，不能从灰度推出可用状态。
        static bool GrayControls(int[] p,int w,Rectangle box,int bg,List<Band> rows,int n) {
            double pitch=box.Height/4.0;
            for (int i=0;i<3;i++) {
                double expected=(i==2 ? 3.5 : i+.5)*pitch;
                if (rows[i].Length>pitch*.8 || Math.Abs(rows[i].Center-expected)>pitch*.12) return false;
            }
            var columns=new bool[box.Width];
            var lines=new bool[box.Height];
            for (int y=box.Height/2;y<box.Height*3/4;y++) {
                int start=(box.Top+y)*w+box.Left;
                for (int x=0;x<box.Width;x++) {
                    int v=p[start+x];
                    if (v!=bg && Ink(v,bg,16)) lines[y]=columns[x]=true;
                }
            }
            var found=Bands(lines,box.Height/50);
            if (found.Count!=1 || Math.Abs(found[0].Center-2.5*pitch)>pitch*.12 ||
                found[0].Length<rows[1].Length*.6 || found[0].Length>pitch*.8) return false;
            var cells=Bands(columns,found[0].Length/2);
            return cells.Count==n && Centered(cells,box.Width) && cells.TrueForAll(c=>c.Length>=found[0].Length*2);
        }

        static bool Fits(List<Band> rows, int height, int slots) {
            double pitch = (double)height / slots;
            for (int i = 0; i < rows.Count; i++) {
                int slot = rows.Count == 2 && slots == 3 ? i * 2 : i;
                double center = rows[i].Center;
                if (rows[i].Length > pitch * .8 || Math.Abs(center - (slot + .5) * pitch) > pitch * .12)
                    return false;
            }
            return true;
        }
    }
}
