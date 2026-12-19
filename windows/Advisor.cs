#if CHECKS
// 仅为旧版演示对照用例保留，不编入桌面程序。
using System;
using System.Linq;

namespace HexAssistant {
    public static class Advisor {
        const string Soul = "吞噬灵魂", Fire = "火上浇油", Cycle = "循环往复", Body = "星界躯体";
        const string Dawn = "黎明使者的坚决", Engine = "坦克引擎", Stone = "不动如山", Bread = "面包和黄油";
        static readonly string[] Pool = { Soul, Fire, Cycle, Body, Dawn, Engine, Stone, Bread };
        const int Steel = 3084, Vest = 1031, Jak = 6665, Visage = 3065, Despair = 2502, Warmog = 3083;

        public static Advice Evaluate(Snapshot state) {
            if (state == null || !state.Ready || state.Current == null || state.Player == null ||
                state.Current.Phase != state.Phase || state.Player.Items == null || state.Chosen == null ||
                (state.Player.Champion != "芮尔" && state.Player.Champion != "镕铁少女" && state.Player.Champion != "Rell") ||
                state.Player.Level <= 0 || state.Chosen.Length != state.Player.ExpectedPicks ||
                state.Chosen.Length > 2 || state.Chosen.Intersect(Pool).Count() != state.Chosen.Length)
                return new Advice();

            if (state.Phase == Phase.Shop) return Shop(state);
            var names = state.Current.Names;
            if (state.Phase != Phase.Cards || state.Current.Tier != "金色" || names == null || names.Length != 3 ||
                names.Intersect(Pool).Except(state.Chosen).Count() != 3) return new Advice();
            return Cards(state, names);
        }

        // 只用于八张模拟金卡的相对排序。等级 16 是演示中区分成长时间的经验界线。
        sealed class Option {
            public readonly string Name, Reason;
            public readonly int Priority;
            public Option(string name, int priority, string reason) {
                Name = name; Priority = priority; Reason = reason;
            }
        }

        static Option Rate(Snapshot s, string name) {
            var items = s.Player.Items;
            bool late = s.Player.Level >= 16, soul = s.Chosen.Contains(Soul);
            bool steel = items.Contains(Steel), resists = items.Contains(Jak);
            bool health = steel || soul || s.Chosen.Contains(Body) || items.Contains(Warmog);
            bool haste = s.Chosen.Contains(Cycle) || s.Chosen.Contains(Bread);
            switch (name) {
                case Soul: return new Option(name, late ? 4 : haste ? 9 : 8, late ? "后期叠血时间短" :
                    haste ? "控制转得快，定身更常叠血" : "Q晕和W击飞都能叠血");
                case Fire: return new Option(name, 1, "芮尔攻速慢，灼烧难叠高");
                case Cycle: return new Option(name, haste ? 5 : soul ? 8 : 6, haste ? "Q已有急速，还能缩短W冷却" :
                    soul ? "更快接下一套控制叠血" : "更快打出第二套控制");
                case Body: return new Option(name, health ? 3 : 5, health ? "已有血量来源，再撑血会降伤" : "立刻撑血，代价是伤害降低");
                case Dawn: return new Option(name, items.Contains(Visage) ? 9 : health ? 7 : 5,
                    items.Contains(Visage) ? "振奋放大半血后的回复" : health ? "血量越高，半血后回得越多" : "跌破半血才开始回血");
                case Engine: return new Option(name, late ? 3 : soul && steel ? 9 : health ? 6 : 4,
                    late ? "后期难叠层，阵亡还会掉层" : soul && steel ? "放大两路叠血，阵亡掉层" : "参与击杀叠血，阵亡掉层");
                case Stone: return new Option(name, resists ? 6 : health ? 9 : 7,
                    resists ? "已有贾修，冰川减速留人" : health ? "已有血量，余震补双抗扛集火" :
                    items.Contains(Vest) ? "锁子甲只加护甲，余震补双抗" : "击飞触发余震，冰川减速留人");
                case Bread: return new Option(name, haste ? 4 : soul && (steel || resists) ? 10 : soul ? 8 : 5,
                    haste ? "已有技能急速，只再加快Q" : soul ? "Q转好更快，眩晕还能叠血" : "更常用Q破盾接晕");
                default: throw new ArgumentException("未知金色强化");
            }
        }

