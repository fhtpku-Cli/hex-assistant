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
            var engine = new Analysis();
            string json = AnalysisChecks.Sample(hero);
            long time = 0;
            Placement layout = null;
            bool hasPool = true;
            Func<Bitmap,Bitmap,Advice> read = (cards,owned) => engine.Read(json,"test",time+=100,
                new Size(1920,1080),1,cards,new Point(250,100),owned,null,out layout,
                s=>hasPool ? new string[][] {null,null,new[]{target}} : null);
            Func<Bitmap,Bitmap,Advice> pair = (cards,owned) => {
                Check(read(cards,owned).Tips.Length==0 && layout.Strips.Length==0 && layout.Summary.IsEmpty,
                    hero+" 变化首帧残留");
                var advice = read(cards,owned);
                Check(advice.Tips.Length==3 && layout.Strips.Length==3,hero+" 候选未确认 "+time);
                return advice;
            };
            const string row = "循环往复|火上浇油|神射法师";
            const string three = "刷新0次|刷新0次|刷新3次";
            const string two = "刷新0次|刷新0次|刷新2次";
            using (var empty = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","家园卫士"))
            using (var missing = RegionReaderChecks.Draw(640,210,32,false,"已选强化2","家园卫士"))
            using (var next = RegionReaderChecks.Draw(640,210,32,false,"已选强化2","家园卫士|火上浇油"))
            using (var first = RegionReaderChecks.Draw(960,380,32,false,"选择强化","家园卫士|大力|急救用具",three,""))
            using (var pool = RegionReaderChecks.Draw(960,380,32,false,"选择强化",row,three,""))
            using (var fewer = RegionReaderChecks.Draw(960,380,32,false,"选择强化",row,two,""))
            using (var show = RegionReaderChecks.Draw(960,380,32,false,"选择强化","循环往复|火上浇油|"+target,two,""))
            using (var later = RegionReaderChecks.Draw(960,380,32,false,"选择强化","循环往复|神射法师|"+target,two,"")) {
                pair(first,empty);
                Check(pair(pool,one).Refresh.Contains("右栏刷新找"+target) && !layout.Summary.IsEmpty, hero+" 应追 "+target);
                hasPool = false;
                var without = read(pool,one);
                Check(without.Tips.Length==3 && without.Refresh=="" && layout.Summary.IsEmpty,hero+" 沿用旧池");
                hasPool = true;
                Check(read(pool,missing).Tips.Length==0 && layout.Strips.Length==0,hero+" 残缺名单");
                Check(pair(pool,one).Refresh.Contains(target),hero+" 重新确认后应恢复");
                var card = pair(show,one).Tips[2];
                Check(card.Highlight && card.Reason.Contains(amount),hero+" 目标出现后漏掉补偿");
                engine.Reset();
                pair(first,empty);
                Check(pair(fewer,one).Refresh=="暂不刷新",hero+" 忽略剩余次数");
                var third = pair(later,next).Tips[2];
                Check(!third.Reason.Contains(amount),hero+" 已有两项仍显示第二项收益");
            }
        }

        static void Replacement() {
            var ids=GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct()
                .Select((key,i)=>new {key,id=i+1}).ToDictionary(x=>x.key,x=>x.id);
            var grid=new OwnedGrid(k=>GridChecks.Tile(k=="" ? 0 : ids[k],60,false),
                (tier,chosen)=>GridChecks.Tile(chosen ? 601 : 602,60,false));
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
            Replacement();
            Panels("芮尔","吞噬灵魂","300生命");
            Panels("拉克丝","超凡邪恶","40法强");
            Console.WriteLine("第二项入场收益：两名英雄32帧及盒子与重连10帧，刷新、当前收益和跨轮撤回通过");
        }
    }
}
