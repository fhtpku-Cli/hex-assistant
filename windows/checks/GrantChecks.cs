using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class GrantChecks {
        const string Gold = "吞噬灵魂", Silver = "急救用具", Prism = "珠光护手";

        static void Replay(OwnedGrid grid, Func<string,int> icon, string[] row, int marks, params string[] rewards) {
            var app = new Analysis(grid);
            Snapshot actual = null;
            app.CardsConfirmed += s => { actual = s; };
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
                        actual = null;
                        Placement layout;
                        var advice = app.Commit(input,time,1,out layout);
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

        // 即使只来得及读到一帧候选，也不能把第一份随机奖励当作完整结果。
        static void MissedSelection() {
            int cases=0;
            foreach (string route in new[]{"单区","双区","跟踪","图标"})
            foreach (int frames in new[]{1,2}) foreach (int initial in new[]{0,1}) {
                var tracker=new RoundTracker();
                var p=new Player { Champion="芮尔", Session="漏动画", ExpectedPicks=-1 };
                var held=new Frame { Phase=Phase.Chosen };
                var cards=new Frame { Phase=Phase.Cards, Names=new[]{"质变：混沌",Gold,Prism},
                    Anchors=new[]{new Rectangle(0,0,8,8),new Rectangle(10,0,8,8),new Rectangle(20,0,8,8)} };
                var shop=new Frame { Phase=Phase.Shop, Anchors=new[]{new Rectangle(0,0,60,60)} };
                long t=0;
                Func<Frame,Snapshot> read=f=>{
                    int n=held.Names.Length;
                    t+=100;
                    switch (route) {
                        case "单区": return tracker.Step(f,p,n,t);
                        case "双区": return tracker.Observe(f,held,p,n,t);
                        case "跟踪": return tracker.Follow(f,held,p,n,t);
                        default: return tracker.FollowIcons(f,held,p,n,t);
                    }
                };
                string tag=route+" 候选帧="+frames+" 旧项="+initial;
                Action<bool> verify=expected=>{
                    if (route=="单区") { read(held); read(held); }
                    read(shop); var state=read(shop);
                    if (state.Ready!=expected || (expected && !state.Chosen.SequenceEqual(held.Names)))
                        throw new Exception(tag+" 名单="+String.Join("、",held.Names)+" 就绪="+state.Ready);
                };
                var old=new[]{"灵巧"}.Take(initial).ToArray();
                held.Names=old;
                for (int i=0;i<frames;i++) read(cards);
                // 刷掉混沌的画面只出现一帧，不足以判定已经安全换排。
                cards.Names[0]="全能龙魂"; read(cards);
                tracker.Interrupt();
                held.Names=old.Concat(new[]{Gold}).ToArray(); verify(false);
                held.Names=old.Concat(new[]{Gold,Silver}).ToArray(); verify(true);
                // 下一局稳定刷新掉混沌后允许按普通选择恢复。
                p.Session="刷新"; held.Names=new string[0];
                cards.Names[0]="质变：混沌"; read(cards); read(cards);
                cards.Names[0]="全能龙魂"; read(cards); read(cards);
                held.Names=new[]{Gold}; verify(true);
                // 瞬间多读一个旧图标不是数量下限，后续两帧可更正。
                p.Session="一次误读"; cards.Names[0]="质变：混沌";
                held.Names=new[]{"灵巧"}; read(cards);
                held.Names=new string[0];
                if (read(cards).Ready || !read(cards).Ready) throw new Exception(tag+" 明确零选未恢复");
                held.Names=new[]{Gold}; verify(false);
                held.Names=new[]{Gold,Silver}; verify(true);
                cases++;
            }
            Console.WriteLine("漏动画与普通刷新恢复："+cases+" 组");
        }

        internal static void Run() {
            MissedSelection();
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
