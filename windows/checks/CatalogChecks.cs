using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    internal static class CatalogChecks {
        // 逐项隔离标题读数。用一张卡定位问题，不提交单张候选给决策层。
        static string ReadOne(RegionReader reader, string word, int px) {
            Func<int,int> unit = x => (int)Math.Round(x * px/24.0);
            using (var image = new Bitmap(unit(364),unit(586))) {
                using (var g = Graphics.FromImage(image))
                using (var font = new Font("Microsoft YaHei",px,FontStyle.Regular,GraphicsUnit.Pixel))
                using (var align = new StringFormat { Alignment = StringAlignment.Center }) {
                    g.Clear(Color.MidnightBlue);
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.DrawString(word,font,Brushes.White,unit(182),unit(262),align);
                    g.DrawString("持续生效",font,Brushes.White,unit(182),unit(382),align);
                }
                var frame = reader.ReadSeparate(image,new[]{new Rectangle(Point.Empty,image.Size)});
                return frame.Names.SingleOrDefault();
            }
        }

        internal static int Run() {
            var watch = Stopwatch.StartNew();
            var reader = new RegionReader();
            int errors = 0;
            var invalid = new[] { "", "强化未解锁", "坦克引擎？", "循环往复！", "假火上浇油", "术师", "升级：", "吞噬灵", "火上  浇", "未知图标" };
            foreach (int px in new[]{12,18,24,30,40,48}) {
                var missing = new List<string>();
                var wrong = new List<string>();
                foreach (string name in GameData.Augments.Keys) {
                    string got = ReadOne(reader,name,px);
                    if (got==null) missing.Add(name);
                    else if (got!=name) wrong.Add(name+"→"+got);
                }
                foreach (string name in invalid) {
                    string got = ReadOne(reader,name,px);
                    if (got!=null) wrong.Add(name+"→"+got);
                }
                Console.WriteLine("全目录 {0}px 漏读={1} 误判={2} 正例={3} 反例={4}",px,missing.Count,wrong.Count,GameData.Augments.Count,invalid.Length);
                if (missing.Count>0) Console.WriteLine("漏读样例 "+String.Join("、",missing.Take(18)));
                if (wrong.Count>0) Console.WriteLine("误判样例 "+String.Join("、",wrong.Take(18)));
                errors+=missing.Count+wrong.Count;
            }
            Console.WriteLine("目录耗时 {0} ms",watch.ElapsedMilliseconds);
            return errors==0 ? 0 : 1;
        }
    }
}
