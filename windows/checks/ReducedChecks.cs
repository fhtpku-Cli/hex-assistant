using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 只读输入：自绘小字号三/四栏，把整张位图用 new Bitmap 缩到 5/6 或 3/4 后重读。
    // 缺数字时允许静默、仅有卡名或逐栏核对通过的部分读数。完整正例仍须全部命中。
    internal static class ReducedChecks {
        sealed class Case {
            public string Kind = "", Tag = "";
            public int Cols, Px;
            public bool Dark;
            public string Title = "选择强化";
            public string NamesRow = "", Buttons = "", Footer = "";
            public bool SilentOnly, Positive, NamesOnly, SharedKnown;
            public int Shared = -1;
            public int[] Slots;
            public bool[] Golden, CanReroll;
            public int CoverNameCol = -1, CoverDigitCol = -1;
            public bool HalfCover, CoverFooter;
            public string[] Names;
            public string Tier = "";
        }

        enum Outcome { Full, NamesOnly, Partial, Missed, Silent, Wrong }

        sealed class Tally {
            public int Full, NamesOnly, Partial, Missed, Silent, Wrong;
            public int Total { get { return Full + NamesOnly + Partial + Missed + Silent + Wrong; } }
            public void Add(Outcome outcome) {
                if (outcome == Outcome.Full) Full++;
                else if (outcome == Outcome.NamesOnly) NamesOnly++;
                else if (outcome == Outcome.Partial) Partial++;
                else if (outcome == Outcome.Missed) Missed++;
                else if (outcome == Outcome.Silent) Silent++;
                else Wrong++;
            }
        }

        static Case Negative(string kind, string tag, int cols, int px, bool dark,
            string names, string buttons, string footer, bool silentOnly) {
            return new Case { Kind = kind, Tag = tag, Cols = cols, Px = px, Dark = dark,
                NamesRow = names, Buttons = buttons, Footer = footer, SilentOnly = silentOnly };
        }

        static List<Case> Cases() {
            var cs = new List<Case>();
            Case c;

            // 缺字：卡名或标题缺字时整组证据不成立；按钮缺字时仍可读出完整卡名，但不得据此报刷新。
            cs.Add(Negative("缺字", "三栏-卡名缺字", 3, 12, false, "星界躯体|关键暴|全心为你", "", "", true));
            cs.Add(Negative("缺字", "四栏-卡名缺字", 4, 16, true, "大法师|回归基本功|利刃华尔|你摸不到", "", "", true));
            cs.Add(Negative("缺字", "三栏-卡名缺字2", 3, 18, true, "全心为|尖端发明家|超强大脑", "", "", true));
            cs.Add(Negative("缺字", "四栏-卡名缺字2", 4, 14, false, "你摸不到|残忍|飞升仪式|双发快", "", "", true));
            c = Negative("缺字", "三栏-标题缺字", 3, 14, true, "星界躯体|关键暴击|全心为你", "", "", true); c.Title = "选择强"; cs.Add(c);
            c = Negative("缺字", "四栏-标题缺字", 4, 18, false, "大法师|回归基本功|利刃华尔兹|你摸不到", "", "", true); c.Title = "选强化"; cs.Add(c);
            cs.Add(Negative("缺字", "三栏-按钮缺字", 3, 16, false, "星界躯体|关键暴击|全心为你", "刷2次|刷新0次|刷新1次", "", false));
            cs.Add(Negative("缺字", "四栏-按钮缺字", 4, 14, true, "全心为你|尖端发明家|超强大脑|面包和黄油", "刷新2次|金色刷1次|刷新0次|刷新2次", "", false));

            // 伪词：多一画或换一笔的近似词、传统字与未知按钮词，不得被补成合法词或数字。
            cs.Add(Negative("伪词", "三栏-卡名伪词", 3, 14, false, "全心唯你|关键暴击|魔法飞弹", "", "", true));
            cs.Add(Negative("伪词", "四栏-卡名伪词", 4, 16, true, "尖端发明家|超强大脑|魔法飞彈|面包和黄油", "", "", true));
            cs.Add(Negative("伪词", "三栏-卡名伪词2", 3, 18, true, "急救用貝|星界躯体|关键暴击", "", "", true));
            cs.Add(Negative("伪词", "四栏-卡名伪词2", 4, 12, false, "回位基本功|利刃华尔兹|你摸不到|残忍", "", "", true));
            cs.Add(Negative("伪词", "三栏-按钮伪词", 3, 16, false, "星界躯体|关键暴击|魔法飞弹", "刷新2次|未知刷新1次|刷新0次", "", false));

            // 遮挡：在原始位图上用底色盖住整词或字中，之后才整体缩小。
            c = Negative("遮挡", "三栏-遮整词", 3, 12, false, "全心为你|尖端发明家|超强大脑", "刷新2次|刷新0次|刷新1次", "", true); c.CoverNameCol = 1; cs.Add(c);
            c = Negative("遮挡", "四栏-遮整词", 4, 14, true, "大法师|回归基本功|利刃华尔兹|你摸不到", "刷新2次|刷新0次|刷新1次|刷新0次", "", true); c.CoverNameCol = 2; cs.Add(c);
            c = Negative("遮挡", "三栏-遮字中", 3, 16, true, "星界躯体|关键暴击|全心为你", "刷新2次|刷新1次|刷新0次", "", true); c.CoverNameCol = 0; c.HalfCover = true; cs.Add(c);
            c = Negative("遮挡", "四栏-遮字中", 4, 18, false, "双刀流|大地苏醒|尤里卡|残忍", "刷新2次|刷新0次|刷新1次|刷新0次", "", true); c.CoverNameCol = 1; c.HalfCover = true; cs.Add(c);

            cs.Add(Negative("重名冲突", "三栏-重名", 3, 14, false, "星界躯体|关键暴击|星界躯体", "刷新2次|刷新0次|刷新1次", "", true));
            cs.Add(Negative("重名冲突", "四栏-重名", 4, 16, true, "大法师|回归基本功|利刃华尔兹|大法师", "刷新2次|刷新0次|刷新1次|刷新0次", "", true));

            // 缺数字：卡名仍完整。允许只报卡名，但不允许把缺的字补成任意次数。
            cs.Add(Negative("缺数字", "三栏-分栏缺数字", 3, 12, false, "大力|灵巧|火狐", "金色刷新次|刷新1次|刷新0次", "", false));
            cs.Add(Negative("缺数字", "四栏-分栏缺数字", 4, 16, true, "全心为你|尖端发明家|超强大脑|面包和黄油", "刷新2次|金色刷新次|刷新0次|刷新1次", "", false));
            cs.Add(Negative("缺数字", "三栏-分栏缺数字2", 3, 18, true, "大法师|回归基本功|利刃华尔兹", "刷新2次|刷新0次|刷新次", "", false));
            cs.Add(Negative("缺数字", "四栏-分栏缺数字2", 4, 14, false, "你摸不到|残忍|飞升仪式|双发快射", "刷新次|刷新1次|刷新0次|刷新2次", "", false));
            cs.Add(Negative("缺数字", "三栏-总次数缺数字", 3, 16, true, "星界躯体|关键暴击|魔法飞弹", "", "剩余刷新次", false));
            cs.Add(Negative("缺数字", "四栏-总次数缺数字", 4, 12, false, "双刀流|大地苏醒|尤里卡|泰坦的坚决", "", "刷新次数", false));

            // 数字被覆盖：文字先画全，再用底色盖住数字及两侧，之后才整体缩小。
            c = Negative("数字被覆盖", "三栏-分栏数字被覆盖", 3, 16, false, "星界躯体|关键暴击|魔法飞弹", "刷新2次|金色刷新2次|刷新0次", "", false); c.CoverDigitCol = 1; cs.Add(c);
            c = Negative("数字被覆盖", "四栏-分栏数字被覆盖", 4, 18, true, "大法师|回归基本功|利刃华尔兹|你摸不到", "刷新2次|刷新1次|刷新0次|刷新2次", "", false); c.CoverDigitCol = 2; cs.Add(c);
            c = Negative("数字被覆盖", "三栏-分栏数字被覆盖2", 3, 12, true, "全心为你|尖端发明家|超强大脑", "刷新2次|刷新0次|刷新1次", "", false); c.CoverDigitCol = 2; cs.Add(c);
            c = Negative("数字被覆盖", "四栏-分栏数字被覆盖2", 4, 14, false, "双刀流|大地苏醒|尤里卡|泰坦的坚决", "刷新2次|刷新0次|刷新1次|刷新0次", "", false); c.CoverDigitCol = 3; cs.Add(c);
            c = Negative("数字被覆盖", "三栏-总数字被覆盖", 3, 18, true, "星界躯体|关键暴击|全心为你", "", "剩余刷新2次", false); c.CoverFooter = true; cs.Add(c);
            c = Negative("数字被覆盖", "四栏-总数字被覆盖", 4, 12, false, "大法师|回归基本功|利刃华尔兹|你摸不到", "", "剩余刷新1次", false); c.CoverFooter = true; cs.Add(c);

            // 冲突：来源互相矛盾或与品质规则矛盾时，不采信任一边；完整卡名照常可读。
            cs.Add(Negative("冲突", "三栏-分栏与总数矛盾", 3, 14, true, "全心为你|尖端发明家|超强大脑", "刷新2次|刷新0次|刷新1次", "剩余刷新2次", false));
            cs.Add(Negative("冲突", "四栏-分栏与总数矛盾", 4, 16, false, "双刀流|大地苏醒|尤里卡|泰坦的坚决", "刷新2次|刷新0次|刷新1次|刷新0次", "剩余刷新2次", false));
            cs.Add(Negative("冲突", "三栏-零次仍可刷新", 3, 12, false, "星界躯体|关键暴击|魔法飞弹", "可刷新|已刷新|可刷新", "剩余刷新0次", false));
            cs.Add(Negative("冲突", "四栏-零次仍可刷新", 4, 18, true, "大法师|回归基本功|利刃华尔兹|你摸不到", "可刷新|已刷新|已刷新|可刷新", "剩余刷新0次", false));
            cs.Add(Negative("冲突", "三栏-棱彩不能金色刷新", 3, 18, false, "大法师|回归基本功|利刃华尔兹", "金色刷新2次|刷新0次|刷新0次", "", false));
            cs.Add(Negative("冲突", "四栏-棱彩不能金色刷新", 4, 14, true, "双发快射|双刀流|大地苏醒|尤里卡", "刷新1次|金色刷新1次|刷新0次|刷新0次", "", false));

            // 少量正常对照，覆盖 14/16/18px、深浅底、三/四栏、分栏与共享刷新、仅卡名。
            // 前 3 例带完整分栏按钮；后 3 例无按钮，仅记录实际漏读（不判失败）。
            cs.Add(new Case { Positive = true, Kind = "正例", Tag = "三栏-银色金色刷新", Cols = 3, Px = 18, Dark = false,
                NamesRow = "大力|灵巧|火狐", Buttons = "金色刷新2次|刷新1次|刷新0次", Footer = "",
                Slots = new[] { 2, 1, 0 }, Golden = new[] { true, false, false }, CanReroll = new[] { true, true, false } });
            cs.Add(new Case { Positive = true, Kind = "正例", Tag = "四栏-金色混合刷新", Cols = 4, Px = 16, Dark = true,
                NamesRow = "全心为你|尖端发明家|超强大脑|面包和黄油", Buttons = "刷新2次|金色刷新1次|刷新0次|刷新3次", Footer = "",
                Slots = new[] { 2, 1, 0, 3 }, Golden = new[] { false, true, false, false }, CanReroll = new[] { true, true, false, true } });
            cs.Add(new Case { Positive = true, Kind = "正例", Tag = "三栏-棱彩分栏刷新", Cols = 3, Px = 18, Dark = true,
                NamesRow = "大法师|回归基本功|利刃华尔兹", Buttons = "刷新2次|刷新0次|刷新1次", Footer = "",
                Slots = new[] { 2, 0, 1 }, Golden = new[] { false, false, false }, CanReroll = new[] { true, false, true } });
            cs.Add(new Case { Positive = true, Kind = "正例", Tag = "四栏-共享刷新", Cols = 4, Px = 16, Dark = false,
                NamesRow = "潘朵拉的盒子|珠光护手|泰坦的坚决|科学狂人", Buttons = "", Footer = "剩余刷新2次", SharedKnown = true, Shared = 2 });
            cs.Add(new Case { Positive = true, Kind = "正例", Tag = "三栏-仅卡名深底", Cols = 3, Px = 14, Dark = true,
                NamesRow = "渴血|冰寒|注魔", Buttons = "", Footer = "", NamesOnly = true });
            cs.Add(new Case { Positive = true, Kind = "正例", Tag = "四栏-仅卡名浅底", Cols = 4, Px = 16, Dark = false,
                NamesRow = "双刀流|大地苏醒|尤里卡|残忍", Buttons = "", Footer = "", NamesOnly = true });
            return cs;
        }

        static void Prepare(Case c) {
            if (c.SilentOnly) return;
            c.Names = c.NamesRow.Split('|');
            if (c.Names.Length != c.Cols) throw new Exception("构造错误：卡名数与栏数不符 " + c.Tag);
            string tier = null;
            foreach (string n in c.Names) {
                if (!GameData.Augments.ContainsKey(n)) throw new Exception("构造错误：卡名不在目录 " + n + " / " + c.Tag);
                string t = GameData.Augments[n].Tier;
                if (tier == null) tier = t;
                else if (tier != t) throw new Exception("构造错误：同一对照混用品质 " + c.Tag);
            }
            c.Tier = tier;
            if (c.Positive && c.Slots != null &&
                (c.Slots.Length != c.Cols || c.Golden == null || c.Golden.Length != c.Cols ||
                 c.CanReroll == null || c.CanReroll.Length != c.Cols))
                throw new Exception("构造错误：正例次数数组长度不符 " + c.Tag);
        }

        static Bitmap Build(Case c) {
            int width = c.Cols * c.Px * 10, height = c.Px * 12;
            var image = RegionReaderChecks.Draw(width, height, c.Px, c.Dark, c.Title, c.NamesRow, c.Buttons, c.Footer);
            if (c.CoverNameCol < 0 && c.CoverDigitCol < 0 && !c.CoverFooter) return image;
            using (var g = Graphics.FromImage(image))
            using (var brush = new SolidBrush(c.Dark ? Color.MidnightBlue : Color.Ivory)) {
                if (c.CoverNameCol >= 0) {
                    int center = c.Px * 5 * (2 * c.CoverNameCol + 1);
                    int half = c.HalfCover ? c.Px : c.Px * 4;
                    g.FillRectangle(brush, center - half, c.Px * 3, half * 2, c.Px * 3);
                }
                if (c.CoverDigitCol >= 0) {
                    int center = c.Px * 5 * (2 * c.CoverDigitCol + 1);
                    g.FillRectangle(brush, center - c.Px, c.Px * 6, c.Px * 3, c.Px * 4);
                }
                if (c.CoverFooter) {
                    int center = width / 2;
                    g.FillRectangle(brush, center - c.Px, c.Px * 9, c.Px * 3, c.Px * 3);
                }
            }
            return image;
        }

        static bool AllUnknown(Frame f) {
            return f.Remaining == -1 && f.SlotRemaining == null && f.CanReroll == null && f.Golden == null;
        }

        static bool Silent(Frame f, int count) {
            return count == -1 && f.Phase == Phase.Quiet && f.Names.Length == 0 && f.Anchors.Length == 0 &&
                f.Tier == "" && AllUnknown(f);
        }

        static Outcome NegativeOutcome(Frame f, int count, Case c) {
            if (Silent(f, count)) return Outcome.Silent;
            if (c.SilentOnly) return Outcome.Wrong;
            if ((c.Kind == "缺数字" || c.CoverDigitCol >= 0) && count == -1 && f.Phase == Phase.Cards &&
                f.Names.SequenceEqual(c.Names) && f.Tier == c.Tier &&
                RegionReaderChecks.ExactPartial(f, c.Buttons, c.CoverDigitCol)) return Outcome.Partial;
            if (f.Phase == Phase.Cards && f.Names.SequenceEqual(c.Names) && AllUnknown(f) &&
                (f.Tier == "" || f.Tier == c.Tier)) return Outcome.NamesOnly;
            return Outcome.Wrong;
        }

        static Outcome PositiveOutcome(Frame f, int count, Case c) {
            if (Silent(f, count)) return Outcome.Missed;
            if (f.Phase != Phase.Cards || !f.Names.SequenceEqual(c.Names)) return Outcome.Wrong;
            if (f.Tier != "" && f.Tier != c.Tier) return Outcome.Wrong;
            if (c.NamesOnly) {
                if (!AllUnknown(f)) return Outcome.Wrong;
                return f.Tier == c.Tier ? Outcome.Full : Outcome.NamesOnly;
            }
            if (c.Slots != null) {
                if (f.Remaining != -1) return Outcome.Wrong;
                if (f.SlotRemaining != null && !f.SlotRemaining.SequenceEqual(c.Slots)) return Outcome.Wrong;
                if (f.Golden != null && !f.Golden.SequenceEqual(c.Golden)) return Outcome.Wrong;
                if (f.CanReroll != null && !f.CanReroll.SequenceEqual(c.CanReroll)) return Outcome.Wrong;
                if (f.Tier == c.Tier && f.SlotRemaining != null && f.Golden != null && f.CanReroll != null)
                    return Outcome.Full;
                return AllUnknown(f) ? Outcome.NamesOnly : Outcome.Partial;
            }
            if (c.SharedKnown) {
                if (f.SlotRemaining != null || f.Golden != null) return Outcome.Wrong;
                if (f.Remaining != -1 && f.Remaining != c.Shared) return Outcome.Wrong;
                if (f.CanReroll != null) return Outcome.Wrong;
                if (f.Tier == c.Tier && f.Remaining == c.Shared) return Outcome.Full;
                return AllUnknown(f) ? Outcome.NamesOnly : Outcome.Partial;
            }
            return Outcome.Wrong;
        }

        static string Fmt(int[] values) {
            return values == null ? "null" : string.Join(",", values.Select(v => v.ToString()).ToArray());
        }

        static string Fmt(bool[] values) {
            return values == null ? "null" : string.Join(",", values.Select(v => v ? "1" : "0").ToArray());
        }

        static string Show(Frame f, int count) {
            return "phase=" + f.Phase + " count=" + count + " names=[" + string.Join("|", f.Names) +
                "] tier=" + f.Tier + " rem=" + f.Remaining + " slots=" + Fmt(f.SlotRemaining) +
                " golden=" + Fmt(f.Golden) + " can=" + Fmt(f.CanReroll);
        }

        public static void Run() {
            var cases = Cases();
            foreach (Case c in cases) Prepare(c);
            var reader = new RegionReader();
            var tallies = new Dictionary<string, Tally>();
            var order = new List<string>();
            var posTotal = new Tally();
            var posScale = new[] { new Tally(), new Tally() };
            int misreads = 0;
            foreach (Case c in cases) {
                for (int s = 0; s < 2; s++) {
                    int num = s == 0 ? 5 : 3, den = s == 0 ? 6 : 4;
                    string scaleName = s == 0 ? "5/6" : "3/4";
                    using (var original = Build(c))
                    using (var image = new Bitmap(original, original.Width * num / den, original.Height * num / den)) {
                        int count;
                        Frame f = reader.Read(image, out count);
                        if (c.Positive) {
                            Outcome outcome = PositiveOutcome(f, count, c);
                            posTotal.Add(outcome);
                            posScale[s].Add(outcome);
                            if (outcome == Outcome.Wrong) {
                                misreads++;
                                Console.WriteLine("误读 正例 {0} {1}px {2} {3}：{4}", c.Tag, c.Px, scaleName,
                                    c.Dark ? "深底" : "浅底", Show(f, count));
                            } else Console.WriteLine("正例 {0} {1}px {2} {3} -> {4} 实际名称=[{5}]", c.Tag, c.Px,
                                scaleName, c.Dark ? "深底" : "浅底", outcome, string.Join("|", f.Names));
                            continue;
                        }
                        Outcome neg = NegativeOutcome(f, count, c);
                        Tally t;
                        if (!tallies.TryGetValue(c.Kind, out t)) {
                            t = new Tally(); tallies[c.Kind] = t; order.Add(c.Kind);
                        }
                        t.Add(neg);
                        if (neg == Outcome.Wrong) {
                            misreads++;
                            Console.WriteLine("误读 反例 {0}/{1} {2}px {3} {4}：{5}", c.Kind, c.Tag, c.Px,
                                scaleName, c.Dark ? "深底" : "浅底", Show(f, count));
                        }
                    }
                }
            }
            int negTotal = 0, negSilent = 0, negNames = 0, negPartial = 0, negWrong = 0;
            Console.WriteLine("小字缩放反例（每例另经 5/6 与 3/4 各读一次）：");
            foreach (string kind in order) {
                Tally t = tallies[kind];
                negTotal += t.Total; negSilent += t.Silent; negNames += t.NamesOnly; negPartial += t.Partial; negWrong += t.Wrong;
                Console.WriteLine("  {0}：共 {1}，静默 {2}，仅正确卡名 {3}，部分读数 {4}，误读 {5}", kind, t.Total, t.Silent, t.NamesOnly, t.Partial, t.Wrong);
            }
            Console.WriteLine("反例合计 {0}：静默 {1}，仅正确卡名 {2}，部分读数 {3}，误读 {4}", negTotal, negSilent, negNames, negPartial, negWrong);
            Console.WriteLine("正例 5/6：完整 {0}，仅卡名 {1}，部分 {2}，未确认 {3}，误读 {4}",
                posScale[0].Full, posScale[0].NamesOnly, posScale[0].Partial, posScale[0].Missed, posScale[0].Wrong);
            Console.WriteLine("正例 3/4：完整 {0}，仅卡名 {1}，部分 {2}，未确认 {3}，误读 {4}",
                posScale[1].Full, posScale[1].NamesOnly, posScale[1].Partial, posScale[1].Missed, posScale[1].Wrong);
            Console.WriteLine("小字缩放合计：反例 {0} 张，正例 {1} 张；误读 {2}", negTotal, posTotal.Total, misreads);
            if (misreads != 0 || posTotal.Full != posTotal.Total) throw new Exception("小字缩放存在误读或漏读");
        }
    }
}
