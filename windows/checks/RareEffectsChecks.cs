using System;
namespace HexAssistant {
    public static class RareEffectsChecks {
        public static void Run() {
            var s = new Snapshot { Player = new Player { Champion = "Lucian", Level = 5 } };
            foreach (string name in new[] { "多重射击", "快步", "急速之追求", "虹吸", "惊惧", "弹跳蜜蜂", "前进时间到", "装填", "单曲红人", "针插垫", "超负荷", "登峰造极境", "反冲", "冰雪爆裂", "威能之追求", "地形专家", "可靠武器", "自适应防护" }) {
                var r = RareEffects.Rate(s, name);
                if (!GameData.Augments.ContainsKey(name) || r == null || r.Reason.Length > 17 || r.Floor > r.Value) throw new Exception(name);
            }
            foreach (string name in new[] { "多重射击", "急速之追求", "威能之追求", "超负荷" }) {
                int normal = Synergy.Rate(s,name).Value;
                s.Player.HighHaste = true;
                if (Synergy.Rate(s,name).Value <= normal) throw new Exception("急速与技能命中收益 " + name);
                s.Player.HighHaste = false;
            }
            int before = RareEffects.Rate(s, "装填").Value;
            s.Player.Items = new[] { 3124 };
            if (RareEffects.Rate(s, "装填").Value <= before) throw new Exception("攻速装应提升装填");
            before = RareEffects.Rate(s, "多重射击").Value;
            s.Player.Level = 16;
            if (RareEffects.Rate(s, "多重射击").Value >= before || RareEffects.Rate(s, "质变：混沌") != null) throw new Exception("任务窗口或未知机制");
        }
    }
}
