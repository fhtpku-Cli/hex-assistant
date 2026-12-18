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

        public static void Run() {
            foreach (string name in new[] { "属性！", "王中王，靴中靴" })
                if (Check(name, "武器大师", 6).Value <= Check(name, "迦娜", 6).Value) throw new Exception(name);
            foreach (string name in new[] { "属性叠属性叠属性！", "王中王，靴中靴", "牙仙子" })
                if (Check(name, "Akali", 6).Value <= Check(name, "Akali", 16).Value) throw new Exception(name);
            foreach (string name in new[] { "死之舞", "过量延伸者", "牙仙子" })
                if (Check(name, "Akali", 7).Value <= Check(name, "Lux", 7).Value) throw new Exception(name);
            if (Check("尊我为王", "Jax", 9, 1038).Floor >= Check("尊我为王", "Jax", 9, 3153).Floor)
                throw new Exception("传说装备进度");
            if (Check("捐赠", "Jax", 9).Value <= Check("捐赠", "Jax", 9, 3153, 3071, 3031, 3124, 6676).Value)
                throw new Exception("成装后金币收益");
            if (Tactics.Rate(new Snapshot { Player = new Player { Champion = "Jax" } }, "属性叠属性！") != null)
                throw new Exception("不得套用同名近似词");
        }
    }
}