        static Advice Cards(Snapshot s, string[] names) {
            var slots = names.Select(n => Rate(s, n)).ToArray();
            var order = slots.OrderByDescending(o => o.Priority).ThenBy(o => Array.IndexOf(Pool, o.Name)).ToArray();
            var best = order[0];
            var weak = order[2];
            // 同时有成长空间与即时抗性缺口时，才并列高风险成长和稳健开团。
            bool split = best.Priority == 9 && order[1].Priority == 9 &&
                order.Take(2).Any(o => o.Name == Engine) && order.Take(2).Any(o => o.Name == Stone);
            int left = s.Current.Remaining;
            string summary = "";
            bool swap = false;
            if (left == 0) summary = "刷新已用完，直接选" + (split ? "其中一张高亮卡" : best.Name);
            else if (left > 0) {
                // 同品质未持有的假设替代项。余量宽裕可找另一条强路线，最后一次只为明显提升。
                var target = Pool.Except(names).Except(s.Chosen).Select(n => Rate(s, n))
                    .OrderByDescending(o => o.Priority).FirstOrDefault();
                swap = !split && target != null && weak.Priority <= 4 && target.Priority >= 7 &&
                    (left == 1 ? target.Priority >= best.Priority + 2 : target.Priority >= best.Priority - 1);
                if (split) summary = "叠血或补双抗都合适，省下刷新";
                else if (swap) summary = "留" + best.Name + "，可换掉" + weak.Name + "找" + target.Name;
                else summary = "留" + best.Name + (left == 1 ? "，省下最后一次刷新" : "，换卡提升有限");
            }
            var tips = slots.Select(o => {
                bool pick = o == best || (split && o == order[1]);
                string label = pick ? (split ? (o.Name == Engine ? "上限" : "稳健") : "推荐")
                                    : (swap && o == weak ? "可刷新" : "备选");
                return new Tip { Label = label, Title = o.Name, Reason = o.Reason, Highlight = pick };
            }).ToArray();
            return new Advice { Tips = tips, Refresh = summary };
        }

        static Advice Item(string name, string reason) {
            var tip = new Tip { Label = "下一件成装", Title = name, Reason = reason, Highlight = true };
            return new Advice { Tips = new[] { tip } };
        }

        static Advice Shop(Snapshot s) {
            var items = s.Player.Items;
            var picks = s.Chosen;
            if (picks.Contains(Dawn) && !items.Contains(Visage))
                return Item("振奋盔甲", "补魔抗，放大半血回复和W护盾");
            if (picks.Contains(Stone) && !items.Contains(Despair))
                return Item("无终恨意", "余震扛第一波，贴身久战靠回血");
            if (picks.Contains(Body) && !items.Contains(Warmog))
                return Item("狂徒铠甲", "星界躯体加血，更易触发脱战回复");
            if (!items.Contains(Jak) && (items.Contains(Steel) || picks.Contains(Soul) || picks.Contains(Engine) || picks.Contains(Bread)))
                return Item("千变者贾修", picks.Contains(Soul) && picks.Contains(Bread) ? "Q眩晕叠生命，贾修补双抗扛集火" :
                    items.Contains(Vest) ? "锁子甲只补护甲，贾修再补魔抗" : "补双抗扛住集火，撑到下一套控制");
            if (picks.Contains(Cycle) && !items.Contains(3110))
                return Item("冰霜之心", "继续补技能急速，降低附近敌人攻速");
            if (picks.Contains(Fire) && !items.Contains(3068))
                return Item("日炎圣盾", "贴身灼烧，补足两次普攻间的伤害");
            if (!items.Contains(Steel) && s.Player.Level < 16)
                return Item("心之钢", "贴身开团，蓄力后普攻叠生命");
            if (!items.Contains(Despair))
                return Item("无终恨意", picks.Contains(Bread) ? "贴身回血，争取再打一次Q" : "贴身回血，撑到下一套控制");
            if (!items.Contains(Visage)) return Item("振奋盔甲", "补魔抗，放大贴身回复和W护盾");
            return new Advice();
        }
    }
}
#endif
