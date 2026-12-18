using System;
using System.Linq;

namespace HexAssistant {
    public static class AdviceChecks {
        const string Soul = "吞噬灵魂", Fire = "火上浇油", Cycle = "循环往复", Body = "星界躯体";
        const string Dawn = "黎明使者的坚决", Engine = "坦克引擎", Stone = "不动如山", Bread = "面包和黄油";

        static Snapshot Board(string[] names, params string[] picks) {
            var player = new Player { Champion = "芮尔", Level = 9, Items = new[] { 3084, 1031 }, ExpectedPicks = picks.Length };
            var frame = new Frame { Phase = Phase.Cards, Names = names, Remaining = 2, Tier = "金色" };
            return new Snapshot { Phase = frame.Phase, Current = frame, Player = player, Ready = true, Chosen = picks };
        }

        static void Require(bool ok, string detail) {
            if (!ok) throw new InvalidOperationException("推荐检查失败：" + detail);
        }

        public static int Run() {
            int count = 0;
            Func<Snapshot, Advice> test = s => {
                var result = Advisor.Evaluate(s);
                count++;
                Require(result.Refresh.Length <= 26 && !result.Refresh.Contains("%") && !result.Refresh.Contains("％"), "刷新文案");
                if (result.Tips.Length == 3) {
                    Require(result.Tips.Select(t => t.Title).SequenceEqual(s.Current.Names), "按槽位输出");
                    Require(result.Tips.All(t => t.Reason.Length > 0 && t.Reason.Length <= 16 && !t.Reason.Contains("%")), "短理由");
                    var labels = result.Tips.Where(t => t.Highlight).Select(t => t.Label).ToArray();
                    Require(labels.SequenceEqual(new[] { "推荐" }) || (labels.Length == 2 && labels.Contains("上限") && labels.Contains("稳健")), "高亮");
                } else if (result.Tips.Length == 1) {
                    var t = result.Tips[0];
                    Require(s.Phase == Phase.Shop && t.Label == "下一件成装" && t.Reason.Length > 0 && t.Reason.Length <= 21 && result.Refresh == "", "商店单条");
                } else Require(result.Tips.Length == 0 && result.Refresh == "", "静默");
                return result;
            };

            var first = Board(new[] { Soul, Fire, Cycle });
            first.Player.Level = 3;
            first.Player.Items = new[] { 1028 };
            var a = test(first);
            Require(a.Tips[0].Highlight && a.Tips[1].Label == "可刷新" && a.Refresh.Contains(Fire), "有余量可换弱项");
            first.Current.Remaining = 1;
            Require(test(first).Tips[1].Label == "备选", "仅剩一次时保留");
            first.Current.Remaining = 0;
            Require(test(first).Refresh.Contains("用完"), "无机会");
            first.Current.Remaining = -1;
            Require(test(first).Refresh == "", "未知次数不猜测");
            first.Player.Level = 16;
            Require(test(first).Tips[2].Highlight, "后期控制优先于慢叠血");
            first.Player.Items = new[] { 3084 };
            first.Current.Remaining = 1;
            Require(test(first).Tips[1].Label == "可刷新", "最后一次有明显提升才换");
            first.Current.Tier = "银色";
            Require(test(first).Tips.Length == 0, "未知品质");

            var names = new[] { Dawn, Stone, Bread };
            var second = Board(names, Soul);
            Require(test(second).Tips[2].Label == "推荐", "有叠血联动优先Q");
            Require(test(Board(names, Body)).Tips[1].Label == "推荐", "换已选后优先双抗");
            second.Player.Items = new[] { 1031 };
            Require(test(second).Tips[1].Label == "推荐", "去掉心之钢后先补双抗");
            var dual = Board(new[] { Dawn, Stone, Engine }, Soul);
            a = test(dual);
            Require(a.Tips[1].Label == "稳健" && a.Tips[2].Label == "上限" && a.Tips[2].Reason.Contains("掉层"), "叠血与双抗分歧");
            dual.Player.Items = new[] { 3084, 6665 };
            Require(test(dual).Tips[2].Label == "推荐", "已补双抗后单推");
            dual.Current.Names[1] = Soul;
            Require(test(dual).Tips.Length == 0, "候选与已选冲突");
            dual.Current.Names[1] = "未知";
            Require(test(dual).Tips.Length == 0, "未知候选");
            dual.Current.Names[1] = Dawn;
            Require(test(dual).Tips.Length == 0, "候选重复");

            var shop = Board(new string[0], Soul, Bread);
            shop.Phase = shop.Current.Phase = Phase.Shop;
            Require(test(shop).Tips.Single().Title == "千变者贾修", "叠血后补双抗");
            shop.Player.Items = new[] { 3084, 6665 };
            Require(test(shop).Tips.Single().Title == "无终恨意", "买后更新");
            shop.Ready = false;
            Require(test(shop).Tips.Length == 0, "商店未确认");
            shop.Ready = true;
            shop.Phase = shop.Current.Phase = Phase.Quiet;
            Require(test(shop).Tips.Length == 0, "关店即隐藏");
            shop.Phase = shop.Current.Phase = Phase.Shop;
            shop.Player.Champion = "未知";
            Require(test(shop).Tips.Length == 0, "未适配英雄");

            // 每组三选一轮换一个槽，检查推荐不受卡片位置影响。
            var pool = new[] { Soul, Fire, Cycle, Body, Dawn, Engine, Stone, Bread };
            for (int i = 0; i < pool.Length; ++i)
                for (int j = i + 1; j < pool.Length; ++j)
                    for (int k = j + 1; k < pool.Length; ++k) {
                        var original = test(Board(new[] { pool[i], pool[j], pool[k] }));
                        var rotated = test(Board(new[] { pool[k], pool[i], pool[j] }));
                        Require(original.Tips.Length == 3 && rotated.Tips.Length == 3 &&
                            original.Refresh == rotated.Refresh && original.Tips.All(t =>
                                rotated.Tips.Any(r => r.Title == t.Title && r.Label == t.Label && r.Reason == t.Reason)), "槽位变动");
                    }

            var items = new[] { 6665, 3068, 3110, 3083, 3065, 6665, 2502, 6665 };
            var titles = new[] { "千变者贾修", "日炎圣盾", "冰霜之心", "狂徒铠甲", "振奋盔甲", "千变者贾修", "无终恨意", "千变者贾修" };
            for (int i = 0; i < pool.Length; ++i) {
                var single = Board(new string[0], pool[i]);
                single.Phase = single.Current.Phase = Phase.Shop;
                single.Player.Items = new int[0];
                Require(test(single).Tips.Single().Title == titles[i], "单卡出装 " + pool[i]);
                single.Player.Items = new[] { items[i] };
                Require(test(single).Tips.Single().Title != titles[i], "不重复已买装备 " + titles[i]);
            }
            return count;
        }
    }
}
