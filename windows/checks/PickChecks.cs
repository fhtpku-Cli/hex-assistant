using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class PickChecks {
        enum Case { First, Last, Hover, NoOthers, Partial, Wrong, Single, Closed, Gap, NewGame, Changed, Double, Switched, Expired, NoMark, SameTime, Direct, Long }

        static Bitmap Draw(string[] names, int icon, int selected, Case test, bool shop) {
            int n = names == null ? 0 : names.Length;
            var canvas = n == 0 ? new Bitmap(1920,1080) : SeparateChecks.Draw(1920,1080,n,1,"缺名单",names);
            using (var g = Graphics.FromImage(canvas))
            using (var panel = GridChecks.Panel(60,icon)) {
                if (n == 0) g.Clear(Color.SlateGray);
                if (shop) using (var store = RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
                    g.DrawImageUnscaled(store,600,100);
                g.DrawImageUnscaled(panel,20,900);
                // 按自绘卡框的原始坐标放置状态图，不依赖识别器返回的位置。
                for (int i=0; selected>=0 && i<n; i++) {
                    int x = 960 + (2*i-n+1)*198 - 182 + 46, y = 108 + 58;
                    if (test == Case.NoMark) continue;
                    if (test == Case.Hover) {
                        if (i == selected) g.FillEllipse(Brushes.Gold,x,y,60,60);
                        continue;
                    }
                    if (test == Case.NoOthers && i != selected || test == Case.Partial && i == 1) continue;
                    using (var tile = GridChecks.Tile(i == selected || (test == Case.Double && i == n-1) ? 601 : 602,60,false))
                        g.DrawImageUnscaled(tile,x,y);
                }
            }
            return canvas;
        }

        static void Replay(OwnedGrid grid, int icon, int n, Case test) {
            var app = new Analysis(grid);
            string json = AnalysisChecks.Sample("芮尔"), session = "pick";
            string[] names = n == 3 ? new[]{"吵闹鬼","急救用具","防护面纱"}
                                    : new[]{"吵闹鬼","急救用具","海洋龙魂","防护面纱"};
            int selected = test == Case.Last ? n-1 : test == Case.Wrong ? 1 : 0;
            bool valid = test == Case.First || test == Case.Last || test == Case.Direct || test == Case.Long;
            long time = 0;
            Action<Bitmap,int,string> step = (canvas,expected,chosen) => {
                var input = app.Scan(json,session,canvas);
                Placement placement;
                string[] recorded = null;
                var advice = app.Commit(input,time+=100,1,out placement,sharedPool: state => {
                    recorded = state.Chosen;
                    return null;
                });
                string tag = "选中确认 " + n + "栏 " + test + " t=" + time;
                if (advice.Tips.Length != expected || placement.Strips.Length != expected ||
                    !String.IsNullOrEmpty(advice.Refresh) || (expected == 0 && !placement.Summary.IsEmpty))
                    throw new InvalidOperationException(tag + " 预期=" + expected + " 实际=" + advice.Tips.Length);
                if (expected == 1 && input.Panel.Phase != Phase.Shop)
                    throw new InvalidOperationException(tag + " 未识别商店");
                if (chosen == null && expected == n && !advice.Tips.Select(t=>t.Title).SequenceEqual(names))
                    throw new InvalidOperationException(tag + " 初始卡名错误");
                if (chosen != null && (recorded == null || !recorded.SequenceEqual(new[]{chosen})))
                    throw new InvalidOperationException(tag + " 同图标应选中 " + chosen);
            };
            using (var cards = Draw(names,0,-1,test,false)) {
                step(cards,0,null); step(cards,n,null);
            }
            if (test == Case.Changed) names[1]="循环往复";
            using (var marked = Draw(names,icon,selected,test,false))
            using (var quiet = Draw(null,icon,-1,test,false)) {
                step(marked,0,null);
                if (test == Case.Closed) step(quiet,0,null);
                if (test == Case.Gap) time += 2100;
                if (test == Case.NewGame) session = "next";
                if (test == Case.Expired) time += 651;
                if (test == Case.SameTime) time -= 100;
                if (test == Case.Switched) {
                    using (var different=Draw(names,icon,n-1,test,false)) step(different,0,null);
                } else if (test != Case.Single) step(marked,0,null);
                if (test == Case.Long) for (int i=0;i<9;i++) step(marked,0,null);
                if (test != Case.Direct) step(quiet,0,null);
            }
            using (var shop = Draw(null,icon,-1,test,true)) {
                step(shop,0,null); step(shop,valid ? 1 : 0,null);
            }
            if (!valid) return;
            // 商店贴条不暴露已选名，下一轮通过候选池回调核对真正参与推荐的名单。
            using (var next = Draw(new[]{"火上浇油","循环往复","坦克引擎"},icon,-1,test,false)) {
                step(next,0,null); step(next,3,names[selected]);
            }
        }

        // 先选同图卡，再选独享图案的卡。禁止用换序、缺图或数量单独维持已选名字。
        static void TwoRounds(OwnedGrid grid, int shared, int unique, string fault) {
            var app = new Analysis(grid);
            long time=0;
            var first = new[]{"吵闹鬼","急救用具","防护面纱"};
            var second = new[]{"吞噬灵魂","循环往复","坦克引擎"};
            var last = new[]{"火上浇油","超强大脑","急速之追求"};
            var json=AnalysisChecks.Sample("芮尔");
            Action<string[],int,int[],int> pair = (row,slot,icons,expect) => {
                using (var canvas=Draw(row,0,slot,Case.First,false)) {
                    using (var g=Graphics.FromImage(canvas)) {
                        if (icons==null) {
                            g.FillRectangle(Brushes.SlateGray,20,900,228,159);
                            using (var badge=RegionReaderChecks.Draw(640,120,32,false,"已选数量2"))
                                g.DrawImageUnscaled(badge,20,900);
                        } else using (var panel=GridChecks.Panel(60,icons)) g.DrawImageUnscaled(panel,20,900);
                    }
                    for (int k=0;k<2;k++) {
                        var input=app.Scan(json,"连续选牌",canvas);
                        if (icons==null && (input==null || input.Count!=2 || input.History!=null))
                            throw new Exception("未识别独立数量");
                        string[] observed=null;
                        Placement layout;
                        var advice=app.Commit(input,time+=100,1,out layout,sharedPool:s=>{observed=s.Chosen;return null;});
                        if (advice.Tips.Length!=expect*k || layout.Strips.Length!=expect*k)
                            throw new Exception(fault+" 续选帧 "+time+" 实际条数 "+advice.Tips.Length);
                        if (expect*k>0 && row==last && (observed==null || !observed.SequenceEqual(new[]{first[0],second[0]})))
                            throw new Exception("第二次选牌后丢失已选名字或顺序");
                    }
                }
            };
            pair(first,-1,new int[0],3);
            pair(first,0,new[]{shared},0);
            pair(second,-1,new[]{shared},3);
            var ids=new[]{shared,unique};
            pair(second,0,fault=="换序" ? new[]{unique,shared} : ids,0);
            if (fault=="断流") app.Interrupt();
            if (fault=="仅数量") pair(last,-1,null,0);
            pair(last,-1,ids,fault=="正常" ? 3 : 0);
        }

        internal static int SharedNames() {
            var groups = GameData.Augments.Values.GroupBy(a=>a.SmallIcon).ToArray();
            var ids = groups.Select((g,i)=>new {g.Key,id=i+1}).ToDictionary(x=>x.Key,x=>x.id);
            var grid = new OwnedGrid(k=>GridChecks.Tile(k=="" ? 0 : ids[k],60,false),
                (tier,chosen)=>GridChecks.Tile(chosen ? 601 : 602,60,false));
            var json=AnalysisChecks.Sample("芮尔");
            int total=0, exact=0, wrong=0, silent=0;
            foreach (var group in groups.Where(g=>g.Count()>1)) foreach (var card in group) {
                var app=new Analysis(grid);
                long time=0;
                string[] chosen=null;
                Action<Bitmap> pair=canvas=>{
                    for(int i=0;i<2;i++) {
                        var obs=app.Scan(json,"图标消歧",canvas);
                        Placement layout;
                        app.Commit(obs,time+=100,1,out layout,sharedPool:s=>{chosen=s.Chosen;return null;});
                    }
                };
                string peer=group.First(a=>a.Name!=card.Name).Name;
                string[] words={card.Name,"吞噬灵魂",peer};
                using(var initial=Draw(words,0,-1,Case.First,false)) pair(initial);
                using(var selected=Draw(words,ids[group.Key],0,Case.First,false)) pair(selected);
                chosen=null;
                using(var next=Draw(new[]{"火上浇油","循环往复","坦克引擎"},ids[group.Key],-1,Case.First,false)) pair(next);
                total++;
                if (chosen==null) { silent++; Console.WriteLine("未确认 "+card.Name); }
                else if (!chosen.SequenceEqual(new[]{card.Name})) { wrong++; Console.WriteLine("误判 "+card.Name); }
                else exact++;
            }
            Console.WriteLine("共用图标选择 共{0} 正确{1} 误认{2} 未确认{3}",total,exact,wrong,silent);
            return total>0 && wrong+silent==0 ? 0 : 1;
        }

        internal static void Run() {
            var ids = GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct()
                .Select((key,i)=>new { key, id=i+1 }).ToDictionary(x=>x.key,x=>x.id);
            var grid = new OwnedGrid(k=>GridChecks.Tile(k=="" ? 0 : ids[k],60,false),
                (tier,chosen)=>GridChecks.Tile(chosen ? 601 : 602,60,false));
            int icon = ids[GameData.Augments["吵闹鬼"].SmallIcon];
            if (icon != ids[GameData.Augments["防护面纱"].SmallIcon])
                throw new InvalidOperationException("测试需要两张共用图标的卡");
            foreach (string fault in new[]{"正常","换序","断流","仅数量"})
                TwoRounds(grid,icon,ids[GameData.Augments["吞噬灵魂"].SmallIcon],fault);
            Console.WriteLine("连续两轮选择，含换序、断流、仅数量 4 组");
            int count = 0;
            foreach (int n in new[]{3,4}) foreach (Case test in Enum.GetValues(typeof(Case))) {
                Replay(grid,icon,n,test);
                count++;
            }
            Console.WriteLine("自绘选中确认：三四栏共 {0} 组，含同图异名和中断反例",count);
        }
    }
}
