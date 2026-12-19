using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class ScaleChecks {
        const string Options = "火上浇油|循环往复|坦克引擎";
        const string Buttons = "金色刷新2次|刷新0次|刷新0次";
        static readonly string[] Patterns = {
            "吞噬灵魂|火上浇油|循环往复", "急救用具|循环往复|终极刷新", Options
        };

        enum Result { Full, Partial, Missed, Wrong }

        sealed class Counts {
            public int Full, Partial, Missed, Wrong;
            public void Add(Result result) {
                switch (result) {
                    case Result.Full: Full++; break;
                    case Result.Partial: Partial++; break;
                    case Result.Missed: Missed++; break;
                    default: Wrong++; break;
                }
            }
            public override string ToString() {
                return string.Format("full={0} partial={1} missed={2} wrong={3} total={4}",
                    Full, Partial, Missed, Wrong, Full + Partial + Missed + Wrong);
            }
        }

        static bool Unknown(Frame f) {
            return f.Remaining == -1 && f.SlotRemaining == null && f.CanReroll == null && f.Golden == null;
        }

        static bool Silent(Frame f, int count) {
            return f.Phase == Phase.Quiet && count == -1 && f.Names.Length == 0 &&
                f.Anchors.Length == 0 && Unknown(f);
        }

        static bool Cards(Frame f, int count, string pattern, Size size) {
            return count == -1 && f.Phase == Phase.Cards && string.Join("|", f.Names) == pattern &&
                f.Anchors.Length == 3 && f.Anchors[0].Right <= f.Anchors[1].Left &&
                f.Anchors[1].Right <= f.Anchors[2].Left && Enumerable.Range(0, 3).All(i =>
                    new Rectangle(Point.Empty, size).Contains(f.Anchors[i]) &&
                    f.Anchors[i].Contains(size.Width * (2 * i + 1) / 6, size.Height * 3 / 8));
        }

        static Result Positive(RegionReader reader, Bitmap image, Phase phase, string pattern) {
            int count;
            var f = reader.Read(image, out count);
            if (Silent(f, count)) return Result.Missed;
            if (f.Phase != phase) return Result.Wrong;
            if (phase == Phase.Chosen) {
                var names = pattern.Length == 0 ? new string[0] : new[] { pattern };
                return count == names.Length && f.Names.SequenceEqual(names) && Unknown(f) ? Result.Full : Result.Wrong;
            }
            if (phase == Phase.Shop)
                return count == -1 && f.Names.Length == 0 && Unknown(f) && f.Anchors.Length == 1 &&
                    new Rectangle(Point.Empty, image.Size).Contains(f.Anchors[0]) &&
                    f.Anchors[0].Contains(image.Width * 3 / 4, image.Height * 5 / 6) ? Result.Full : Result.Wrong;
            if (!Cards(f, count, pattern, image.Size)) return Result.Wrong;
            if (Unknown(f)) return Result.Partial;
            var first = new[] { true, false, false };
            return f.Remaining == -1 && f.SlotRemaining != null && f.SlotRemaining.SequenceEqual(new[] { 2, 0, 0 }) &&
                f.Golden != null && f.Golden.SequenceEqual(first) && f.CanReroll != null && f.CanReroll.SequenceEqual(first)
                ? Result.Full : Result.Wrong;
        }

        static bool Negative(RegionReader reader, Bitmap image, bool allowNames, bool missingDigit) {
            int count;
            var f = reader.Read(image, out count);
            return Silent(f, count) || (allowNames && Cards(f, count, Options, image.Size) &&
                (Unknown(f) || (missingDigit && RegionReaderChecks.ExactPartial(f, "金色刷新次|刷新0次|刷新0次"))));
        }

        // 先画文字再整体缩放，和直接使用小字号的栅格结果不同。只核对自绘文字控件。
        static void Counters(RegionReader reader, bool resize) {
            var totals=new Counts();
            foreach (int px in new[]{12,14,16,18,20,24,28,32,40,48})
            foreach (bool dark in new[]{true,false})
            foreach (bool bySlot in new[]{true,false})
            for (int i=0;i<10;i++) {
                var values=new[]{i,(i+1)%10,(i+2)%10};
                var active=bySlot ? values.Select(v=>v>0).ToArray() : new[]{i>0,false,i>0};
                string row=bySlot ? string.Join("|",values.Select(v=>"刷新"+v+"次")) :
                    i==0 ? "已刷新|不可刷新|不可刷新" : "可刷新|不可刷新|可刷新";
                using (var original=RegionReaderChecks.Draw(px*30,px*12,px,dark,"选择强化",Options,row,bySlot ? "" : "剩余刷新"+i+"次"))
                using (var scaled=resize ? new Bitmap(original,original.Width*5/6,original.Height*5/6) : null) {
                    var image=scaled ?? original;
                    int count;
                    var f=reader.Read(image,out count);
                    if (Silent(f,count)) { totals.Add(Result.Missed); continue; }
                    if (!Cards(f,count,Options,image.Size)) { totals.Add(Result.Wrong); continue; }
                    if (Unknown(f)) { totals.Add(Result.Partial); continue; }
                    bool ok=f.CanReroll!=null && f.CanReroll.SequenceEqual(active) && (bySlot
                        ? f.Remaining==-1 && f.SlotRemaining!=null && f.SlotRemaining.SequenceEqual(values) &&
                            f.Golden!=null && f.Golden.SequenceEqual(new bool[3])
                        : f.Remaining==i && f.SlotRemaining==null && f.Golden==null);
                    totals.Add(ok ? Result.Full : Result.Wrong);
                    if (!ok) Console.WriteLine("读数不一致 px={0} 深色={1} 分栏={2} 第一项={3}",px,dark,bySlot,i);
                }
            }
            Console.WriteLine("刷新读数 {0} {1}",resize ? "缩为5/6" : "原始",totals);
            if (totals.Wrong!=0 || totals.Full!=400) throw new Exception("刷新读数不一致或完整读数减少");
        }

        static void CounterPosition(RegionReader reader) {
            int accepted=0, rejected=0;
            foreach (int columns in new[]{3,4})
            foreach (int px in new[]{12,16,24,32})
            foreach (bool dark in new[]{true,false})
            foreach (int left in new[]{0,2}) {
                string names=Options+(columns==4 ? "|吞噬灵魂" : "");
                string buttons=left==0 ? "已刷新|已刷新|已刷新" : "可刷新|已刷新|可刷新";
                if (columns==4) buttons+="|已刷新";
                for (int pos=0; pos<=4; pos++) {
                    var rows=new System.Collections.Generic.List<string>{"选择强化",names,buttons};
                    rows.Insert(Math.Min(pos,3),"剩余刷新"+left+"次");
                    using (var b=RegionReaderChecks.Draw(columns*10*px,12*px,px,dark,rows.ToArray())) {
                        if (pos==4) {
                            var footer=new Rectangle(0,px*9,b.Width,px*3);
                            using (var copy=b.Clone(footer,b.PixelFormat))
                            using (var g=Graphics.FromImage(b)) {
                                g.FillRectangle(dark?Brushes.MidnightBlue:Brushes.Ivory,footer);
                                g.DrawImageUnscaled(copy,px*3,footer.Top);
                            }
                        }
                        int count;
                        var f=reader.Read(b,out count);
                        string id=columns+"栏 "+px+"px 深底="+dark+" 余"+left+" 位置="+pos;
                        if (count!=-1 || f.Phase!=Phase.Cards || string.Join("|",f.Names)!=names)
                            throw new Exception("计数位置影响候选 "+id);
                        if (pos==3) {
                            if (f.Remaining!=left || f.CanReroll==null || !f.CanReroll.SequenceEqual(
                                buttons.Split('|').Select(x=>x=="可刷新"))) throw new Exception("正常计数丢失 "+id);
                            accepted++;
                        } else {
                            if (!Unknown(f)) throw new Exception("误用其他位置的计数 "+id);
                            rejected++;
                        }
                    }
                }
            }
            Console.WriteLine("共享次数位置 正常={0} 错位只保留选卡={1}",accepted,rejected);
        }

        static void CoveredPrefixes(RegionReader reader) {
            int total=0;
            foreach (int px in new[]{12,14,16,18,20,24,32,40})
            foreach (bool dark in new[]{false,true})
            foreach (bool golden in new[]{false,true})
            foreach (int q in new[]{1,6,4}) {
                string buttons=golden ? "金色刷新2次|刷新1次|刷新0次" : "不可刷新|可刷新|已刷新";
                using (var original=RegionReaderChecks.Draw(px*30,px*12,px,dark,"选择强化",Options,buttons,
                    golden ? "" : "剩余刷新2次")) {
                    using (var g=Graphics.FromImage(original))
                        g.FillRectangle(dark ? Brushes.MidnightBlue : Brushes.Ivory,0,px*6,(int)(px*(golden?4.23:4.0)),px*3);
                    using (var small=q==1 ? null : new Bitmap(original,original.Width*(q-1)/q,original.Height*(q-1)/q)) {
                        int count;
                        var image=small ?? original;
                        var f=reader.Read(image,out count);
                        if (!Silent(f,count) && !(Cards(f,count,Options,image.Size) && Unknown(f)))
                            throw new Exception("遮住按钮前缀仍识别出刷新状态或卡名出错 " + px + "/" + dark + "/" + golden + "/" + q);
                        total++;
                    }
                }
            }
            Console.WriteLine("刷新前缀遮挡 {0} 张，未误报",total);
        }

        public static void Run() {
            var reader = new RegionReader();
            CounterPosition(reader);
            CoveredPrefixes(reader);
            ReducedChecks.Run();
            SessionChecks.NarrowPanels();
            Counters(reader,false); Counters(reader,true);
            var total = new Counts();
            var zero = new Counts();
            int negatives = 0, falsePositives = 0, emptyGroups = 0;
            foreach (int px in new[] { 12, 14, 16, 18, 20, 22, 24, 28, 32, 40, 48, 56, 64 })
            foreach (bool dark in new[] { true, false }) {
                string label = px + "px " + (dark ? "dark" : "lite");
                var group = new Counts();
                Action<Bitmap, Phase, string> measure = (image, phase, pattern) => {
                    using (image) {
                        var result = Positive(reader, image, phase, pattern);
                        group.Add(result);
                        total.Add(result);
                        if (result != Result.Full) Console.WriteLine("{0} {1} {2} {3}", label, result, phase, pattern);
                    }
                };
                foreach (var pattern in Patterns)
                    measure(RegionReaderChecks.Draw(px*30, px*12, px, dark, "选择强化", pattern, Buttons, ""), Phase.Cards, pattern);
                measure(RegionReaderChecks.Draw(px*20, px*6, px, dark, "已选强化1", "吞噬灵魂"), Phase.Chosen, "吞噬灵魂");
                measure(RegionReaderChecks.Draw(px*22, px*10, px, dark, "装备商店", "", "出售|购买"), Phase.Shop, "");
                Console.WriteLine("OCR {0} {1}", label, group);
                if (group.Full == 0) emptyGroups++;

                if (px > 20) continue;
                using (var image = RegionReaderChecks.Draw(px*20, px*6, px, dark, "已选强化0")) {
                    var result = Positive(reader, image, Phase.Chosen, "");
                    zero.Add(result);
                    if (result != Result.Full) Console.WriteLine("{0} {1} 零选", label, result);
                }
                Action<string, Bitmap, bool> reject = (name, image, allowNames) => {
                    using (image) {
                        negatives++;
                        if (!Negative(reader, image, allowNames, name == "数字缺失")) {
                            falsePositives++;
                            Console.WriteLine("{0} 误判 {1}", label, name);
                        }
                    }
                };
                reject("已选缺项", RegionReaderChecks.Draw(px*20, px*6, px, dark, "已选强化2", "吞噬灵魂"), false);
                reject("零选冲突", RegionReaderChecks.Draw(px*20, px*6, px, dark, "已选强化0", "吞噬灵魂"), false);
                reject("商店缺按钮", RegionReaderChecks.Draw(px*22, px*10, px, dark, "装备商店", "", "出售|"), false);
                reject("相似伪词", RegionReaderChecks.Draw(px*30, px*12, px, dark, "选择强化",
                    "火上浇油|循环往返|坦克引擎", Buttons, ""), false);
                reject("数字缺失", RegionReaderChecks.Draw(px*30, px*12, px, dark, "选择强化", Options,
                    "金色刷新次|刷新0次|刷新0次", ""), true);
                reject("刷新缺按钮", RegionReaderChecks.Draw(px*30, px*12, px, dark, "选择强化", Options,
                    "金色刷新2次||刷新0次", ""), true);
                var covered = RegionReaderChecks.Draw(px*30, px*12, px, dark, "选择强化", Options, Buttons, "");
                using (var g = Graphics.FromImage(covered))
                    g.FillRectangle(dark ? Brushes.MidnightBlue : Brushes.Ivory, px*14, px*3, px*2, px*3);
                reject("中间卡名遮挡", covered, false);
            }
            Console.WriteLine("OCR 正例 {0}", total);
            Console.WriteLine("OCR 补充零选 {0}", zero);
            Console.WriteLine("OCR 负例 wrong={0} total={1}", falsePositives, negatives);
            if (total.Wrong + zero.Wrong + falsePositives != 0 || emptyGroups != 0 || zero.Full == 0)
                throw new Exception(string.Format("局部识别误判 {0} 张，无完整命中 {1} 组，零选命中 {2} 张",
                    total.Wrong + zero.Wrong + falsePositives, emptyGroups, zero.Full));
        }
    }
}
