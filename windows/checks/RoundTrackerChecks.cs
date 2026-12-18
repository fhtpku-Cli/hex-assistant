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
            p.HighPower = true;
            Check(pair(cards,0).Player.HighPower, "法强跨区间要重新确认");
            p.HighHealth = true;
            Check(pair(cards,0).Player.HighHealth, "最大生命跨区间要重新确认");
            p.HighHaste = true;
            Check(pair(cards,0).Player.HighHaste, "急速跨区间要重新确认");
            p.Resource = ResourceKind.Mana;
            Check(pair(cards,0).Player.Resource == ResourceKind.Mana, "资源类型改变要重新确认");
            p.HighMana = true;
            Check(pair(cards,0).Player.HighMana, "最大法力变化要重新确认");
            p.HasFlash = true;
            Check(pair(cards,0).Player.HasFlash, "闪现重现要重新确认");
            p.Gold++;
            Check(step(cards,0).Ready, "自然跳钱不能让提示闪烁");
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
            Check(pair(cards,1).Current.Seen.SequenceEqual(new[] { "甲", "乙", "丙", "丁", "戊" }), "已选增加不丢同局已见");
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
            CheckFollow();
            CheckSeenColumns();
        }

        // 三栏与四栏都要按“同局曾见整局保留、新局清零”处理：已选增加不清历史，也不由 Seen 反推已选。
        private static void CheckSeenColumns() {
            for (int n = 3; n <= 4; n++) {
                string tag = n == 3 ? "三栏" : "四栏";
                var tracker = new RoundTracker();
                var player = new Player { Session = "槽" + n, Champion = "演示", ExpectedPicks = -1 };
                var names = n == 3 ? new[] { "甲", "乙", "丙" } : new[] { "甲", "乙", "丙", "丁" };
                var anchors = new Rectangle[n];
                for (int i = 0; i < n; i++) anchors[i] = new Rectangle(1 + i * 6, 1, 5, 5);
                var cards = new Frame { Phase = Phase.Cards, Names = names, Anchors = anchors, Remaining = 1 };
                long t = 0;
                Func<Frame,Frame,int,Snapshot> follow = (f,o,c) => tracker.Follow(f,o,player,c,++t);
                Check(!follow(cards,null,0).Ready && follow(cards,null,0).Ready, tag + "首轮两帧");
                Check(follow(cards,null,0).Current.Seen.SequenceEqual(names), tag + "空构筑见到全部候选");
                var one = new Frame { Phase = Phase.Chosen, Names = new[] { "甲" } };
                cards.Names = n == 3 ? new[] { "戊", "己", "庚" } : new[] { "戊", "己", "庚", "辛" };
                Check(!follow(cards,one,1).Ready && follow(cards,one,1).Ready, tag + "已选增加后重读");
                var after = follow(cards,one,1);
                Check(after.Current.Seen.SequenceEqual(names.Concat(cards.Names)), tag + "已选增加不清同局已见");
                Check(after.Chosen.SequenceEqual(one.Names), tag + "已选只由已选记录给出");
                tracker.Interrupt();
                Check(!follow(cards,one,1).Ready && follow(cards,one,1).Ready, tag + "中断后重读");
                Check(follow(cards,one,1).Current.Seen.Contains("乙"), tag + "中断仍保留已见");
                player.Session = "下一局" + n;
                follow(cards,null,0);
                var fresh = follow(cards,null,0);
                Check(fresh.Ready && !fresh.Current.Seen.Contains("乙"), tag + "新局清空已见");
            }
        }

        private static void CheckFollow() {
            var tracker = new RoundTracker();
            var player = new Player { Session = "一", Champion = "演示", ExpectedPicks = -1 };
            var quiet = new Frame();
            var cards = new Frame { Phase = Phase.Cards, Names = new[] { "乙", "丙", "丁" },
                Anchors = new[] { new Rectangle(1,1,5,5), new Rectangle(7,1,5,5), new Rectangle(13,1,5,5) } };
            var shop = new Frame { Phase = Phase.Shop, Anchors = new[] { new Rectangle(1,1,6,6) } };
            var one = new Frame { Phase = Phase.Chosen, Names = new[] { "甲" } };
            var wrong = new Frame { Phase = Phase.Chosen, Names = new[] { "替换" } };
            long t = 0;
            Func<Frame,Frame,int,Snapshot> follow = (f,o,n) => tracker.Follow(f,o,player,n,++t);
            Func<Snapshot> countOnly = () => follow(cards,null,1);
            Action<string> recover = reason => {
                Check(!countOnly().Ready && !countOnly().Ready, reason + "后数量不能恢复名单");
                Check(!follow(cards,one,1).Ready && follow(cards,one,1).Ready, reason + "后重读两帧");
            };

            player.ExpectedPicks = 0;
            Check(!follow(cards,null,-1).Ready && !follow(cards,null,-1).Ready, "模拟值不能替代明确零");
            player.ExpectedPicks = -1;
            Check(!follow(cards,wrong,0).Ready && !follow(cards,null,0).Ready && follow(cards,null,0).Ready, "零须独立双帧");
            Check(!countOnly().Ready && !countOnly().Ready, "数量增加不猜新选项");
            Check(!follow(cards,null,0).Ready && !follow(cards,null,0).Ready, "禁止回退首轮");
            Check(follow(quiet,one,1).Chosen.Length == 0 && countOnly().Chosen.Length == 0, "单帧不确认");
            Check(follow(quiet,one,1).Chosen.Length == 0, "纯数量打断名单双帧");
            var confirmed = follow(shop,one,1);
            Check(!confirmed.Ready && confirmed.Chosen.Single() == "甲", "面板切换时仍能独立确认");
            confirmed.Chosen[0] = one.Names[0] = "污染";
            var reuse = follow(shop,null,1);
            Check(reuse.Ready && reuse.Chosen.Single() == "甲" && reuse.Player.ExpectedPicks == 1, "商店复用独立副本");
            one.Names[0] = "甲";
            Check(!countOnly().Ready && countOnly().Ready && follow(cards,one,1).Ready, "面板双帧后完整同名读数不中断");
            cards.Names[0] = "戊";
            Check(!countOnly().Ready && countOnly().Current.Seen.Contains("乙"), "刷新保留已见");

            player.ExpectedPicks = 1;
            Check(!follow(cards,null,-1).Ready, "缺数量立即隐藏");
            recover("缺数量");
            Check(!follow(cards,one,2).Ready, "数量冲突");
            player.ExpectedPicks = -1;
            recover("数量冲突");
            Check(!follow(cards,wrong,1).Ready && !follow(cards,wrong,1).Ready, "相同数量不能替换历史");
            recover("名单冲突");
            Check(!follow(cards,quiet,1).Ready, "非法记录不当成纯数量");
            recover("非法记录");
            cards.Names[0] = "甲";
            Check(countOnly().Chosen.Length == 0 && !countOnly().Ready, "候选与已选冲突");
            cards.Names[0] = "戊";
            recover("候选重叠");
            tracker.Interrupt();
            recover("主动中断");
            t += 2000;
            recover("超时");
            follow(null,null,1);
            recover("断流");
            tracker.Follow(cards,null,player,1,t-1);
            recover("倒序");
            tracker.Follow(cards,null,player,1,t);
            recover("重复时间");
            Check(!tracker.Step(cards,player,1,++t).Ready && !tracker.Step(cards,player,1,++t).Ready, "单区不继承跟踪资格");
            recover("单区混用");
            Check(!tracker.Observe(cards,one,player,1,++t).Ready && tracker.Observe(cards,one,player,1,++t).Ready, "严格双区重新确认");
            recover("双区混用");
            Check(countOnly().Current.Seen.Contains("乙"), "同局多次中断后仍保留历史");

            follow(quiet,null,2); follow(shop,null,2);
            Check(!follow(cards,one,1).Ready && !follow(cards,one,1).Ready, "跨面板稳定数量禁止名单倒退");
            var two = new Frame { Phase = Phase.Chosen, Names = new[] { "替换", "乙" } };
            Check(!follow(cards,two,2).Ready && !follow(cards,two,2).Ready, "新增时必须包含旧名单");
            two.Names = new[] { "甲", "戊" };
            Check(!follow(cards,two,2).Ready && follow(cards,two,2).Chosen.Length == 0, "冲突名单不能写进下一轮历史");
            two.Names[1] = "乙";
            Check(!follow(cards,two,2).Ready && follow(cards,two,2).Ready && follow(cards,null,2).Current.Seen.Contains("乙"), "已选增加不清同局已见");
            player.Session = "二";
            Check(!follow(cards,null,2).Ready && !follow(cards,null,2).Ready, "新局不得复用");
            Check(!follow(cards,null,0).Ready && !follow(cards,null,0).Ready, "新局已知两项不得回退为空");
            player.Champion = "另一英雄";
            Check(!follow(cards,null,0).Ready && follow(cards,null,0).Ready, "换英雄重建首轮");
            tracker.Reset();
            cards.Names = new[] { "潘朵拉的盒子", "全能龙魂", "质变：混沌" };
            var held = new Frame { Phase = Phase.Chosen, Names = new[] { "灵巧" } };
            Check(!follow(cards,held,1).Ready && follow(cards,held,1).Ready, "整套随机转换候选");
            Check(!follow(shop,null,1).Ready && !follow(shop,null,1).Ready, "转换候选消失后数量相同不证明名单不变");
            Check(!follow(shop,held,1).Ready && follow(shop,held,1).Ready, "完整旧名单双帧复核");
            Check(follow(shop,null,1).Ready, "确认后可恢复连续计数");
            Check(!follow(cards,held,1).Ready && follow(cards,held,1).Ready, "再次看到转换候选");
            held.Names[0] = "珠光护手";
            Check(!follow(shop,held,1).Ready && !follow(shop,held,1).Ready, "不能把出现过的盒子当作已选择证据");
            Check(!follow(shop,null,1).Ready, "冲突后不能复用旧名单");
        }
    }
}
