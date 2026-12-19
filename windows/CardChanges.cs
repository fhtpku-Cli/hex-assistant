using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;

namespace HexAssistant {
    // 只用于提前撤回。每个方向只保留逐行、逐列的笔画边缘数量，不保存原图或二值字形。
    internal sealed class CardChanges {
        readonly Rectangle[] areas;
        readonly int[][] counts;
        readonly bool combined;
        readonly Rectangle[] shop;

        internal CardChanges(Bitmap canvas, Rectangle[] regions, bool exactAreas = false, bool shopControls = false) {
            if (shopControls) {
                shop=(Rectangle[])regions.Clone();
                regions=PanelLocator.ShopWords(canvas,shop);
            }
            combined = !exactAreas && regions.Length==1;
            areas = new Rectangle[regions.Length];
            counts = new int[regions.Length][];
            for (int i = 0; i < areas.Length; i++) {
                // 整块自绘面板也有刷新文字。分立卡只比较标题，不把下方装饰数字当次数。
                areas[i] = exactAreas || regions.Length == 1 ? regions[i] : PanelLocator.TitleBand(regions[i]);
                counts[i] = Project(canvas, areas[i], shopControls, combined);
            }
        }

        internal CardChanges Resample(Bitmap canvas) { return new CardChanges(canvas,shop ?? areas,!combined,shop!=null); }

        // 只在独立帧已触发撤回时用。逐栏的强弱边缘须完全一致，不能用整排撤回的噪点容差。
        internal bool[] Unchanged(CardChanges next) {
            var same = new bool[areas.Length];
            if (areas.Length != next.areas.Length) return same;
            for (int i=0; i<same.Length; i++)
                same[i] = areas[i] == next.areas[i] && counts[i].SequenceEqual(next.counts[i]);
            return same;
        }

        internal bool Differs(CardChanges next) {
            if (areas.Length != next.areas.Length || combined!=next.combined) return true;
            for (int i = 0; i < areas.Length; i++) {
                if (areas[i] != next.areas[i]) return true;
                var current = next.counts[i];
                var before = counts[i];
                int difference = 0, n = before.Length/2;
                // 空白背景上的一个孤立噪点最多新增两条水平边，每条在行列各计一次。
                for (int k = 0; k < n; k++) {
                    // 两档各自容许一个噪点，不重复累计同一像素。
                    if (combined && k==n/2) difference=0;
                    // 弱边缘含抗锯齿和亮度变化。只累计两帧计数范围不重叠的部分。
                    difference += Math.Max(0,Math.Max(current[k+n]-before[k],before[k+n]-current[k]));
                    if (difference > 4) return true;
                }
            }
            return false;
        }

        // 既有浅底深字也有深底浅字。只统计相邻像素的明显明暗变化，忽略缓慢渐变。
        static int Light(int p) { return ((p & 255) + ((p >> 7) & 510) + ((p >> 16) & 255)) >> 2; }

        static int[] Project(Bitmap canvas, Rectangle area, bool relative, bool combined) {
            int w = area.Width, h = area.Height;
            int span = w+h, n = combined ? span*4 : span*2;
            int[] counts = new int[n*2], row = new int[w];
            var data = canvas.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                int loose=26, strict=38;
                if (relative) {
                    // 店面文字在禁用和高亮时颜色会变，边缘阈值按该控件自身的明暗跨度缩放。
                    int min=255, max=0;
                    for (int y=0; y<h; y++) {
                        Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,w);
                        foreach (int pixel in row) {
                            int light=Light(pixel);
                            min=Math.Min(min,light); max=Math.Max(max,light);
                        }
                    }
                    loose=Math.Max(8,(max-min)*11/100);
                    strict=Math.Max(12,(max-min)*19/100);
                }
                for (int y = 0; y < h; y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,w);
                    int left = Light(row[0]);
                    for (int x = 1; x < w; x++) {
                        int tone = Light(row[x]);
                        int contrast = Math.Abs(left-tone);
                        // 分开累计变亮和变暗的边缘，避免相似数字的左右笔画相互抵消。
                        int side = left < tone ? 0 : span;
                        if (contrast > loose) { counts[side+x]++; counts[side+w+y]++; }
                        if (contrast > strict) { counts[n+side+x]++; counts[n+side+w+y]++; }
                        // 整块面板的灰色按钮可能比标题暗得多。保留原有阈值，另算低对比度文字。
                        if (combined && contrast>9) {
                            side+=2*span;
                            counts[side+x]++; counts[side+w+y]++;
                            if (contrast>16) { counts[n+side+x]++; counts[n+side+w+y]++; }
                        }
                        left = tone;
                    }
                }
            } finally { canvas.UnlockBits(data); }
            return counts;
        }
    }
}
