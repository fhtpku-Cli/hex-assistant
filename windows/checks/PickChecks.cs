using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class PickChecks {
        internal enum Case { First, Last, Hover, NoOthers, Partial, Wrong, Single, Closed, Gap, NewGame, Changed, Double, Switched, Expired, NoMark, SameTime, Direct, Long }

        internal static Bitmap Draw(string[] names, int icon, int selected, Case test, bool shop) {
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
            string[] recorded=null;
            app.CardsConfirmed += state=>{recorded=state.Chosen;};
            string json = AnalysisChecks.Sample("芮尔"), session = "pick";
            string[] names = n == 3 ? new[]{"吵闹鬼","急救用具","防护面纱"}
                                    : new[]{"吵闹鬼","急救用具","海洋龙魂","防护面纱"};
            int selected = test == Case.Last ? n-1 : test == Case.Wrong ? 1 : 0;
            bool valid = test == Case.First || test == Case.Last || test == Case.Direct || test == Case.Long;
            long time = 0;
            Action<Bitmap,int,string> step = (canvas,expected,chosen) => {
                var input = app.Scan(json,session,canvas);
                Placement placement;
                recorded=null;
                var advice = app.Commit(input,time+=100,1,out placement);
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
            string[] observed=null;
            app.CardsConfirmed += s=>{observed=s.Chosen;};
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
                        observed=null;
                        Placement layout;
                        var advice=app.Commit(input,time+=100,1,out layout);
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

        // 从自绘卡片、选中态和完整图标格开始，核对下一轮真正交给推荐层的名单。
        static void Conversion(OwnedGrid grid, Func<string,int> icon, int width) {
            var app = new Analysis(grid);
            Snapshot actual=null;
            app.CardsConfirmed += s=>{actual=s;};
            var json = AnalysisChecks.Sample("芮尔");
            var row = new[]{"全能龙魂","潘朵拉的盒子","巨像的勇气","大地苏醒"}.Take(width).ToArray();
            var next = new[]{"火上浇油","循环往复","坦克引擎"};
            var old = new[]{"灵巧","吞噬灵魂"};
            var fresh = new[]{"珠光护手","残忍"};
            long time = 0;
            Action<string[],int,string[],int,string> pair = (cards,slot,held,expected,tag) => {
                using (var canvas = Draw(cards,0,slot,Case.First,cards==null)) {
                    using (var g=Graphics.FromImage(canvas))
                    using (var panel=GridChecks.Panel(60,held.Select(icon).ToArray())) g.DrawImageUnscaled(panel,20,900);
                    for (int k=0;k<2;k++) {
                        var obs = app.Scan(json,"转换",canvas);
                        if (obs==null || obs.Pick!=slot || obs.Count!=held.Length ||
                            (cards!=null && !obs.Panel.Names.SequenceEqual(cards))) throw new Exception(tag+" 自绘输入不完整");
                        Placement layout;
                        actual=null;
                        var advice=app.Commit(obs,time+=100,1,out layout);
                        if (advice.Tips.Length!=k*expected || layout.Strips.Length!=k*expected ||
                            (expected==0 && actual!=null)) throw new Exception(tag+" t="+time+" 实际建议="+advice.Tips.Length);
                        if (k==1 && expected==3 && cards==next && (actual==null || !actual.Chosen.SequenceEqual(held) ||
                            !row.Concat(old).All(actual.Current.Seen.Contains))) throw new Exception(tag+" 未正确保留名单或已见候选");
                    }
                }
            };
            pair(row,-1,old,width,"替换前");
            pair(row,1,old,0,"动画");
            if (width==4) {
                pair(row,1,fresh,0,"动画未结束");
                app.Interrupt();
                pair(null,-1,old,0,"旧名单不能恢复商店");
                pair(null,-1,new[]{"珠光护手"},0,"数量不能倒退");
                pair(null,-1,new[]{"急救用具","残忍"},0,"混合品质");
                pair(null,-1,new[]{"珠光护手","潘朵拉的盒子"},0,"不能把盒子本身算作结果");
                pair(null,-1,new[]{"珠光护手","吵闹鬼"},0,"图案歧义");
            }
            pair(next,-1,fresh,3,"转换后的新名单");
            pair(null,-1,fresh,1,"新名单开店");
            pair(next,-1,old,0,"不可换回旧名单");
            pair(next,-1,fresh.Concat(new[]{"急救用具"}).ToArray(),3,"转换后正常追加");
        }

        static void ConversionTiming(OwnedGrid grid, Func<string,int> icon) {
            var app = new Analysis(grid);
            var json = AnalysisChecks.Sample("芮尔");
            var row = new[]{"全能龙魂","潘朵拉的盒子","巨像的勇气"};
            var next = new[]{"火上浇油","循环往复","坦克引擎"};
            Func<string[],int,string,Analysis.Observation> sample = (cards,slot,held) => {
                using (var canvas=Draw(cards,icon(held),slot,Case.First,false)) {
                    var obs=app.Scan(json,"时序",canvas);
                    if (obs==null || obs.Pick!=slot || obs.History==null || obs.History.Names.Single()!=held)
                        throw new Exception("时序样本未读全");
                    return obs;
                }
            };
            var first=sample(row,-1,"灵巧");
            var mark=sample(row,1,"灵巧");
            var fresh=sample(next,-1,"残忍");
            var other=sample(next,-1,"珠光护手");
            var offset=sample(next,-1,"残忍");
            offset.Owned.Offset(10,0);
            var moved=sample(new[]{row[1],row[0],row[2]},0,"灵巧");
            long time=0;
            Action<Analysis.Observation,int> step=(input,count)=>{
                Placement p;
                var result=app.Commit(input,time+=100,1,out p);
                if (result.Tips.Length!=count || p.Strips.Length!=count)
                    throw new Exception("转换时序 t="+time+" 预期="+count+" 实际="+result.Tips.Length);
            };
            foreach (string fault in new[]{"未选","单帧","换位","过期","倒序","中断","不同结果","新名单过期","图标区移动","正常"}) {
                app.Reset();
                step(first,0); step(first,3);
                if (fault!="未选") step(mark,0);
                if (fault=="过期") time+=651;
                if (fault=="倒序") time-=100;
                if (fault=="中断") app.Interrupt();
                if (fault!="单帧" && fault!="未选") step(fault=="换位" ? moved : mark,0);
                step(fresh,0);
                if (fault=="新名单过期") time+=651;
                step(fault=="不同结果" ? other : fault=="图标区移动" ? offset : fresh,fault=="正常" ? 3 : 0);
                if (fault=="图标区移动") step(offset,3);
                if (fault=="不同结果") step(other,3);
                if (fault=="新名单过期") step(fresh,3);
            }
            // 用同一资源组的两个名字制造选中态和独立记录的冲突。两次确认的数量不能跟着名字一起丢失。
            app.Reset();
            var second=new[]{"吵闹鬼","急救用具","防护面纱"};
            var opening=sample(second,-1,"吞噬灵魂");
            var old=sample(next,-1,"吞噬灵魂");
            step(opening,0); step(opening,3);
            using (var canvas=Draw(second,0,2,Case.First,false)) {
                using (var g=Graphics.FromImage(canvas))
                using (var panel=GridChecks.Panel(60,icon("吞噬灵魂"),icon("吵闹鬼")))
                using (var label=RegionReaderChecks.Draw(1450,144,28,false,"已选强化2","吞噬灵魂|吵闹鬼")) {
                    g.DrawImageUnscaled(panel,20,900);
                    g.DrawImageUnscaled(label,320,900);
                }
                var conflict=app.Scan(json,"时序",canvas);
                if (conflict==null || conflict.Count!=2 || conflict.Pick!=2 || conflict.History==null ||
                    conflict.History.Names[1]!="吵闹鬼") throw new Exception("无法读取冲突样本");
                step(conflict,0); step(conflict,0);
                step(old,0); step(old,0);
                conflict.Pick=-1;
                conflict.Panel=old.Panel;
                step(conflict,0); step(conflict,3);
            }
        }

        static void MissingSecondMark(OwnedGrid grid, Func<string,int> icon) {
            string json = AnalysisChecks.Sample("芮尔");
            var first = new[]{"吵闹鬼","急救用具","防护面纱"};
            var next = new[]{"火上浇油","超强大脑","急速之追求"};
            int shared = icon(first[0]), unique = icon("吞噬灵魂");
            int cases=0;
            foreach (var test in new[]{"正常","直接下轮","同图有标记","同图无标记","整套替换","随机奖励","换序",
                "超时","断流","不同局","非候选","只多一帧","新增两项","切换图案","第二帧过期"}) {
                var app = new Analysis(grid);
                string[] observed=null;
                app.CardsConfirmed += s=>{observed=s.Chosen;};
                long time=0;
                string session="连续两轮";
                var second = new[]{"吞噬灵魂","循环往复","防护面纱"};
                if (test=="整套替换") second[1]="潘朵拉的盒子";
                if (test=="随机奖励") second[1]="质变：混沌";
                Action<string[],int,int[],int,int> read = (row,slot,ids,frames,expect) => {
                    using (var image=Draw(row,0,slot,Case.First,row==null)) {
                        using (var g=Graphics.FromImage(image)) using (var panel=GridChecks.Panel(60,ids))
                            g.DrawImageUnscaled(panel,20,900);
                        for (int i=0;i<frames;i++) {
                            var input=app.Scan(json,session,image);
                            if (input==null || input.Count!=ids.Length || input.Pick!=slot)
                                throw new Exception(test+" 证据读取失败 "+time);
                            observed=null;
                            Placement layout;
                            var advice=app.Commit(input,time+=100,1,out layout);
                            if (advice.Tips.Length!=i*expect || layout.Strips.Length!=i*expect)
                                throw new Exception(test+" 第二轮漏动画 "+time+" 实际="+advice.Tips.Length);
                            if (row==next && expect*i>0 && (observed==null || !observed.SequenceEqual(new[]{first[0],
                                test=="同图有标记" ? second[2] : second[0]}))) throw new Exception(test+" 续选名字或顺序不符");
                        }
                    }
                };
                read(first,-1,new int[0],2,3);
                read(first,0,new[]{shared},2,0);
                read(second,-1,new[]{shared},2,3);
                var more=new[]{shared,unique};
                if (test.StartsWith("同图")) more[1]=shared;
                if (test=="同图有标记") read(second,2,more,2,0);
                if (test=="非候选") more[1]=icon("急救用具");
                if (test=="换序") Array.Reverse(more);
                if (test=="新增两项") more=new[]{shared,unique,icon("循环往复")};
                if (test=="断流") app.Interrupt();
                if (test=="超时") time+=651;
                if (test=="不同局") session="另一场";
                if (test=="只多一帧" || test=="切换图案" || test=="第二帧过期") {
                    read(null,-1,more,1,0);
                    if (test=="只多一帧") more=new[]{shared};
                    if (test=="切换图案") more[1]=icon("循环往复");
                    if (test=="第二帧过期") time+=551;
                }
                bool ok = test=="正常" || test=="同图有标记" || test=="直接下轮";
                if (test!="直接下轮") read(null,-1,more,2,ok?1:0);
                read(next,-1,more,2,ok?3:0);
                cases++;
            }
            Console.WriteLine("共用图案后第二轮续选与隔离：{0} 组",cases);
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
                app.CardsConfirmed += s=>{chosen=s.Chosen;};
                Action<Bitmap> pair=canvas=>{
                    for(int i=0;i<2;i++) {
                        var obs=app.Scan(json,"图标消歧",canvas);
                        Placement layout;
                        app.Commit(obs,time+=100,1,out layout);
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
            MissingSecondMark(grid,n=>ids[GameData.Augments[n].SmallIcon]);
            ConversionTiming(grid,n=>ids[GameData.Augments[n].SmallIcon]);
            foreach (int width in new[]{3,4}) Conversion(grid,n=>ids[GameData.Augments[n].SmallIcon],width);
            Console.WriteLine("整套转换，三栏与四栏的下一轮、商店、追加和冲突检查通过");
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
