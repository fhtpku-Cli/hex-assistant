using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class SecondOfferChecks {
        static void Check(bool ok, string why) {
            if (!ok) throw new Exception("第二项入场收益：" + why);
        }

        // 固定本人状态，只改变已选区、候选和可刷次数。最后一栏的测试池不能沿用到下一帧。
        static void Panels(string hero, string target, string amount) {
            const string chosen = "家园卫士";
            var ids=GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct()
                .Select((key,i)=>new {key,id=i+1}).ToDictionary(x=>x.key,x=>x.id);
            var grid=OpeningStream.References();
            var engine = new Analysis(grid);
            string json = AnalysisChecks.Sample(hero);
            long time = 0;
            Placement layout = null;
            bool hasPool = true;
            Snapshot seen = null;
            engine.CardsConfirmed += s=>{seen=s;};
            Func<Bitmap,Bitmap,Advice> read = (cards,owned) => engine.Read(json,"test",time+=100,
                new Size(1920,1080),1,cards,new Point(250,100),owned,null,out layout,
                s=>{seen=s; return hasPool ? new string[][] {null,null,new[]{target}} : null;});
            Func<Bitmap,Bitmap,Advice> pair = (cards,owned) => {
                Check(read(cards,owned).Tips.Length==0 && layout.Strips.Length==0 && layout.Summary.IsEmpty,
                    hero+" 变化首帧残留");
                var advice = read(cards,owned);
                Check(advice.Tips.Length==3 && layout.Strips.Length==3,hero+" 候选未确认 "+time);
                return advice;
            };
            const string openingRow = "家园卫士|大力|急救用具";
            const string row = "循环往复|火上浇油|神射法师";
            var openingNames=openingRow.Split('|');
            var rowNames=row.Split('|');
            const string three = "刷新0次|刷新0次|刷新3次";
            const string two = "刷新0次|刷新0次|刷新2次";
            using (var empty = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1",chosen))
            using (var missing = RegionReaderChecks.Draw(640,210,32,false,"已选强化2",chosen))
            using (var next = RegionReaderChecks.Draw(640,210,32,false,"已选强化2",chosen+"|火上浇油"))
            using (var first = RegionReaderChecks.Draw(960,380,32,false,"选择强化",openingRow,three,""))
            using (var pool = RegionReaderChecks.Draw(960,380,32,false,"选择强化",row,three,""))
            using (var fewer = RegionReaderChecks.Draw(960,380,32,false,"选择强化",row,two,""))
            using (var show = RegionReaderChecks.Draw(960,380,32,false,"选择强化","循环往复|火上浇油|"+target,two,""))
            using (var later = RegionReaderChecks.Draw(960,380,32,false,"选择强化","循环往复|神射法师|"+target,two,""))
            using (var pending = PickChecks.Draw(openingNames,OpeningStream.AvailableTile,-1,PickChecks.Case.First,false))
            using (var mixed = PickChecks.Draw(openingNames,OpeningStream.AvailableTile,0,PickChecks.Case.First,false))
            using (var picked = PickChecks.Draw(openingNames,ids[GameData.Augments[chosen].SmallIcon],0,PickChecks.Case.First,false))
            using (var opened = PickChecks.Draw(rowNames,ids[GameData.Augments[chosen].SmallIcon],-1,PickChecks.Case.First,false)) {
                using (var icons=GridChecks.Panel(60,ids[GameData.Augments[chosen].SmallIcon],OpeningStream.AvailableTile))
                using (var g=Graphics.FromImage(opened)) g.DrawImageUnscaled(icons,20,900);
                Action positive = () => {
                    engine.Reset();
                    hasPool = true;
                    Func<Bitmap,string[],int,Advice> scan = (cards,names,expected) => {
                        var input=engine.Scan(json,"test",cards);
                        Check(input!=null && input.Panel!=null && input.Panel.Names.SequenceEqual(names),
                            hero+" 自绘候选名单未确认");
                        var advice=engine.Commit(input,time+=100,1,out layout);
                        Check(advice.Tips.Length==expected,hero+" 自绘首排时序错误 "+time);
                        return advice;
                    };
                    seen=null;
                    scan(pending,openingNames,0);
                    scan(pending,openingNames,3);
                    Check(seen!=null && seen.Current!=null && seen.Current.Names.SequenceEqual(openingNames) &&
                        seen.Chosen.Length==0 && !seen.FirstPickObserved,hero+" 空栏首排未确认");
                    scan(mixed,openingNames,0);
                    scan(picked,openingNames,0);
                    scan(picked,openingNames,0);
                    seen=null;
                    scan(opened,rowNames,0);
                    scan(opened,rowNames,3);
                    Check(seen!=null && seen.FirstPickObserved && seen.Chosen.SequenceEqual(new[]{chosen}),
                        hero+" 同槽双帧新增图标未确认首选");
                    engine.Interrupt();
                };
                positive();
                Check(pair(pool,one).Refresh.Contains("右栏刷新找"+target) && !layout.Summary.IsEmpty,
                    hero+" 应追 "+target);
                Check(seen!=null && seen.FirstPickObserved && seen.Chosen.SequenceEqual(new[]{chosen}),
                    hero+" 中断后丢失已确认首选");
                hasPool = false;
                var without = read(pool,one);
                Check(without.Tips.Length==3 && without.Refresh=="" && layout.Summary.IsEmpty,hero+" 沿用旧池");
                hasPool = true;
                Check(read(pool,missing).Tips.Length==0 && layout.Strips.Length==0,hero+" 残缺名单");
                Check(pair(pool,one).Refresh.Contains(target),hero+" 重新确认后应恢复");
                var card = pair(show,one).Tips[2];
                Check(card.Highlight && card.Reason.Contains(amount),hero+" 目标出现后漏掉补偿");
                positive();
                Check(pair(fewer,one).Refresh=="暂不刷新",hero+" 忽略剩余次数");
                var third = pair(later,next).Tips[2];
                Check(!third.Reason.Contains(amount),hero+" 已有两项仍显示第二项收益");

                engine.Reset();
                pair(first,empty);
                var conservative = pair(pool,one);
                Check(seen!=null && seen.Chosen.SequenceEqual(new[]{chosen}) && !seen.FirstPickObserved,
                    hero+" 只有名单也认出了首选");
                Check(conservative.Tips.Length==3 &&
                    conservative.Tips.Select(t=>t.Title).SequenceEqual(rowNames) &&
                    conservative.Tips.All(t=>!String.IsNullOrWhiteSpace(t.Reason)) &&
                    !conservative.Refresh.Contains(target),hero+" 无标记时未正常对比");
                var unearned = pair(show,one).Tips[2];
                Check(!unearned.Reason.Contains(amount),hero+" 无标记仍计算起始属性");
            }
        }

        // 独享图案允许重读牌名。选中标记发生矛盾时，不能再拿旧排认定这是首选。
        static void Timing(OwnedGrid grid, int icon, string hero, string target, string bonus, int width) {
            var row = width == 3 ? new[]{"吵闹鬼","急救用具","防护面纱"} :
                new[]{"吵闹鬼","急救用具","海洋龙魂","防护面纱"};
            var next = new[]{target,"循环往复","坦克引擎"};
            var app = new Analysis(grid);
            Snapshot seen = null;
            app.CardsConfirmed += s=>{seen=s;};
            string json = AnalysisChecks.Sample(hero);
            Func<string[],int,int,Analysis.Observation> scan = (names,held,slot) => {
                using (var canvas = PickChecks.Draw(names,held,slot,PickChecks.Case.First,false)) {
                    var frame = app.Scan(json,"首排",canvas);
                    Check(frame != null && frame.Pick == slot && frame.Count == (held == 0 ? 0 : 1) &&
                        frame.Panel.Names.SequenceEqual(names),hero+" 输入错误");
                    return frame;
                }
            };
            var regular = scan(row,0,-1);
            var marked = scan(row,0,1);
            var picked = scan(row,icon,1);
            var wrong = scan(row,icon,0);
            var later = scan(next,icon,-1);
            foreach (string mode in new[]{"未见标记","延迟","跳帧","边界","迟到","换槽","退回","错图","中断","仅一帧","随机入口","独立边界","独立迟到","标记丢失"}) {
                app.Reset();
                string tag = hero+" "+width+"栏 "+mode;
                long time = 0;
                seen = null;
                Func<Analysis.Observation,Advice> read = input => {
                    Placement layout;
                    return app.Commit(input,time+=100,1,out layout);
                };
                var start = regular; var early = marked; var chosen = picked;
                if (mode == "随机入口") {
                    var mixed = (string[])row.Clone();
                    mixed[0] = "质变：黄金阶";
                    start = scan(mixed,0,-1); early = scan(mixed,0,1); chosen = scan(mixed,icon,1);
                }
                Check(read(start).Tips.Length==0 && read(start).Tips.Length==width,tag+" 首排");
                if (mode == "跳帧" || mode == "标记丢失") app.SkipSelection(1);
                if (mode == "延迟" || mode == "跳帧" || mode == "随机入口")
                    Check(read(early).Tips.Length==0,tag+" 仅标记");
                if (mode == "边界" || mode == "独立边界") time+=650;
                if (mode == "迟到" || mode == "独立迟到") time+=651;
                if (mode == "中断") app.Interrupt();
                if (mode != "未见标记" && mode != "标记丢失" && !mode.StartsWith("独立")) {
                    Check(read(mode=="错图" ? wrong : chosen).Tips.Length==0,tag+" 动画首帧");
                    if (mode != "仅一帧")
                        Check(read(mode=="换槽" ? wrong : mode=="退回" ? early : chosen).Tips.Length==0,tag+" 动画次帧");
                }
                seen = null;
                Check(read(later).Tips.Length == 0,tag+" 过早展示");
                // 单帧选中后第一张无标记画面先用于撤回，其后仍需两次独立读数。
                var advice = read(later);
                if (mode == "仅一帧" || mode == "标记丢失") {
                    Check(advice.Tips.Length==0,tag+" 单帧冒充完整选择");
                    advice = read(later);
                }
                bool ok = mode=="延迟" || mode=="跳帧" || mode=="边界";
                Check(seen!=null && seen.Chosen.SequenceEqual(new[]{row[1]}) && advice.Tips.Length==3,tag+" 未恢复已选");
                Check(seen.FirstPickObserved==ok && advice.Tips[0].Reason.Contains(bonus)==ok,tag+" 首选补偿错误");
            }
        }

        static void WholeWindow() {
            var ids=GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct()
                .Select((key,i)=>new {key,id=i+1}).ToDictionary(x=>x.key,x=>x.id);
            var grid=new OwnedGrid(k=>GridChecks.Tile(k=="" ? 0 : ids[k],60,false),
                (tier,chosen)=>GridChecks.Tile(chosen ? 601 : 602,60,false));
            Timing(grid,ids[GameData.Augments["急救用具"].SmallIcon],"芮尔","吞噬灵魂","300生命",3);
            Timing(grid,ids[GameData.Augments["急救用具"].SmallIcon],"拉克丝","超凡邪恶","40法强",4);
            var app=new Analysis(grid);
            string json=AnalysisChecks.Sample("芮尔");
            long time=0;
            Func<string[],string,int,Advice> pair=(names,held,slot)=>{
                int icon=held==null ? 0 : ids[GameData.Augments[held].SmallIcon];
                using(var canvas=PickChecks.Draw(names,icon,slot,PickChecks.Case.First,false)) {
                    Placement layout;
                    var obs=app.Scan(json,"盒子",canvas);
                    Check(obs!=null && obs.Pick==slot && obs.Count==(held==null ? 0 : 1),"盒子自绘输入不完整");
                    Check(app.Commit(obs,time+=100,1,out layout).Tips.Length==0,"切换后应先撤回");
                    return app.Commit(app.Scan(json,"盒子",canvas),time+=100,1,out layout);
                }
            };
            var row=new[]{"全能龙魂","潘朵拉的盒子","巨像的勇气"};
            var next=new[]{"吞噬灵魂","循环往复","坦克引擎"};
            Check(pair(new[]{"灵巧","大力","急救用具"},null,-1).Tips.Length==3,"初始三张");
            Check(pair(row,"灵巧",-1).Tips.Length==3,"替换前已有一项");
            Check(pair(row,"灵巧",1).Tips.Length==0,"替换动画不可建议");
            var replaced=pair(next,"残忍",-1);
            Check(replaced.Tips.Length==3 && !replaced.Tips[0].Reason.Contains("300"),"一换一后误用第二项收益");
            app.Reset();
            var reconnect=pair(next,"残忍",-1);
            Check(reconnect.Tips.Length==3 && !reconnect.Tips[0].Reason.Contains("300"),"重连后只知数量和名称，不知是否替换过");
        }

        public static void Run() {
            WholeWindow();
            Panels("芮尔","吞噬灵魂","300生命");
            Panels("拉克丝","超凡邪恶","40法强");
            Console.WriteLine("第二项入场收益：两名英雄有无标记对照、盒子与重连10帧、首选时序28组，刷新、当前收益和跨轮撤回通过");
        }
    }
}
