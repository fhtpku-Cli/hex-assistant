using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    public static class RoundTrackerChecks {
        private static void Check(bool ok, string message) {
            if (!ok) throw new Exception("RoundTracker: " + message);
        }

        public static void Run() {
            var tracker = new RoundTracker();
            var p = new Player { Session = "s", Champion = "演示", Level = 18, ExpectedPicks = -1 };
            var cards = new Frame { Phase = Phase.Cards, Names = new[] { "甲", "乙", "丙" }, Remaining = 2,
                Anchors = new[] { new Rectangle(1,1,5,5), new Rectangle(7,1,5,5), new Rectangle(13,1,5,5) },
                CanReroll = new[] { true, true, true }, Seen = new[] { "不采信外部历史" } };
            var chosen = new Frame { Phase = Phase.Chosen, Names = new[] { "甲" } };
            var shop = new Frame { Phase = Phase.Shop, Anchors = new[] { new Rectangle(1,1,6,6) } };
            long t = 0;
            Func<Frame,int,Snapshot> step = (f,n) => tracker.Step(f,p,n,++t);
            Func<Frame,int,Snapshot> pair = (f,n) => {
                Check(!step(f,n).Ready, "变化首帧必须隐藏");
                return step(f,n);
            };

            Check(!pair(cards,-1).Ready, "等级不证明为空");
            Check(pair(chosen,-1).Chosen.Length == 0, "无独立数量不能确认");
            Check(!step(cards,0).Ready && !tracker.Step(cards,p,0,t).Ready, "同一采样不能自证");
            Check(!tracker.Step(cards,p,0,t-1).Ready, "倒序");
            p.Gold++;
            var first = pair(cards,0);
            Check(first.Ready && first.Current.Seen.SequenceEqual(cards.Names), "明确零与稳定候选");
            first.Current.Seen[0] = first.Current.Names[0] = "污染";
            first.Current.CanReroll[0] = false;
            Check(cards.CanReroll[0] && step(cards,0).Current.Seen[0] == "甲", "快照隔离");
            cards.CanReroll[2] = false;
            Check(pair(cards,0).Ready, "单槽状态变化");
            cards.Names[2] = "噪声";
            Check(!step(cards,0).Ready, "不记录瞬时误读");
            cards.Names[2] = "丁";
            cards.Remaining--;
            Check(pair(cards,0).Current.Seen.SequenceEqual(new[] { "甲", "乙", "丙", "丁" }), "本轮去重");
            Check(!step(new Frame(),-1).Ready && !pair(shop,1).Ready, "消失和数量不能补选");
            Check(!pair(cards,0).Ready, "明确已有一项后不得退回空构筑");
            Check(pair(chosen,2).Chosen.Length == 0, "缺项");
            Check(step(chosen,1).Chosen.Length == 0 && step(chosen,1).Chosen.Single() == "甲", "完整记录两帧");
            Check(!pair(cards,1).Ready, "候选与已选重叠");
            cards.Names[0] = "戊";
            Check(pair(cards,1).Current.Seen.SequenceEqual(cards.Names), "下一轮清除历史");
            Check(!pair(shop,-1).Ready && pair(shop,1).Ready, "商店也需明确数量");
            Check(!step(new Frame(),1).Ready, "关店即隐藏");
            chosen.Names[0] = "冲突";
            Check(pair(chosen,1).Chosen.Length == 0 && !pair(shop,1).Ready, "冲突后不沿用");
            chosen.Names[0] = "甲";
            Check(pair(chosen,1).Chosen.Length == 1 && pair(shop,1).Ready, "恢复完整记录");
            t += 3000;
            Check(!pair(shop,1).Ready, "采样过期");
            Check(pair(chosen,1).Chosen.Length == 1, "重连重读");
            Check(step(null,1).Chosen.Length == 0 && !pair(cards,1).Ready, "断线");
            pair(chosen,1);
            p.Session = "下一局";
            Check(!pair(shop,1).Ready, "换局");
            pair(chosen,1);
            p.Champion = "另一英雄";
            Check(!pair(shop,1).Ready, "换英雄");
            tracker.Reset();
            p.ExpectedPicks = 0;
            Check(!pair(cards,1).Ready && pair(cards,-1).Ready, "模拟赛程不可覆盖相反证据");
            cards.Names[0] = " 乙 ";
            Check(!pair(cards,0).Ready, "重复候选");
            chosen.Names = new[] { "甲", "甲" };
            p.ExpectedPicks = -1;
            Check(pair(chosen,2).Chosen.Length == 0, "重复记录");

            tracker.Reset();
            cards.Names[0] = "戊";
            cards.Remaining = -1;
            var empty = new Frame { Phase = Phase.Chosen };
            chosen.Names = new[] { "甲" };
            Func<Frame,Frame,int,Snapshot> observe = (panel,owned,n) => tracker.Observe(panel,owned,p,n,++t);
            Check(!observe(cards,empty,0).Ready && !tracker.Observe(cards,empty,p,0,t).Ready, "同帧双区不自证");
            Check(!observe(cards,empty,0).Ready, "重复时间中断连续确认");
            var zero = observe(cards,empty,0);
            Check(zero.Ready && zero.Player.ExpectedPicks == 0 && zero.Current.Remaining == -1, "明确零且刷新次数未知");
            cards.SlotRemaining = new[] { 2, 1, 0 };
            cards.Golden = new[] { false, false, false };
            Check(!observe(cards,empty,0).Ready, "出现独立计数，旧建议失效");
            var slots = observe(cards,empty,0);
            Check(slots.Ready && slots.Current.SlotRemaining[0] == 2, "独立计数稳定");
            slots.Current.Golden[0] = true; slots.Current.SlotRemaining[0] = 0;
            Check(!cards.Golden[0] && cards.SlotRemaining[0] == 2 && observe(cards,empty,0).Ready, "逐槽数据不共享");
            cards.Golden[1] = true;
            Check(!observe(cards,empty,0).Ready && observe(cards,empty,0).Ready, "仅升阶标记变化也要重读");
            cards.SlotRemaining[0]--;
            Check(!observe(cards,empty,0).Ready && observe(cards,empty,0).Ready, "单槽计数变化也要重读");
            cards.Golden = null; cards.SlotRemaining = null;
            p.AbilityRanks = new[] { 3, 2, 1, 1 };
            Check(!observe(cards,empty,0).Ready && observe(cards,empty,0).Ready, "技能等级证据出现");
            p.AbilityRanks[0]++;
            Check(!observe(cards,empty,0).Ready && observe(cards,empty,0).Ready, "只加点不升级也重算");
            cards.Remaining = -2;
            Check(!observe(cards,empty,0).Ready && !observe(cards,empty,0).Ready, "非法刷新数");
            cards.Remaining = -1;
            Check(!observe(cards,chosen,1).Ready, "新一轮首帧");
            var second = observe(cards,chosen,1);
            Check(second.Ready && second.Chosen.Single() == "甲" && second.Player.ExpectedPicks == 1
                && p.ExpectedPicks == -1, "双区两帧同时确认且不改原玩家");
            Check(!observe(cards,null,1).Ready && !observe(cards,null,1).Ready, "已选区丢失不可沿用");
            Check(!observe(cards,chosen,1).Ready && observe(cards,chosen,1).Ready, "重新确认");
            Check(!observe(cards,chosen,-1).Ready && observe(cards,chosen,-1).Chosen.Length == 0, "数量缺失");
            var wrong = new Frame { Phase = Phase.Chosen, Names = new[] { "错误" } };
            Check(!observe(cards,wrong,1).Ready && !observe(cards,wrong,1).Ready, "连续冲突");
            Check(!observe(new Frame(),chosen,1).Ready, "静默区仍可累计已选");
            var changed = observe(shop,chosen,1);
            Check(!changed.Ready && changed.Chosen.Single() == "甲", "商店变化不中断独立确认");
            Check(observe(shop,chosen,1).Ready, "商店两帧");
            t += 2001;
            Check(!observe(shop,empty,0).Ready && !observe(shop,empty,0).Ready, "长间隔不允许数量倒退");
            cards.Names[0] = "己";
            Check(!observe(cards,chosen,1).Ready && observe(cards,chosen,1).Current.Seen.Contains("戊"), "中断不遗忘已刷掉目标");
            observe(null,null,-1);
            Check(!observe(shop,empty,0).Ready && !observe(shop,empty,0).Ready, "空输入不能清空历史下限");
            Check(!observe(shop,null,1).Ready && !observe(shop,null,1).Ready, "重连无记录");
            Check(!observe(shop,empty,0).Ready && !observe(shop,empty,0).Ready, "重连已知数量不可退回零");
            Check(!observe(shop,chosen,1).Ready && observe(shop,chosen,1).Ready, "重连双区恢复");
            tracker.Reset();
            Check(!step(cards,0).Ready && step(cards,0).Player.ExpectedPicks == 0, "单区输出可信数量");
        }
    }
}
