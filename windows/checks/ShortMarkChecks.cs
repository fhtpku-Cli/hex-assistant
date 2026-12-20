using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 标记消失后，只有两帧同槽标记和两次独享图案都齐全才确认首选。
    internal static class ShortMarkChecks {
        static void Check(bool ok, string why) {
            if (!ok) throw new Exception("短标记：" + why);
        }

        static void Quiet(Advice advice, Placement layout, string why) {
            Check(advice.Tips.Length == 0 && layout.Strips.Length == 0 && layout.Summary.IsEmpty, why + " 仍有建议");
        }

        static void Timing(OwnedGrid grid, int aid, int wrong, int shared, string hero, string target, string bonus, int width) {
            string[] row = width == 3 ? new[]{"吵闹鬼","急救用具","防护面纱"}
                : new[]{"吵闹鬼","急救用具","海洋龙魂","防护面纱"};
            string[] next = new[]{target,"循环往复","坦克引擎"};
            const string wrongName = "火上浇油";
            Check(!row.Contains(wrongName) && !next.Contains(wrongName), hero + " 错图不能出现在候选名单");
            var app = new Analysis(grid);
            Snapshot seen = null;
            app.CardsConfirmed += s => { seen=s; };
            string json = AnalysisChecks.Sample(hero);
            Func<string[],int,int,Analysis.Observation> scan = (names,held,slot) => {
                using (var canvas = PickChecks.Draw(names,held,slot,PickChecks.Case.First,false)) {
                    var frame = app.Scan(json,"首排",canvas);
                    Check(frame != null && frame.Pick == slot && frame.Count == (held == 0 ? 0 : 1) &&
                        frame.Panel.Names.SequenceEqual(names),hero + " " + width + "栏 输入错误");
                    return frame;
                }
            };
            var start = scan(row,0,-1);
            var marked = scan(row,0,1);
            var shifted = scan(row,0,0);
            var icon = scan(next,aid,-1);
            var mismatch = scan(next,wrong,-1);
            var common = scan(next,shared,-1);
            var mixed = (string[])row.Clone();
            mixed[0] = "质变：黄金阶";
            var random = scan(mixed,0,-1);
            var randomMark = scan(mixed,0,1);

            foreach (string mode in new[]{"正常","边界","仅一帧","不同槽","首图超时","断帧超时","中断","共用图案","随机入口","错图","跳过标记","首图后中断","次图变化"}) {
                app.Reset();
                long time = 0;
                seen = null;
                Placement layout = null;
                Func<Analysis.Observation,Advice> read = input => app.Commit(input,time+=100,1,out layout);
                string tag = hero + " " + width + "栏 " + mode;
                bool positive = mode == "正常" || mode == "边界";

                var initial = mode == "随机入口" ? random : start;
                var firstMark = mode == "随机入口" ? randomMark : marked;
                var a = read(initial);
                Quiet(a,layout,tag + " 首排第1帧");
                a = read(initial);
                Check(a.Tips.Length == width && layout.Strips.Length == width, tag + " 首排未确认");
                a = read(firstMark);
                Quiet(a,layout,tag + " 标记第1帧");
                if (mode == "跳过标记") app.SkipSelection(1);
                if (mode != "仅一帧") {
                    a = read(mode == "不同槽" ? shifted : firstMark);
                    Quiet(a,layout,tag + " 标记第2帧");
                }

                if (mode == "边界") time += 450;       // 稳定帧 t=200，首个图标 t=950，恰晚 750ms。
                if (mode == "首图超时") time += 451;   // 首个图标 t=951，晚 751ms。
                if (mode == "中断") app.Interrupt();
                var shown = mode == "错图" ? mismatch : mode == "共用图案" ? common : icon;
                seen = null;
                a = read(shown);
                Quiet(a,layout,tag + " 下一轮第1帧");
                if (mode == "共用图案") {
                    // 共用图案不能唯一恢复牌名，持续读取也不得给出无依据的建议。
                    for (int i=0; i<3; i++) {
                        a = read(common);
                        Quiet(a,layout,tag + " 共用图案第" + (i+2) + "帧");
                    }
                    Check(seen == null || !seen.FirstPickObserved, tag + " 共用图案不得记首选");
                    continue;
                }

                if (mode == "边界") time += 650;       // 第二个图标 t=1700，与首图恰好相隔 750ms。
                if (mode == "断帧超时") time += 651;   // 第二个图标 t=1251，与首图相隔 751ms。
                if (mode == "首图后中断") app.Interrupt();
                if (mode == "次图变化") shown = mismatch;
                a = read(shown);
                if (positive) {
                    Check(a.Tips.Length == next.Length && layout.Strips.Length == next.Length,
                        tag + " 下一轮第2帧未展示");
                } else {
                    if (a.Tips.Length == 0) {
                        Quiet(a,layout,tag + " 独立读数待确认");
                        a = read(shown);
                    }
                    Check(a.Tips.Length == next.Length && layout.Strips.Length == next.Length,
                        tag + " 未恢复下一轮建议");
                }

                string[] expected = shown == mismatch ? new[]{wrongName} : new[]{row[1]};
                Check(seen != null, tag + " 未记录快照");
                Check(seen.FirstPickObserved == positive, tag + " 首选观测错误");
                Check(seen.Chosen != null && seen.Chosen.SequenceEqual(expected), tag + " 已选牌名错误");
                var tip = a.Tips.FirstOrDefault(t => t.Title == target);
                Check(tip != null && (tip.Reason.Contains(bonus) == positive), tag + " 第二选补偿错误");
            }
        }

        public static void Run() {
            var ids = GameData.Augments.Values.Select(a => a.SmallIcon).Distinct()
                .Select((key,i) => new {key,id=i+1}).ToDictionary(x => x.key,x => x.id);
            var grid = new OwnedGrid(k => GridChecks.Tile(k == "" ? 0 : ids[k],60,false),
                (tier,chosen) => GridChecks.Tile(chosen ? 601 : 602,60,false));
            string aidKey = GameData.Augments["急救用具"].SmallIcon;
            string wrongKey = GameData.Augments["火上浇油"].SmallIcon;
            string sharedKey = GameData.Augments["大法师"].SmallIcon;
            Check(GameData.Augments.Values.Count(a => a.SmallIcon == aidKey) == 1, "急救用具必须附全目录唯一图案");
            Check(GameData.Augments.Values.Count(a => a.SmallIcon == wrongKey) == 1, "错图必须附全目录唯一图案");
            Check(sharedKey != aidKey && GameData.Augments.Values.Count(a => a.SmallIcon == sharedKey) > 1,
                "共用图案必须确由多张卡共用");
            int aid = ids[aidKey], wrong = ids[wrongKey], shared = ids[sharedKey];
            Timing(grid,aid,wrong,shared,"芮尔","吞噬灵魂","300生命",3);
            Timing(grid,aid,wrong,shared,"拉克丝","超凡邪恶","40法强",4);
            Console.WriteLine("短标记两帧：三栏、四栏正常与双 750ms 边界、十一类反例，下一轮首帧静默且第2帧补偿通过");
        }
    }
}
