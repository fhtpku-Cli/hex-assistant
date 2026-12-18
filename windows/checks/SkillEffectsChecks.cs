using System;
namespace HexAssistant {
    public static class SkillEffectsChecks {
        public static void Run() {
            var s = new Snapshot { Player = new Player { Champion = "Leona", Level = 6 } };
            foreach (string name in "活力焕发、邦！、连锁反应、深红钴蓝闪光、贪欲束缚、加固护盾、回响施放、灵魂乐流、一起抱抱、鞭挞、重型、厄运、力量、珠光手镯、小小的额外帮助、仁慈打击、咒语裂变、热舞怪兽、复位、三重射击、保持坚定".Split('、')) {
                Rating r = SkillEffects.Rate(s, name);
                if (GameData.Augments[name].Key.StartsWith("GoH_PentakillAug_")) {
                    if (r != null) throw new Exception(name);
                } else if (r == null || r.Floor > r.Value || String.IsNullOrEmpty(r.Reason) || r.Reason.Length > 17) throw new Exception(name);
            }
            var slow = Synergy.Rate(s,"回响施放");
            s.Player.HighHaste = true;
            if (Synergy.Rate(s,"回响施放").Value <= slow.Value) throw new Exception("急速与额外施法");
            s.Player.HighHaste = false;
            s.Player.AbilityRanks = new[] { 4, 1, 0, 1 };
            foreach (var pair in new[] { "重型Q", "力量W", "鞭挞E", "厄运R" }) {
                var skill = pair.Substring(0,2);
                var rated = Synergy.Rate(s,skill);
                if (rated == null || !GameData.Augments[skill].Text.StartsWith(pair.Substring(2) + "技能"))
                    throw new Exception("技能绑定：" + pair);
            }
            if (Synergy.Rate(s,"重型").Value <= Synergy.Rate(s,"力量").Value || Synergy.Rate(s,"鞭挞").Floor >= 40)
                throw new Exception("已投入技能点与未学习要区分");
            s.Chosen = new[] { "回归基本功" };
            if (Synergy.Rate(s,"厄运").Value >= 10) throw new Exception("大招封印冲突");
            s.Chosen = new string[0];
            s.Player.AbilityRanks = null;
            int early = SkillEffects.Rate(s, "热舞怪兽").Value;
            s.Player.Level = 16;
            if (early <= SkillEffects.Rate(s, "热舞怪兽").Value) throw new Exception("热舞成长期");
            s.Player.Champion = "艾希";
            int plain = SkillEffects.Rate(s, "珠光手镯").Value;
            s.Player.Items = new[] { 3031 };
            if (plain >= SkillEffects.Rate(s, "珠光手镯").Value) throw new Exception("暴击装备");
            s.Chosen = new[] { "珠光护手" };
            if (plain <= SkillEffects.Rate(s, "珠光手镯").Value) throw new Exception("重复技能暴击");
        }
    }
}
