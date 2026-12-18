using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HexAssistant {
    // 只处理调用方提供的自绘画布。分离的纯色矩形须有完整边缘，文字按等高行、等宽列居中。
    // 这里只判断版式，文字含义仍由 RegionReader 对裁剪后的局部图确认。
    public static class PanelLocator {
        [Flags]
        enum Role { None = 0, Panel = 1, Owned = 2 }

        public static bool Locate(Bitmap canvas, out Rectangle panel, out Rectangle owned) {
            return Locate(canvas, out panel, out owned, false);
        }

        internal static bool Locate(Bitmap canvas, out Rectangle panel, out Rectangle owned, bool allowHistoryOnly) {
            panel = owned = Rectangle.Empty;
            if (canvas == null) return false;
            int w = canvas.Width, h = canvas.Height;
            var pixels = new int[checked(w * h)];
            var data = canvas.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, data.Stride * y), pixels, y * w, w);
            } finally { canvas.UnlockBits(data); }

            var matches = new List<Rectangle>();
            var roles = new List<Role>();
            foreach (var box in Rectangles(pixels, w, h)) {
                Role role = Classify(pixels, w, box);
                if (role == Role.None) continue;
                if (matches.Count == 2) return false;
                matches.Add(box);
                roles.Add(role);
            }
            // 选卡结束到开店之间可能只有已选区；完整名单仍由文字识别复核。
            if (allowHistoryOnly && matches.Count == 1 && (roles[0] & Role.Owned) != 0) {
                owned = matches[0];
                return true;
            }
            if (matches.Count != 2 || matches[0].IntersectsWith(matches[1])) return false;
            bool forward = (roles[0] & Role.Panel) != 0 && (roles[1] & Role.Owned) != 0;
            bool reverse = (roles[1] & Role.Panel) != 0 && (roles[0] & Role.Owned) != 0;
            if (forward == reverse) return false;
            panel = matches[forward ? 0 : 1];
            owned = matches[forward ? 1 : 0];
            return true;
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

        static bool Ink(int pixel, int bg) {
            return Math.Abs((pixel & 255) - (bg & 255)) > 32 ||
                Math.Abs(((pixel >> 8) & 255) - ((bg >> 8) & 255)) > 32 ||
                Math.Abs(((pixel >> 16) & 255) - ((bg >> 16) & 255)) > 32;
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

        static Role Classify(int[] p, int w, Rectangle box) {
            int bg = p[box.Top * w + box.Left];
            var vertical = new bool[box.Height];
            for (int y = 0; y < box.Height; y++) {
                int start = (box.Top + y) * w + box.Left;
                for (int x = 0; x < box.Width; x++)
                    if (Ink(p[start + x], bg)) { vertical[y] = true; break; }
            }
            var rows = Bands(vertical, box.Height / 50);
            if (rows.Count == 0 || rows.Count > 4) return Role.None;
            var columns = new int[rows.Count];
            for (int r = 0; r < rows.Count; r++) {
                var band = rows[r];
                var horizontal = new bool[box.Width];
                for (int y = band.Start; y < band.End; y++) {
                    int start = (box.Top + y) * w + box.Left;
                    for (int x = 0; x < box.Width; x++)
                        horizontal[x] |= Ink(p[start + x], bg);
                }
                var cells = Bands(horizontal, band.Length / 2);
                columns[r] = cells.Count;
                if (cells.Count > 4 || (r == 0 && cells.Count != 1)) return Role.None;
                for (int i = 0; i < cells.Count; i++) {
                    double expected = (i + .5) * box.Width / cells.Count;
                    if (Math.Abs(cells[i].Center - expected) > box.Width * .07 / cells.Count)
                        return Role.None;
                }
            }
            if (rows.Count == 1) return Fits(rows, box.Height, 1) ? Role.Owned : Role.None;
            if (rows.Count == 2 && Fits(rows, box.Height, 2)) {
                // 三项已选与只有标题和三项的候选几何相同，交由配对消歧。
                return columns[1] == 3 ? Role.Owned | Role.Panel : Role.Owned;
            }
            if (rows.Count == 2 && columns[1] == 2 && Fits(rows, box.Height, 3)) return Role.Panel;
            if (rows.Count >= 3 && columns[1] == 3 &&
                (Fits(rows, box.Height, rows.Count) || Fits(rows, box.Height, 4))) return Role.Panel;
            return Role.None;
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
