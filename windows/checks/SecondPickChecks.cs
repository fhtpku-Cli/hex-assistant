using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class SecondPickChecks {
        static readonly char[] Digits = "0123456789".ToCharArray();
        static int checks;

        static void Check(bool ok, string label) {
            checks++;
            if (!ok) throw new Exception("第二项：" + label);
        }

        static bool HasDigit(string text) {
            return text != null && text.IndexOfAny(Digits) >= 0;
        }

        static bool HasAll(string[] seen, string[] names) {
            if (seen == null) return false;
            foreach (string name in names) if (!seen.Contains(name)) return false;
            return true;
        }

        static Snapshot State(string hero, params string[] chosen) {
            return new Snapshot {
                Ready = true, FirstPickObserved = chosen.Length == 1, Phase = Phase.Cards, Chosen = chosen,
                Current = new Frame { Phase = Phase.Cards },
                Player = new Player { Champion = hero, Level = 9, ExpectedPicks = chosen.Length }
            };
        }

        static Rating Valid(Snapshot s, string name, string label) {
            Rating r = Synergy.Rate(s, name);
            Check(r != null && !r.Inactive, label + " 应有有效评分");
            Check(r.Floor >= 0 && r.Value <= 100 && r.Floor <= r.Value, label + " 两列应在 0..100 且 Floor<=Value");
            Check(!String.IsNullOrWhiteSpace(r.Reason), label + " 须有理由");
            return r;
        }

        // 不写死任何分数；只要求同样 9 级、同样英雄与属性下，二选严格优于 0/2 张。
        static void CheckBetter(string hero, string target, string prior, string amount, Rating second) {
            Rating none = Valid(State(hero), target, hero + "·" + target + " 无已选");
            Rating two = Valid(State(hero, prior, "家园卫士"), target, hero + "·" + target + " 已选两张");
            Check(second.Value > none.Value && second.Floor > none.Floor, hero + "·" + target + " 二选应高于零张的 Value 与 Floor");
            Check(second.Value > two.Value && second.Floor > two.Floor, hero + "·" + target + " 二选应高于两张的 Value 与 Floor");
            Check(second.Reason.Contains(amount), hero + "·" + target + " 二选理由应含 " + amount);
            Check(!HasDigit(none.Reason) && !HasDigit(two.Reason), hero + "·" + target + " 非二选理由不能写第二项数值");
        }

        // 这个状态的第二项加分应只由传入的候选项命中；破坏任一资格字段都回到普通评分。
        static void RejectNonSecond(string hero, string target, string label, Action<Snapshot> mutate) {
            Snapshot s = State(hero, "全心为你");
            mutate(s);
            Rating actual = Valid(s, target, hero + "·" + target + " " + label);
            Check(!HasDigit(actual.Reason), hero + "·" + target + " " + label + " 非二选不能写数值");
            Snapshot baseline = State(hero, "全心为你");
            baseline.Ready = false;
            baseline.Phase = s.Phase;
            baseline.Current = s.Current;
            baseline.Chosen = s.Chosen;
            baseline.Player.ExpectedPicks = s.Player.ExpectedPicks;
            Rating plain = Valid(baseline, target, hero + "·" + target + " " + label + " 普通基线");
            Check(actual.Value == plain.Value && actual.Floor == plain.Floor && actual.Reason == plain.Reason,
                hero + "·" + target + " " + label + " 状态不全不得套用第二项加分");
        }

        static void RejectAllNonSecond(string hero, string target) {
            RejectNonSecond(hero, target, "未确认首选", s => s.FirstPickObserved = false);
            RejectNonSecond(hero, target, "尚未就绪", s => s.Ready = false);
            RejectNonSecond(hero, target, "快照不在选择阶段", s => s.Phase = Phase.Chosen);
            RejectNonSecond(hero, target, "当前画面不是候选牌", s => s.Current.Phase = Phase.Shop);
            RejectNonSecond(hero, target, "当前画面缺失", s => s.Current = null);
            RejectNonSecond(hero, target, "赛程预期不是一张", s => s.Player.ExpectedPicks = 2);
            RejectNonSecond(hero, target, "未知预期张数", s => s.Player.ExpectedPicks = -1);
            RejectNonSecond(hero, target, "已选零张", s => { s.Chosen = new string[0]; s.Player.ExpectedPicks = 0; });
            RejectNonSecond(hero, target, "已选两张", s => { s.Chosen = new[] { "全心为你", "家园卫士" }; s.Player.ExpectedPicks = 2; });
            foreach (string entry in new[] { "潘朵拉的盒子", "质变：混沌", "质变：黄金阶", "质变：棱彩阶" })
                RejectNonSecond(hero, target, "入口牌不能充当已选结果：" + entry, s => s.Chosen = new[] { entry });
        }

        static Frame Row(params string[] names) {
            Rectangle[] anchors = new Rectangle[names.Length];
            for (int i = 0; i < names.Length; i++) anchors[i] = new Rectangle(20 + i * 120, 30, 100, 140);
            return new Frame { Phase = Phase.Cards, Tier = GameData.Augments[names[0]].Tier, Remaining = 2, Names = names, Anchors = anchors };
        }

        static Frame Owned(params string[] picks) {
            return new Frame { Phase = Phase.Chosen, Names = picks };
        }

        // 用 Follow 真实走完 0→1→2：稳定候选、已选动画、回候选进行下一选；第二轮候选中的名字原样进入第三轮已选。
        static Snapshot FollowToSecond(string hero, string prior, string target) {
            string[] firstNames = prior == "魔法转物理" ? new[] { prior, "大力", "急救用具" } : new[] { prior, "尖端发明家", "超强大脑" };
            string[] secondNames = new[] { target, "狙神飞星", "面包和黄油" };
            string[] thirdNames = new[] { "神圣干预", "黎明使者的坚决", "虚幻武器" };
            RoundTracker tracker = new RoundTracker();
            Player player = new Player { Session = "第二项-" + hero, Champion = hero, Level = 9, ExpectedPicks = -1 };
            long now = 0;
            Func<Frame, Frame, int, Snapshot> feed = (panel, owned, count) => tracker.Follow(panel, owned, player, count, now += 100);

            Frame firstRow = Row(firstNames);
            Snapshot warm = feed(firstRow, Owned(), 0);
            Check(!warm.Ready, hero + " 第一轮首帧不能视为已确认");
            Snapshot zero = feed(firstRow, Owned(), 0);
            Check(zero.Ready && zero.Chosen.Length == 0 && zero.Player.ExpectedPicks == 0 && zero.Phase == Phase.Cards && zero.Current.Phase == Phase.Cards,
                hero + " 第一轮应确认已选零张且处于候选阶段");
            Check(HasAll(zero.Current.Seen, firstNames), hero + " 第一轮 Seen 应记录稳定候选");

            tracker.FollowPick(Owned(prior), player, 1, now += 100, firstNames);
            Snapshot one = tracker.FollowPick(Owned(prior), player, 1, now += 100, firstNames);
            Check(!one.Ready && one.Chosen.Length == 1 && one.Chosen[0] == prior, hero + " 应确认已真实选到第一张");

            Frame secondRow = Row(secondNames);
            Snapshot secondWarm = feed(secondRow, Owned(prior), 1);
            Check(!secondWarm.Ready, hero + " 第二轮首帧不能立即给第二项加成");
            Check(secondWarm.Chosen.SequenceEqual(new[] { prior }), hero + " 第二轮首帧仍应只有已确认的第一张");
            Snapshot second = feed(secondRow, Owned(prior), 1);
            Check(second.Ready && second.Phase == Phase.Cards && second.Current != null && second.Current.Phase == Phase.Cards,
                hero + " 第二轮稳定后应为就绪候选快照");
            Check(second.Player.ExpectedPicks == 1, hero + " 第二轮 Follow 应确认本次是第二选");
            Check(second.Chosen.SequenceEqual(new[] { prior }), hero + " 第二轮已选应只有第一张真实牌");
            Check(second.Current.Names.Contains(target), hero + " 第二轮候选应包含待确认的目标牌");
            Check(HasAll(second.Current.Seen, firstNames) && HasAll(second.Current.Seen, secondNames),
                hero + " Seen 应跨轮保留第一轮候选并累计第二轮候选");

            feed(new Frame(), Owned(prior, target), 2);
            Snapshot picked = feed(new Frame(), Owned(prior, target), 2);
            Check(!picked.Ready && picked.Chosen.Length == 2 && picked.Chosen[0] == prior && picked.Chosen[1] == target,
                hero + " 应确认同一个目标牌名进入第二张已选");

            Frame thirdRow = Row(thirdNames);
            Snapshot thirdWarm = feed(thirdRow, Owned(prior, target), 2);
            Check(!thirdWarm.Ready, hero + " 已选两张后重新读候选仍需稳定两帧");
            Snapshot third = feed(thirdRow, Owned(prior, target), 2);
            Check(third.Ready && third.Phase == Phase.Cards && third.Current.Phase == Phase.Cards && third.Player.ExpectedPicks == 2,
                hero + " 第三轮应确认真实已选两张并进入下一轮");
            Check(third.Chosen.SequenceEqual(new[] { prior, target }) && third.Chosen.SequenceEqual(picked.Chosen),
                hero + " 第三轮已选应与刚确认的同两张牌一致");
            Check(HasAll(third.Current.Seen, firstNames) && HasAll(third.Current.Seen, secondNames) && HasAll(third.Current.Seen, thirdNames),
                hero + " 已选两张后 Seen 仍应保留整局跨轮记录");
            return second;
        }

        public static void Run() {
            checks = 0;
            Check(GameData.Augments["吞噬灵魂"].SecondBonus == 300, "吞噬灵魂第二选起始生命应为 300");
            Check(GameData.Augments["超凡邪恶"].SecondBonus == 40, "超凡邪恶第二选起始法强应为 40");
            Check(GameData.Augments["全心为你"].SecondBonus == 0, "未确认有第二项起始属性的强化不能记赠送值");

            Snapshot lux = FollowToSecond("Lux", "全心为你", "超凡邪恶");
            Rating lr = Valid(lux, "超凡邪恶", "拉克丝二选超凡邪恶");
            Check(!lr.Reason.Contains("300"), "超凡邪恶不能写吞噬灵魂的起始生命");
            CheckBetter("Lux", "超凡邪恶", "全心为你", "40", lr);
            RejectAllNonSecond("Lux", "超凡邪恶");

            Snapshot rell = FollowToSecond("Rell", "全心为你", "吞噬灵魂");
            Rating rr = Valid(rell, "吞噬灵魂", "芮尔二选吞噬灵魂");
            Check(!rr.Reason.Contains("40"), "吞噬灵魂不能写超凡邪恶的起始法强");
            CheckBetter("Rell", "吞噬灵魂", "全心为你", "300", rr);
            RejectAllNonSecond("Rell", "吞噬灵魂");

            Snapshot garen = FollowToSecond("Garen", "魔法转物理", "超凡邪恶");
            Rating gr = Valid(garen, "超凡邪恶", "盖伦已选魔法转物理二选超凡邪恶");
            Check(gr.Reason.Contains("40") && gr.Reason.Contains("法强"), "已选魔法转物理的物理英雄仍须说明二选送 40 法强");
            bool toAttack = gr.Reason.Contains("转攻击力") || gr.Reason.Contains("转为攻击力") ||
                gr.Reason.Contains("转成攻击力") || gr.Reason.Contains("转化为攻击力");
            Check(toAttack && gr.Reason.Contains("攻击力"), "已选魔法转物理的物理英雄须说明法强转为攻击力");
            Check(!HasDigit(gr.Reason.Replace("40", "")), "不得假设法强转攻击力的转化数值，只允许出现赠送的 40");
            RejectAllNonSecond("Garen", "超凡邪恶");
            Snapshot garenPlain = State("Garen", "魔法转物理");
            garenPlain.Ready = false;
            Rating gpr = Valid(garenPlain, "超凡邪恶", "盖伦非二选超凡邪恶");
            Check(!HasDigit(gpr.Reason), "非二选转换路径也不能写起始数值");

            Console.WriteLine("第二项：{0} 项断言通过（评分对照、非二选边界、魔法转物理、Follow 0→1→2 与跨轮 Seen）", checks);
        }
    }
}
