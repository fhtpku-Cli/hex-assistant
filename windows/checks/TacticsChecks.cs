using System;

namespace HexAssistant {
    public static class TacticsChecks {
        static Rating Check(string name, string champion, int level, params int[] items) {
            var s = new Snapshot { Player = new Player { Champion = champion, Level = level, Items = items } };
            var r = Tactics.Rate(s, name);
            if (!GameData.Augments.ContainsKey(name) || r == null || String.IsNullOrEmpty(r.Reason) ||
                r.Reason.Length > 17 || r.Value < r.Floor) throw new Exception("战术评分异常：" + name);
            return r;
        }

        static void Evolved() {
            int[] parents = {2526,3003,3004,3119}, forms = {2530,3040,3042,3121};
            for (int i=0; i<forms.Length; i++) {
                var item = GameData.Items[forms[i]];
                if (!item.KiwiLegendary || item.KiwiRecipe || item.Finished || !GameData.Items[parents[i]].Finished)
                    throw new Exception("进化形态不能成为商店购买目标："+item.Name);
                foreach (string name in new[]{"捐赠","尊我为王"}) {
                    var before = Check(name,"Lux",9,parents[i]);
                    var after = Check(name,"Lux",9,forms[i]);
                    if (before.Value!=after.Value || before.Floor!=after.Floor || before.Reason!=after.Reason)
                        throw new Exception("装备进化后进度倒退："+item.Name+name);
                }
                var one = Check("捐赠","Lux",9,forms[i]);
                var five = Check("捐赠","Lux",9,forms[i],3153,3071,3031,3124);
                if (!one.Reason.Contains("1750金币加快下一件") || five.Value>=one.Value || !five.Reason.Contains("成装已多"))
                    throw new Exception("进化后捐赠收益："+item.Name);
            }
            if (!Check("捐赠","Lux",9,3070).Reason.Contains("首件") || GameData.Items[3070].KiwiLegendary)
                throw new Exception("散件不能当作进化");
            var basic = Check("尊我为王","Lux",9,3070);
            var ready = Check("尊我为王","Lux",9,3153);
            foreach (int id in new[]{223069,226668,228002,994403,222530,223040}) {
                if (GameData.Items[id].KiwiLegendary || Check("尊我为王","Lux",9,id).Value!=basic.Value ||
                    Check("尊我为王","Lux",9,id,3042).Value!=ready.Value)
                    throw new Exception("特殊装备或其他模式不能代替本模式传说："+id);
            }
            foreach (int id in new[]{3011,6693,4637,8001,6701,3002})
                if (!GameData.Items[id].KiwiLegendary || Check("尊我为王","Lux",9,id).Value!=ready.Value ||
                    Check("捐赠","Lux",9,id).Reason.Contains("首件")) throw new Exception("不可直购的传说："+id);
        }

        public static void Run() {
            Evolved();
            foreach (string name in new[] { "属性！", "属性叠属性！", "质变：棱彩阶" })
                if (Check(name, "武器大师", 6).Value <= Check(name, "迦娜", 6).Value) throw new Exception(name);
            foreach (string name in new[] { "属性叠属性叠属性！", "牙仙子" })
                if (Check(name, "Akali", 6).Value <= Check(name, "Akali", 16).Value) throw new Exception(name);
            foreach (string name in new[] { "死之舞", "过量延伸者", "牙仙子" })
                if (Check(name, "Akali", 7).Value <= Check(name, "Lux", 7).Value) throw new Exception(name);
            if (Check("尊我为王", "Jax", 9, 1038).Floor >= Check("尊我为王", "Jax", 9, 3153).Floor)
                throw new Exception("传说装备进度");
            if (Check("捐赠", "Jax", 9).Value <= Check("捐赠", "Jax", 9, 3153, 3071, 3031, 3124, 6676).Value)
                throw new Exception("成装后金币收益");
            if (GameData.Augments.ContainsKey("复位") || GameData.Augments.ContainsKey("王中王，靴中靴"))
                throw new Exception("禁用项混入目录");
            var middle = Check("属性叠属性！", "Jax", 9);
            if (middle.Reason.Contains("刷新") || GameData.Augments["属性叠属性！"].Text.Contains("刷新") ||
                !GameData.Augments["属性叠属性叠属性！"].Text.Contains("刷新")) throw new Exception("两种锻造器刷新机制混淆");
            foreach (string name in new[] { "家园卫士", "全能龙魂", "质变：黄金阶", "质变：棱彩阶", "质变：混沌", "潘朵拉的盒子" }) {
                var r = Check(name,"Lux",9);
                if (r.Reason.Contains("%") || GameData.Augments[name].Text.Length == 0) throw new Exception(name);
            }
            if (GameData.Augments["质变：混沌"].Text != "获得2个随机强化符文。")
                throw new Exception("质变：混沌说明未按 DataValues 填入数量");
            if (!GameData.Augments["质变：黄金阶"].Text.Contains("1个随机黄金阶强化符文") ||
                !GameData.Augments["质变：棱彩阶"].Text.Contains("1个随机棱彩阶强化符文"))
                throw new Exception("质变品质说明不符");
            foreach (string champion in new[] { "Jax", "Lux" }) {
                var reason = Check("质变：混沌", champion, 9).Reason;
                if (!reason.Contains("两项") || reason.Contains("移除")) throw new Exception("质变：混沌理由");
            }
            var box = new Snapshot { Player = new Player { Champion = "Jax" }, Chosen = new[] { "灵巧" } };
            var silver = Synergy.Rate(box,"潘朵拉的盒子");
            box.Chosen = new[] { "珠光护手" };
            if (GameData.Augments[box.Chosen[0]].Tier != "棱彩" || silver.Value <= Synergy.Rate(box,"潘朵拉的盒子").Value)
                throw new Exception("重掷全套时需考虑丢失原棱彩的代价");
        }
    }
}