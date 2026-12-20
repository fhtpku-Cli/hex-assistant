using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 待选槽的原生回归。只使用 Analysis.Scan / Commit 的公开结果，
    // 不读取待选标志或其它新增内部状态，避免把实现细节写成预期。
    internal static class PendingSlotChecks {
        const int PendingTile = OpeningStream.AvailableTile;
        static readonly string[] Cards = { "火上浇油", "循环往复", "坦克引擎", "面包和黄油" };
        static readonly string[] Chosen = { "吞噬灵魂", "灵巧", "超强大脑", "急救用具" };

        static void Check(bool pass, string message) {
            if (!pass) throw new InvalidOperationException("待选槽验证失败：" + message);
        }

        // 自绘的三栏或四栏 KIWI 候选卡，配一块 60 像素的原创五格已选面板。
        static Bitmap Scene(int columns, int[] tiles, string[] titles) {
            Bitmap canvas = SeparateChecks.Draw(1920, 1080, columns, 1, "缺名单", titles);
            using (Graphics g = Graphics.FromImage(canvas))
            using (Bitmap panel = GridChecks.Panel(60, tiles))
                g.DrawImageUnscaled(panel, 20, 900);
            return canvas;
        }

        // 与现有商店反例相同的自绘商店与已选面板位置。
        static Bitmap ShopScene(int[] tiles) {
            Bitmap canvas = new Bitmap(1920, 1080);
            using (Graphics g = Graphics.FromImage(canvas))
            using (Bitmap store = RegionReaderChecks.Draw(720, 300, 32, true, "装备商店", "", "出售|购买"))
            using (Bitmap panel = GridChecks.Panel(60, tiles)) {
                g.Clear(Color.SlateGray);
                g.DrawImageUnscaled(store, 600, 100);
                g.DrawImageUnscaled(panel, 20, 900);
            }
            return canvas;
        }

        static int[] ChosenWithPending(Func<string, int> icon, int count) {
            int[] tiles = new int[5];
            for (int i = 0; i < count; i++) tiles[i] = icon(Chosen[i]);
            tiles[count] = PendingTile;
            return tiles;
        }

        static void Confirm(OwnedGrid grid, Bitmap canvas, string[] titles, int picked, string tag) {
            var app = new Analysis(grid);
            string[] owned=null;
            app.CardsConfirmed += s=>{owned=s.Chosen;};
            long time = 0;
            for (int i = 0; i < 2; i++) {
                var seen = app.Scan(AnalysisChecks.Sample("芮尔"), "待选槽", canvas);
                Placement placement;
                owned=null;
                var advice = app.Commit(seen, time += 100, 1, out placement);
                if (i==1) Check(owned!=null && owned.SequenceEqual(Chosen.Take(picked)),tag+" 已选名单");
                int expected = i == 0 ? 0 : titles.Length;
                Check(advice.Tips.Length == expected && placement.Strips.Length == expected,
                    tag + " 第" + (i + 1) + "帧 建议=" + advice.Tips.Length + " 贴条=" + placement.Strips.Length + " 预期=" + expected);
                if (expected > 0)
                    Check(advice.Tips.Select(v => v.Title).SequenceEqual(titles), tag + " 候选顺序");
            }
        }

        // 待选槽的各类非法布局在稳定三帧内都不得得到任何建议或贴条。
        static void Quiet(OwnedGrid grid, Bitmap canvas, string tag) {
            var app = new Analysis(grid);
            long time = 0;
            for (int i = 0; i < 3; i++) {
                var seen = app.Scan(AnalysisChecks.Sample("芮尔"), "待选槽", canvas);
                Placement placement;
                var advice = app.Commit(seen, time += 100, 1, out placement);
                Check(advice.Tips.Length == 0 && placement.Strips.Length == 0,
                    tag + " 第" + (i + 1) + "帧 建议=" + advice.Tips.Length + " 贴条=" + placement.Strips.Length);
            }
        }

        internal static void Run() {
            var groups = GameData.Augments.Values.GroupBy(augment => augment.SmallIcon).ToArray();
            var ids = groups.Select((g, i) => new { g.Key, Id = i + 1 }).ToDictionary(x => x.Key, x => x.Id);
            Func<string, int> icon = name => ids[GameData.Augments[name].SmallIcon];
            foreach (string name in Chosen)
                Check(groups.Any(g => g.Key == GameData.Augments[name].SmallIcon && g.Count() == 1), "已选图案须独占：" + name);
            Check(Chosen.All(name => !Cards.Contains(name)), "已选与候选不得重名");

            var grid = OpeningStream.References();
            var noStates = new OwnedGrid(k => GridChecks.Tile(k == "" ? 0 : ids[k], 60, false),
                available: () => GridChecks.Tile(PendingTile, 60, false));
            var noReference = new OwnedGrid(k => GridChecks.Tile(k == "" ? 0 : ids[k], 60, false));
            string[] three = Cards.Take(3).ToArray();
            string[] four = Cards;
            int positives = 0, negatives = 0;

            // 正例：三栏/四栏候选，已选 0 到 4 个，后接恰好一个待选，其余为空。
            for (int columns = 3; columns <= 4; columns++) {
                string[] titles = columns == 3 ? three : four;
                for (int picked = 0; picked <= 4; picked++)
                    using (var canvas = Scene(columns, ChosenWithPending(icon, picked), titles)) {
                        Confirm(grid, canvas, titles, picked, "正例 " + columns + "栏 已选=" + picked);
                        positives++;
                    }
            }

            int a=icon(Chosen[0]), b=icon(Chosen[1]);
            const int p=PendingTile;
            Action<int,int[],string> reject=(columns,tiles,tag)=>{
                using (var canvas=Scene(columns,tiles,Cards)) Quiet(grid,canvas,tag);
                negatives++;
            };
            reject(3,new[]{p,p},"多个待选");
            reject(4,new[]{a,b,p,p},"两选后多个待选");
            reject(3,new[]{p,a},"待选后有图案");
            reject(4,new[]{a,p,b},"中间待选");
            reject(3,new[]{0,p},"首格空缺");
            reject(4,new[]{a,0,p},"中间空缺");
            reject(3,new[]{999,p},"未知图案后待选");
            reject(4,new[]{a,p,999},"待选后未知图案");
            for (int count=0; count<=1; count++) {
                var tiles=ChosenWithPending(icon,count);
                using (var canvas=ShopScene(tiles)) Quiet(grid,canvas,"商店配待选");
                reject(0,tiles,"无候选配待选");
                using (var canvas=Scene(4-count,tiles,Cards)) Quiet(noReference,canvas,"无待选参考");
                negatives+=2;
            }

            using (var mixed=PickChecks.Draw(four,PendingTile,0,PickChecks.Case.First,false)) {
                Quiet(noStates,mixed,"没有动画参考不能判断是否已经点击");
                Quiet(grid,mixed,"只读到就绪和选中，没有前序候选");
                negatives+=2;
            }
            using (var row=RegionReaderChecks.Draw(960,380,32,false,"选择强化",String.Join("|",three),"刷新2次|刷新1次|刷新0次",""))
            using (var slots=GridChecks.Panel(60,PendingTile))
            using (var scene=SessionChecks.Compose(new Size(1280,720),row,slots)) {
                Quiet(grid,scene,"共用面板没有独立动画区域"); negatives++;
            }

            // 断线中断：先凭一选加待选确认建议，再把已选回退为零选；中断不得抹掉数量下限。
            using (var one = Scene(3, ChosenWithPending(icon, 1), three))
            using (var zero = Scene(3, ChosenWithPending(icon, 0), three)) {
                var app = new Analysis(grid);
                long time = 0;
                for (int i = 0; i < 2; i++) {
                    var seen = app.Scan(AnalysisChecks.Sample("芮尔"), "待选槽", one);
                    Placement placement;
                    var advice = app.Commit(seen, time += 100, 1, out placement);
                    int expected = i == 0 ? 0 : three.Length;
                    Check(advice.Tips.Length == expected && placement.Strips.Length == expected,
                        "断线前 " + (i + 1) + "帧 建议=" + advice.Tips.Length + " 预期=" + expected);
                }
                app.Interrupt();
                for (int i = 0; i < 3; i++) {
                    var seen = app.Scan(AnalysisChecks.Sample("芮尔"), "待选槽", zero);
                    Placement placement;
                    var advice = app.Commit(seen, time += 100, 1, out placement);
                    Check(advice.Tips.Length == 0 && placement.Strips.Length == 0,
                        "断线中断后零选 第" + (i + 1) + "帧 建议=" + advice.Tips.Length + " 贴条=" + placement.Strips.Length);
                }
                negatives++;
            }

            Console.WriteLine("待选槽通过：正例 {0} 组，反例 {1} 组", positives, negatives);
        }
    }
}
