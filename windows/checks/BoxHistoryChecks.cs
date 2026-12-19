using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class BoxHistoryChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new Exception("盒子替换：" + message);
        }

        internal static void Run() {
            const string old = "不动如山";
            var pool = new[]{old,"超强大脑"};
            var tracker = new RoundTracker();
            var player = new Player { Champion="芮尔", Level=9, Session="同局", ExpectedPicks=-1, Items=new[]{3083} };
            var cards = new Frame { Phase=Phase.Cards, Tier="金色", Names=new[]{"火上浇油","循环往复","坦克引擎"},
                Anchors=Enumerable.Range(0,3).Select(i=>new Rectangle(i*110,0,100,80)).ToArray(),
                Remaining=3, CanReroll=new[]{true,false,false} };
            long t=0;
            Func<string[],Snapshot> read = names => tracker.FollowIcons(cards,
                new Frame { Phase=Phase.Chosen, Names=names },player,names.Length,t+=100);
            Func<string[],Snapshot> pair = names => {
                Check(!read(names).Ready,"首帧不应恢复");
                var confirmed=read(names);
                Check(confirmed.Ready && confirmed.Chosen.SequenceEqual(names),"双帧后应只有当前名单");
                return confirmed;
            };
            var before=new[]{old};
            var after=new[]{"残忍"};
            Check(!pair(before).Current.Seen.Contains(old),"重连现持有项不能当成看过的候选");
            tracker.HoldGrant(player,t+=100,RandomGrant.Box);
            foreach (var held in new[]{after,before,new[]{"珠光护手"}}) {
                var pending=read(held);
                Check(!pending.Ready && pending.Chosen.Length==0,"冲突或不同结果不能确认");
            }
            var replaced=pair(after);
            Check(replaced.Current.Seen.OrderBy(n=>n).SequenceEqual(cards.Names.Concat(before).OrderBy(n=>n)),
                "只记被换下的旧名，跳过未确认结果");
            Check(OfferPlan.Cards(replaced,pool).Refresh=="","不追被替换的旧牌，也不据剩余低分项劝留");
            t+=3000;
            Check(pair(after).Current.Seen.Contains(old),"同局断流丢失替换记录");
            player.Session="新局";
            Check(OfferPlan.Cards(pair(after),pool).Refresh.Contains(old),"新局误排除旧目标");

            // 先看到不动如山，再确认它和另一项。两次整套替换后，各旧名称只记一次。
            player.Session="多项";
            cards.Names[0]=old;
            pair(new string[0]);
            cards.Names[0]="火上浇油";
            var first=new[]{old,"灵巧"};
            var second=new[]{"珠光护手","全能龙魂"};
            var third=new[]{"大地苏醒","尤里卡"};
            pair(first);
            tracker.HoldGrant(player,t+=100,RandomGrant.Box);
            pair(second);
            tracker.HoldGrant(player,t+=100,RandomGrant.Box);
            var seen=pair(third).Current.Seen;
            Check(seen.Length==seen.Distinct().Count() && first.Concat(second).All(seen.Contains) && !seen.Intersect(third).Any(),
                "旧名应去重且不混入当前项目");
            Console.WriteLine("盒子替换：重连、冲突、断流、新局与连续整套替换通过");
        }
    }
}
