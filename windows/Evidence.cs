using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 只供桌面自绘回放使用。暂停和回看不会造成读数超时，每次实际读图推进一次逻辑时间。
    public sealed class Evidence {
        readonly RoundTracker tracker = new RoundTracker();
        long time;
        Rectangle[] lastOwned;

        public void Reset() {
            tracker.Reset();
            time = 0;
            lastOwned = null;
        }

        public Snapshot Step(Frame frame, Player player) {
            if (frame == null || player == null || String.IsNullOrWhiteSpace(player.Session) ||
                String.IsNullOrWhiteSpace(player.Champion)) {
                Reset();
                return new Snapshot();
            }
            // 自绘赛程固定为三栏，共享圆点额度。任一栏被遮挡时整排隐藏。
            if (frame.Phase == Phase.Cards && (frame.Remaining < 0 || frame.Names == null || frame.Names.Length != 3))
                frame = new Frame();
            // 独立名单在不同位置各出现一次，不能合并为一次确认。
            if (frame.Phase == Phase.Chosen) {
                var anchors = frame.Anchors ?? new Rectangle[0];
                if (lastOwned != null && !anchors.SequenceEqual(lastOwned)) tracker.Interrupt();
                lastOwned = (Rectangle[])anchors.Clone();
            } else lastOwned = null;
            return tracker.Step(frame,player,-1,time += 150);
        }
    }
}
