using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    internal static class CardChangeChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("同框文字检查：" + message);
        }

        static int Compare(int px, string[] labels, bool dark) {
            var groups = new List<CardChanges>();
            using (var image = new Bitmap(px*12,px*2))
            using (var font = new Font("Microsoft YaHei",px,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment=StringAlignment.Center }) {
                var area = new[] { new Rectangle(Point.Empty,image.Size) };
                foreach (string label in labels) {
                    using (var g = Graphics.FromImage(image)) {
                        g.Clear(dark ? Color.MidnightBlue : Color.Ivory);
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        g.DrawString(label,font,dark ? Brushes.White : Brushes.Black,image.Width/2,0,format);
                    }
                    var current = new CardChanges(image,area);
                    image.SetPixel(3,3,dark ? Color.White : Color.Black);
                    Check(!current.Differs(new CardChanges(image,area)),"单像素误撤 " + label);
                    using (var g = Graphics.FromImage(image))
                    using (var dim = new SolidBrush(Color.FromArgb(20,Color.Black)))
                        g.FillRectangle(dim,area[0]);
                    Check(!current.Differs(new CardChanges(image,area)),"整体变暗误撤 " + label);
                    for (int i=0;i<groups.Count;i++)
                        Check(current.Differs(groups[i]),px + "px 未区分 " + labels[i] + " 与 " + label);
                    groups.Add(current);
                }
            }
            return labels.Length*(labels.Length-1)/2;
        }

        // 分栏控制区尚未证明代表刷新次数。装饰文字变化不得触发额外切换。
        static void Separate() {
            foreach (int n in new[] { 3, 4 }) foreach (int width in new[] {1280,1920,2560}) {
                int h=width*9/16; double scale=width==1280 ? .75 : width==1920 ? 1 : 1.25;
                using (var original=SeparateChecks.Draw(width,h,n,scale,""))
                using (var decoration=SeparateChecks.Draw(width,h,n,scale,"缺次数"))
                using (var missing=SeparateChecks.Draw(width,h,n,scale,"残缺")) {
                    Rectangle p,o,f; Rectangle[] slots;
                    Check(PanelLocator.Locate(original,out p,out o,true,out slots,out f,false) && slots!=null,"分栏未定位");
                    var first=new CardChanges(original,slots);
                    Check(!first.Differs(new CardChanges(decoration,slots)),"装饰数字导致误撤");
                    Check(first.Differs(new CardChanges(missing,slots)),"标题损坏仍保留");
                }
            }
        }

        static void Combined() {
            foreach (int px in new[] {12,18,24,30,40,48}) foreach (bool dark in new[]{true,false}) {
                const string titles = "火上浇油|循环往复|坦克引擎|吞噬灵魂";
                const string controls = "刷新2次|刷新2次|刷新2次|刷新2次";
                using (var original = RegionReaderChecks.Draw(px*40,px*12,px,dark,"选择强化",titles,controls,"")) {
                    var area = new[] { new Rectangle(Point.Empty,original.Size) };
                    var first = new CardChanges(original,area);
                    for (int slot=0;slot<4;slot++) {
                        var next = controls.Split('|');
                        next[slot]="刷新5次";
                        using (var changed = RegionReaderChecks.Draw(px*40,px*12,px,dark,"选择强化",titles,String.Join("|",next),""))
                            Check(first.Differs(new CardChanges(changed,area)),px+"px 第"+(slot+1)+"栏未区分2和5");
                    }
                }
            }
        }

        internal static void Run() {
            Combined();
            Separate();
            int names=0, counters=0;
            var labels = GameData.Augments.Keys.ToArray();
            var controls = new[] {"可刷新","不可刷新","已刷新"}.Concat(
                new[] {"刷新","金色刷新","剩余刷新","刷新次数"}.SelectMany(p =>
                    Enumerable.Range(0,10).Select(n => p+n+"次"))).ToArray();
            foreach (int px in new[] {12,18,24,30,40,48}) foreach (bool dark in new[]{true,false}) {
                names += Compare(px,labels,dark);
                counters += Compare(px,controls,dark);
            }
            Console.WriteLine("同框逐对检查，名称 {0} 对，刷新文字 {1} 对，单像素与整体变暗通过",names,counters);
        }
    }
}
