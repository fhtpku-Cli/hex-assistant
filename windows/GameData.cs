using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace HexAssistant {
    public sealed class HeroInfo {
        public string Alias, Name, Title;
        public string[] Roles;
        public int ExcludedTags;
        public bool UsesMana;
        public bool CanUseMana(Player player) {
            return UsesMana && player.Resource != ResourceKind.Other;
        }
    }
    public sealed class AugInfo {
        public string Name, Key, Tier, Text, SmallIcon;
        public int Id, Tags, SecondBonus, LaterResists, ImmediateAmount;
    }
    public sealed class ItemInfo {
        public string Name;
        public int Id;
        public int[] From, Conflicts;
        public int Price;
        public bool Finished, KiwiLegendary, GrantsMana, KiwiRecipe, UsedArmguard;
        internal bool CountsAsFinished { get { return Finished || KiwiLegendary; } }
    }
    public static class GameData {
        public sealed class Catalog {
            public HeroInfo[] Heroes;
            public AugInfo[] Augments;
            public ItemInfo[] Items;
        }
        public static readonly Dictionary<string,HeroInfo> Heroes = new Dictionary<string,HeroInfo>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string,AugInfo> Augments = new Dictionary<string,AugInfo>(StringComparer.Ordinal);
        public static readonly Dictionary<int,ItemInfo> Items = new Dictionary<int,ItemInfo>();

        static GameData() {
            using (var stream = typeof(GameData).Assembly.GetManifestResourceStream("catalog.json"))
            using (var reader = new StreamReader(stream)) {
                var catalog = new JavaScriptSerializer().Deserialize<Catalog>(reader.ReadToEnd());
                foreach (HeroInfo h in catalog.Heroes) {
                    Heroes.Add(h.Alias, h);
                    Heroes.Add(h.Name, h);
                    Heroes.Add(h.Title, h);
                }
                foreach (AugInfo a in catalog.Augments) Augments.Add(a.Name, a);
                foreach (ItemInfo i in catalog.Items) Items.Add(i.Id, i);
            }
        }
    }
}
