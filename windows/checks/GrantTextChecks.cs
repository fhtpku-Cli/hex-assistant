using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 只走 Analysis.Read 的两块文字区域：自绘候选、已选和商店都先由真实 OCR 读取。
    // 混沌行只来得及留下第一份金色奖励时，不能凭残缺名单给出商店建议；
    // 补出第二份银色奖励后恢复，下一轮必须读到真实已选和两轮已见候选；
    // 同排普通棱彩则是混沌行的合法单份结果，仍应在两帧后正常恢复。
    internal static class GrantTextChecks {
        const string Gold = "吞噬灵魂";
        const string Silver = "急救用具";
        static readonly string[] ChaosRow = { "全能龙魂", "质变：混沌", "巨像的勇气" };
        static readonly string[] Old = { "灵巧", "残忍" };
        static readonly string[] Next = { "火上浇油", "循环往复", "坦克引擎" };

        static void Check(bool ok, string reason) {
            if (!ok) throw new InvalidOperationException("质变文字检查：" + reason);
        }

        static string Names(string[] names) { return String.Join("、", names); }

        // 自绘文字先由真实区域 OCR 读一遍，避免把造图失败误判成业务限制。
        static Bitmap Cards(string[] row, string tier) {
            Check(row.Length == 3, "自绘候选必须三栏");
            var bmp = RegionReaderChecks.Draw(960, 380, 32, false, "选择强化", String.Join("|", row),
                "刷新0次|刷新1次|刷新0次", "");
            try {
                int count;
                var frame = new RegionReader().Read(bmp, out count);
                Check(frame.Phase == Phase.Cards && count == -1 && frame.Names.SequenceEqual(row) &&
                    frame.Anchors.Length == 3 && frame.Tier == tier && frame.SlotRemaining != null &&
                    frame.SlotRemaining.SequenceEqual(new[] { 0, 1, 0 }),
                    "自绘候选未读全：" + Names(frame.Names));
                return bmp;
            } catch { bmp.Dispose(); throw; }
        }

        static Bitmap Shop() {
            var bmp = RegionReaderChecks.Draw(720, 300, 32, true, "装备商店", "", "出售|购买");
            try {
                int count;
                var frame = new RegionReader().Read(bmp, out count);
                Check(frame.Phase == Phase.Shop && count == -1 && frame.Anchors.Length == 1, "自绘商店未读全");
                return bmp;
            } catch { bmp.Dispose(); throw; }
        }

        static Bitmap Owned(params string[] names) {
            var bmp = RegionReaderChecks.Draw(1450, 144, 28, false, "已选强化" + names.Length, String.Join("|", names));
            try {
                int count;
                var frame = new RegionReader().Read(bmp, out count);
                Check(frame.Phase == Phase.Chosen && count == names.Length && frame.Names.SequenceEqual(names),
                    "自绘已选区未读全(" + names.Length + "项)：" + Names(frame.Names));
                return bmp;
            } catch { bmp.Dispose(); throw; }
        }

        static Advice Read(Analysis app, string json, string session, ref long time, Bitmap panel, Bitmap owned,
            out Placement layout, out Snapshot captured) {
            Snapshot seen = null;
            var advice = app.Read(json, session, time += 100, new Size(1920, 1080), 1f, panel, new Point(160, 90),
                owned, null, out layout, s => { seen = s; return null; });
            captured = seen;
            return advice;
        }

        static void Silent(Advice advice, Placement layout, Snapshot state, string tag) {
            Check(advice.Tips.Length == 0 && layout.Strips.Length == 0 && layout.Summary.IsEmpty && state == null,
                tag + " 应保持静默，实得建议 " + advice.Tips.Length + " 条、贴条 " + layout.Strips.Length + " 条");
        }

        static void InitialRow(Analysis app, string json, string session, ref long time, Bitmap cards, Bitmap owned,
            out Placement layout, out Snapshot state) {
            var advice = Read(app, json, session, ref time, cards, owned, out layout, out state);
            Check(advice.Tips.Length == 0 && layout.Strips.Length == 0 && state == null, "初始混沌候选行首帧不应提前稳定");
            advice = Read(app, json, session, ref time, cards, owned, out layout, out state);
            Check(advice.Tips.Length == 3 && layout.Strips.Length == 3 && state != null && state.Ready &&
                state.Current.Names.SequenceEqual(ChaosRow) && state.Current.Names.Contains("质变：混沌") &&
                state.Chosen.SequenceEqual(Old) && state.Current.Seen.SequenceEqual(ChaosRow) &&
                advice.Tips.Select(t => t.Title).SequenceEqual(ChaosRow),
                "自绘质变混沌行未读全或初始建议名单不符");
        }

        // 同一条识别路径对比随机两项和普通单项，下一轮同时检查已选与已见。
        static void Replay(bool random) {
            var app = new Analysis();
            var json = AnalysisChecks.Sample("芮尔");
            string session = random ? "漏动画" : "同排普通棱彩";
            long time = 0;
            var complete = Old.Concat(random ? new[] { Gold, Silver } : new[] { ChaosRow[2] }).ToArray();
            Placement layout; Snapshot state;
            using (var cards = Cards(ChaosRow, "棱彩"))
            using (var oldOwned = Owned(Old))
            using (var shop = Shop())
            using (var chosen = Owned(complete))
            using (var next = Cards(Next, "金色")) {
                InitialRow(app, json, session, ref time, cards, oldOwned, out layout, out state);
                if (random) using (var partial = Owned(Old.Concat(new[] { Gold }).ToArray())) {
                    for (int i = 0; i < 2; i++) {
                        var early = Read(app, json, session, ref time, shop, partial, out layout, out state);
                        Silent(early, layout, state, "仅首份奖励，第 " + (i+1) + " 帧");
                    }
                }
                var advice = Read(app, json, session, ref time, shop, chosen, out layout, out state);
                Silent(advice, layout, state, session + " 完整名单首帧");
                advice = Read(app, json, session, ref time, shop, chosen, out layout, out state);
                Check(advice.Tips.Length == 1 && layout.Strips.Length == 1, session + " 完整名单双帧后应恢复商店建议");
                advice = Read(app, json, session, ref time, next, chosen, out layout, out state);
                Silent(advice, layout, state, session + " 下一轮首帧");
                advice = Read(app, json, session, ref time, next, chosen, out layout, out state);
                Check(advice.Tips.Length == 3 && layout.Strips.Length == 3 && advice.Tips.Select(t => t.Title).SequenceEqual(Next) &&
                    state != null && state.Ready && state.Chosen.SequenceEqual(complete) &&
                    state.Current.Names.SequenceEqual(Next) && state.Current.Seen.SequenceEqual(ChaosRow.Concat(Next)),
                    session + " 下一轮已选或候选有误");
            }
        }

        internal static void Run() {
            Replay(false);
            Replay(true);
            Console.WriteLine("质变文字 OCR 通过，同排棱彩、分批奖励和下一轮名单均正确");
        }
    }
}
