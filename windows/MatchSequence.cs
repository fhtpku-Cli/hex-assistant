namespace HexAssistant {
    // 只维护进程内序号、本人英雄和时间，不拼接账号、对局编号或事件明细。
    // 识别不到加载期回退时宁可暂不接收，不按等待时间或英雄名猜新局。
    internal sealed class MatchSequence {
        long lastRead = -1, lastValid = -1, accepted = -1;
        double seconds, pendingTime;
        string hero, pendingHero;
        int sequence;

        internal Player Read(string json, long stamp) {
            if (stamp < 0 || stamp <= lastRead) { pendingHero = null; return null; }
            lastRead = stamp;
            double current;
            bool loading;
            var p = PlayerParser.Parse(json, "timed", true, out current, out loading);
            HeroInfo info;
            if (p == null || current < 0 || !GameData.Heroes.TryGetValue(p.Champion, out info)) {
                pendingHero = null;
                return null;
            }
            // 无效响应也参与防倒序，但只有读到有效对局数据才结束断流。
            long interval = lastValid < 0 ? 0 : stamp - lastValid;
            lastValid = stamp;
            p.Champion = info.Alias;
            if (accepted < 0) sequence++;
            else if (current < seconds || p.Champion != hero) {
                // 上局已开始，采样停顿后，连续两份独立响应呈现同一英雄的加载态。
                bool restart = loading && seconds >= 1 && current < seconds;
                bool second = restart && pendingHero == p.Champion && interval <= 750 && current >= pendingTime;
                pendingHero = restart && interval > 2000 ? p.Champion : null;
                pendingTime = current;
                if (!second) return null;
                sequence++;
            } else if (current - seconds > (stamp - accepted) / 1000.0 + 1) {
                // 已重置后迟到的上局响应，不能大幅跳回上一局的进度。
                pendingHero = null;
                return null;
            }
            pendingHero = null;
            accepted = stamp;
            seconds = current;
            hero = p.Champion;
            p.Session = "timed-" + sequence;
            return p;
        }
    }
}
