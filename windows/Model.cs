using System;
using System.Drawing;

namespace HexAssistant {
    public enum Phase { Quiet, Cards, Chosen, Shop }
    // 所有坐标均为当前客户区的物理像素，非屏幕绝对坐标。
    public sealed class Frame {
        public Phase Phase;
        public Rectangle[] Anchors = new Rectangle[0];
        public string[] Names = new string[0];
        internal bool HasAvailableSlot; // 就绪图案只与同帧整排候选一起解释。
        internal RerollTone[] ButtonTones; // 独立按钮外观，未确认的栏位保留 Unknown。
        public int Remaining = -1;
        public string Tier = "";
        public bool[] CanReroll; // 无独立可刷新证据时不假定所有槽位均可用。
        public int[] SlotRemaining; // 逐槽独立计数。单栏仅缺数字记 -1，同时禁止刷新该栏，不能补零。
        public bool[] Golden; // 仅当各槽刷新种类可确认时提供；金色刷新使本槽升阶。
        public string[] Seen = new string[0];
    }
    public enum ResourceKind { Unknown, Mana, Other }
    public sealed class Player {
        public string Session = "";
        public string Champion = "";
        public int Level;
        public int Gold;
        public int[] AbilityRanks; // 按 Q、W、E、R 排列。全缺为 null，单槽未知为 -1，0 才是未学习。
        public bool HasSnowball; // 只接受本人当前召唤师技能明确显示的标记。
        public bool HasFlash;
        internal bool SpellsKnown; // 两个不同的已知技能，标识和中文名均相符时才据此排除。
        // 只保存能影响判断的区间，不从属性变化推断已选或反算层数。
        public bool HighHealth, HighPower, HighHaste, HighMana;
        public ResourceKind Resource;
        public int[] Items = new int[0];
        public int ExpectedPicks; // 模拟赛程提供，实战不能仅凭等级推断已选。
    }
#if !RECOGNITION_ONLY
    public sealed class Snapshot {
        public Phase Phase;
        public string[] Chosen = new string[0];
        internal bool FirstPickObserved; // 从空栏到普通首选，未发生整套替换。
        internal bool TitanResists; // 已在非空名单后确认选中保持坚定。
        internal string[] RewardedQuests = new string[0];
        public bool Ready;
        public Frame Current = new Frame();
        public Player Player = new Player();
    }
    public sealed class Tip {
        public string Label = "";
        public string Title = "";
        public string Reason = "";
        public bool Highlight;
    }
    public sealed class Advice {
        public Tip[] Tips = new Tip[0];
        public string Refresh = "";
    }
    public sealed class Placement {
        public Rectangle[] Strips = new Rectangle[0];
        public Rectangle Summary = Rectangle.Empty;
        public bool Compact;
    }
    // 演示源，禁止将 Labels、Phase 或窗口区域从 Scene 直接传给识别/决策层。
    public sealed class Scene {
        public string Caption;
        public Phase Phase;
        public string[] Labels = new string[0];
        public int Remaining = -1;
        public Player Player;
    }
#endif
}
