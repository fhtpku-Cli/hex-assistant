using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class GrantChecks {
        const string Gold = "吞噬灵魂", Silver = "急救用具", Prism = "珠光护手";

        static void Replay(OwnedGrid grid, Func<string,int> icon, string[] row, int marks, params string[] rewards) {
            var app = new Analysis(grid);
            var json = AnalysisChecks.Sample("芮尔");
            var old = new[]{"灵巧","残忍","海洋龙魂"}.Take(row.Length-1).ToArray();
            var next = new[]{"火上浇油","循环往复","坦克引擎"};
            var complete = old.Concat(rewards).ToArray();
            long time = 0;
            Action<string[],int,string[],int,int> frames = (cards,slot,held,count,expected) => {
                using (var canvas = PickChecks.Draw(cards,0,slot,PickChecks.Case.First,cards==null)) {
                    using (var g = Graphics.FromImage(canvas))
                    using (var panel = GridChecks.Panel(60,held.Select(icon).ToArray()))
                        g.DrawImageUnscaled(panel,20,900);
                    for (int i=0;i<count;i++) {
                        time += 100;
                        string tag = row[1]+" t="+time+" 名单="+String.Join("、",held);
                        var input = app.Scan(json,"质变",canvas);
                        if (input==null || input.Pick!=slot || input.Count!=held.Length || input.IconKeys==null ||
                            input.History==null || !input.History.Names.SequenceEqual(held) ||
                            (cards==null ? input.Panel.Phase!=Phase.Shop : !input.Panel.Names.SequenceEqual(cards)))
                            throw new Exception(tag+" 自绘输入未读全");
                        Snapshot actual = null;
                        Placement layout;
                        var advice = app.Commit(input,time,1,out layout,sharedPool:s=>{actual=s;return null;});
                        int want = i==1 ? expected : 0;
                        if (advice.Tips.Length!=want || layout.Strips.Length!=want || !String.IsNullOrEmpty(advice.Refresh) ||
                            (want==0 && (actual!=null || !layout.Summary.IsEmpty)))
                            throw new Exception(tag+" 预期建议="+want+" 实际="+advice.Tips.Length);
                        if (cards==next && want>0 && (actual==null || !actual.Chosen.SequenceEqual(complete) ||
                            !actual.Current.Seen.SequenceEqual(row.Concat(next))))
                            throw new Exception(tag+" 旧名单、实际奖励或两轮已见候选有误");
                    }
                }
            };

            frames(row,-1,old,2,row.Length);
            if (marks>0) frames(row,1,old,marks,0);
            if (marks<0) frames(row,0,complete,2,0);
            Action<string[]> reject = added => frames(null,-1,old.Concat(added).ToArray(),2,0);
            if (rewards.Length==2) {
                reject(new[]{Gold});
                if (marks<2) reject(new[]{Gold});
                if (row.Length==4) {
                    app.Interrupt();
                    reject(new string[0]);
                    reject(new[]{Silver});
                    reject(new[]{row[1],Gold});
                    reject(new[]{Gold,Prism});
                    frames(null,-1,old.Reverse().Concat(rewards).ToArray(),2,0);
                    // 中断前后各一帧完整名单，不能拼成连续两帧。
                    frames(null,-1,complete,1,0);
                    app.Interrupt();
                }
            } else if (marks>0) reject(new[]{rewards[0]==Gold ? Prism : Gold});
            frames(null,-1,complete,2,1);
            frames(next,-1,complete,2,next.Length);
        }

        internal static void Run() {
            var ids = GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct()
                .Select((key,i)=>new { key, id=i+1 }).ToDictionary(x=>x.key,x=>x.id);
            var grid = new OwnedGrid(k=>GridChecks.Tile(k=="" ? 0 : ids[k],60,false),
                (tier,chosen)=>GridChecks.Tile(chosen ? 601 : 602,60,false));
            Func<string,int> icon = name=>ids[GameData.Augments[name].SmallIcon];
            var row = new[]{"全能龙魂","质变：混沌","巨像的勇气","大地苏醒"};
            var three = row.Take(3).ToArray();
            Replay(grid,icon,three,0,Gold,Silver);
            Replay(grid,icon,three,0,three[2]);
            var mixed = new[]{Gold,three[1],three[2]};
            Replay(grid,icon,mixed,0,Gold,Silver);
            Replay(grid,icon,mixed,-1,Gold);
            Replay(grid,icon,three,1,Gold,Silver);
            Replay(grid,icon,row,2,Gold,Silver);
            Replay(grid,icon,three,2,Silver,"家园卫士");
            Replay(grid,icon,three,2,Gold,"虚幻武器");
            Replay(grid,icon,new[]{"家园卫士","质变：黄金阶","大力"},2,Gold);
            Replay(grid,icon,new[]{"超强大脑","质变：棱彩阶","面包和黄油"},2,Prism);
            Console.WriteLine("质变奖励自绘验证通过，含混沌三四栏、满五格、黄金阶与棱彩阶");
        }
    }
}
