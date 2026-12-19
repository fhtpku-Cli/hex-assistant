namespace HexAssistant {
    // 只维护进程内序号、本人英雄和时间，不拼接账号、对局编号或事件明细。
    // 只认可连续加载或连续开局事件，不按等待时间或英雄名猜新局。
    internal sealed class MatchSequence {
        long lastRead = -1, lastValid = -1, accepted = -1;
        double seconds, pendingTime, pendingStart, pendingWave;
        int pendingLevel, lastLevel, lateSamples;
        long lateSince;
        string hero, pendingHero;
        int sequence;
        bool interrupted;
        internal long RestartedAt { get; private set; }

        // 大幅回退后，另一条时钟连续推进，不能等秒数追平就继续使用旧名单。
        // 这里只撤销旧局的复用资格，仍由完整加载或开局事件确认下一局。
        long rollbackAt = -1;
        double rollbackTime;
        string rollbackHero;
        bool uncertain;

        void CheckRollback(long stamp, double current, string alias) {
            double elapsed = rollbackAt < 0 ? 0 : (stamp - rollbackAt) / 1000.0;
            double advance = current - rollbackTime;
            if (rollbackAt < 0 || alias != rollbackHero || advance < 0 || advance > elapsed+1) {
                rollbackAt = -1;
                if (seconds - current < 5) return;
                rollbackAt = stamp;
                rollbackTime = current;
                rollbackHero = alias;
                return;
            }
            if (elapsed >= 2 && advance >= 2) uncertain = true;
        }

        // 保留断流后允许重试的英雄和进度边界，中断前的读数不再算连续证据。
        internal void CancelPending() {
            interrupted = true;
            lateSamples = 0;
            lateSince = 0;
        }

        internal Player Read(string json, long stamp) {
            if (stamp < 0 || stamp <= lastRead) { pendingHero = null; return null; }
            lastRead = stamp;
            double current, start, wave;
            bool loading;
            var p = PlayerParser.Parse(json, "timed", true, out current, out loading, out start, out wave);
            HeroInfo info;
            if (p == null || current < 0 || !GameData.Heroes.TryGetValue(p.Champion, out info)) {
                CancelPending();
                return null;
            }
            // 无效响应也参与防倒序，但只有读到有效对局数据才结束断流。
            long interval = lastValid < 0 ? 0 : stamp - lastValid;
            lastValid = stamp;
            bool broken = interrupted;
            interrupted = false;
            p.Champion = info.Alias;
            if (accepted < 0) sequence++;
            else if (current < seconds || p.Champion != hero) {
                // 前五秒只要求双份开局事件。更晚时须有独立的等级回退和至少三次确认。
                bool early = start >= 0 && seconds >= 10 && current <= 5;
                bool late = start >= 0 && lastLevel > 3 && p.Level == 3 && seconds - current >= 10;
                // 新局进度不能超过从上次确认旧局至今的实际时长。给采样误差留 250 毫秒。
                bool possible = current <= (stamp - accepted) / 1000.0 + .25;
                bool restart = possible && current < seconds && ((loading && seconds >= 1) || early || late);
                bool same = restart && pendingHero == p.Champion && current >= pendingTime;
                // 第一次出兵后重新累计。不能拼接出兵前后、时刻不同或倒退的事件。
                bool advancing = current > pendingTime &&
                    System.Math.Abs(current - pendingTime - interval / 1000.0) <= .25;
                bool waveBegan = pendingWave < 0 && wave >= 0 && pendingStart >= 0 && advancing;
                bool continuous = same && pendingWave == wave && !broken && interval <= 750;
                bool progress = continuous && pendingStart == start && advancing && p.Level >= pendingLevel;
                bool confirmed = loading ? continuous && pendingStart < 0 :
                    progress && (early || (late && pendingLevel == 3 && lateSamples >= 2 && stamp - lateSince >= 500));
                // 加载时钟可以停留。开局事件进度相同则等待下一份重新累计。
                bool compatible = same && p.Level >= pendingLevel && (pendingStart < 0 || start == pendingStart) &&
                    (pendingWave == wave || waveBegan);
                if (compatible && start >= 0 && pendingStart == start && current == pendingTime && interval <= 750) {
                    CancelPending();
                    return null;
                }
                bool retry = compatible && (broken || interval > 750 || waveBegan || (start >= 0 && pendingStart < 0));
                bool extend = late && progress && pendingLevel == 3;
                pendingHero = restart && (interval > 2000 || retry || extend) ? p.Champion : null;
                if (!extend) lateSince = stamp;
                lateSamples = extend ? lateSamples + 1 : (late ? 1 : 0);
                pendingTime = current;
                pendingStart = start;
                pendingWave = wave;
                pendingLevel = p.Level;
                if (!confirmed) {
                    if (current < seconds) CheckRollback(stamp,current,p.Champion);
                    return null;
                }
                uncertain = false;
                RestartedAt = stamp;
                sequence++;
            } else if (uncertain || current - seconds > (stamp - accepted) / 1000.0 + (seconds < 1 ? 0.25 : 1)) {
                // 首秒容差收紧到 250 毫秒，避免把相近的旧进度提前写入新局。
                // 已重置后迟到的上局响应，不能大幅跳回上一局的进度。
                pendingHero = null;
                return null;
            }
            pendingHero = null;
            rollbackAt = -1;
            accepted = stamp;
            seconds = current;
            lastLevel = p.Level;
            hero = p.Champion;
            p.Session = "timed-" + sequence;
            return p;
        }
    }
}
