using System;
using System.Globalization;
namespace HexAssistant {
    // 只用离线合成响应：首份合规重开样本被撤销后，必须用全新同英雄证据重新确认。
    internal static class RestartRetryChecks {
        static void Check(bool ok, string label) {
            if (!ok) throw new InvalidOperationException("重开重试：" + label);
        }
        static string Start(double seconds, int level, double eventTime) {
            string json = SessionChecks.TimedSample(seconds, level);
            const string slot = "\"Events\":[]";
            Check(json.IndexOf(slot, StringComparison.Ordinal) >= 0, "合成样例缺少空 Events");
            return json.Replace(slot, "\"Events\":[{\"EventID\":0,\"EventName\":\"GameStart\",\"EventTime\":"
                + eventTime.ToString("R", CultureInfo.InvariantCulture) + "}]");
        }
        static MatchSequence Old(out string session) {
            var seq = new MatchSequence();
            var seed = seq.Read(SessionChecks.TimedSample(400, 9), 1000);
            Check(seed != null, "原局 400 秒等级 9 必须可接收");
            session = seed.Session;
            return seq;
        }
        static void LoadingRetry(bool brace) {
            string old;
            var seq = Old(out old);
            Check(seq.Read(SessionChecks.TimedSample(.30, 1), 3001) == null, "首份加载样本不得单独换局");
            if (brace) Check(seq.Read("{}", 3176) == null, "空响应不得换局");
            else seq.CancelPending();
            Check(seq.Read(SessionChecks.TimedSample(.45, 1), 3351) == null, "撤销后第一份不得单独确认");
            var p = seq.Read(SessionChecks.TimedSample(.62, 1), 3526);
            Check(p != null && p.Session != old && seq.RestartedAt == 3526, "撤销后两份全新加载态应确认");
        }
        static void EventRetry() {
            string old;
            var seq = Old(out old);
            Check(seq.Read(Start(.30, 1, .1), 3001) == null, "首份开局事件不得单独换局");
            Check(seq.Read("{}", 3176) == null, "空响应不得换局");
            Check(seq.Read(Start(.45, 1, .1), 3351) == null, "旧开局信息不得与新样本拼成一对");
            var p = seq.Read(Start(.62, 3, .1), 3526);
            Check(p != null && p.Session != old && seq.RestartedAt == 3526, "两份全新开局事件应确认");
        }
        static void LateRetry() {
            string old;
            var seq = Old(out old);
            Check(seq.Read(Start(7, 3, .1), 13001) == null, "首份晚启动不得确认");
            seq.CancelPending();
            Check(seq.Read(Start(7.3, 3, .1), 13351) == null, "晚启动重试第一份不得确认");
            Check(seq.Read(Start(7.6, 3, .1), 13611) == null, "晚启动重试第二份不得确认");
            var p = seq.Read(Start(7.9, 3, .1), 13871);
            Check(p != null && p.Session != old && seq.RestartedAt == 13871, "晚启动三份且跨度 500ms 才确认");
        }
        static void Gap(long gap) {
            string old;
            var seq = Old(out old);
            long t = 1000 + gap;
            Check(seq.Read(SessionChecks.TimedSample(.30, 1), t) == null, "断流 " + gap + "ms 第一份");
            Check(seq.Read(SessionChecks.TimedSample(.45, 1), t + 150) == null, "断流 " + gap + "ms 第二份");
            Check(seq.Read(SessionChecks.TimedSample(.62, 1), t + 300) == null, "断流 " + gap + "ms 第三份");
            var p = seq.Read(SessionChecks.TimedSample(400.4, 9), t + 450);
            Check(p != null && p.Session == old, "断流 " + gap + "ms 后不得换局");
        }
        static void Rejects() {
            string old;
            var seq = Old(out old);
            Check(seq.Read(SessionChecks.TimedSample(.30, 1), 3001) == null, "旧局恢复前首份");
            Check(seq.Read("{}", 3176) == null, "旧局恢复前空响应");
            var back = seq.Read(SessionChecks.TimedSample(400.4, 9), 3300);
            Check(back != null && back.Session == old, "旧局恢复不得换局");
            var again = seq.Read(SessionChecks.TimedSample(400.6, 9), 3470);
            Check(again != null && again.Session == old, "旧局续读仍为原局");
            seq = Old(out old);
            Check(seq.Read(SessionChecks.TimedSample(.30, 1), 3001) == null, "冲突英雄前首份");
            seq.CancelPending();
            Check(seq.Read(SessionChecks.TimedSample(.45, 1).Replace("芮尔", "卡莎"), 3351) == null, "冲突英雄第一份");
            Check(seq.Read(SessionChecks.TimedSample(.62, 1), 3526) == null, "冲突英雄两份不得换局");
            seq = Old(out old);
            Check(seq.Read(Start(.30, 1, .1), 3001) == null, "启动信息前首份");
            Check(seq.Read("{}", 3176) == null, "启动信息前空响应");
            Check(seq.Read(Start(.45, 1, .2), 3351) == null, "新启动信息第一份");
            Check(seq.Read(Start(.62, 3, .1), 3526) == null, "新旧启动时间不得拼凑");
            seq = Old(out old);
            Check(seq.Read(SessionChecks.TimedSample(.30, 1), 3001) == null, "同戳前首份");
            seq.CancelPending();
            Check(seq.Read(SessionChecks.TimedSample(.45, 1), 3351) == null, "同戳第一份");
            Check(seq.Read(SessionChecks.TimedSample(.62, 1), 3351) == null, "同一时间戳不得当作第二份");
            var last = seq.Read(SessionChecks.TimedSample(400.4, 9), 3526);
            Check(last != null && last.Session == old, "同戳后仍是旧局");
        }
        static void BrokenLatePair() {
            foreach (int delay in new[] {175, 750, 751, 2000}) {
                string old;
                var seq = Old(out old);
                Check(seq.Read(Start(7,3,.1),13001) == null && seq.Read(Start(7.3,3,.1),13301) == null, "中断前两份");
                Check(seq.Read(Start(7.3,3,.1),13401) == null, "重复进度不得确认");
                long first = 13401 + delay;
                double seconds = 7.4 + delay/1000.0;
                foreach (int offset in new[] {0,200,499})
                    Check(seq.Read(Start(seconds+offset/1000.0,3,.1),first+offset) == null, "晚启动不得沿用旧跨度");
                var result = seq.Read(Start(seconds+.6,3,.1),first+600);
                Check(result != null && result.Session != old, "重试后满足连续时间才换局");
            }
        }
        internal static void Run() {
            BrokenLatePair();
            LoadingRetry(true);
            LoadingRetry(false);
            EventRetry();
            LateRetry();
            Gap(1999);
            Gap(2000);
            Rejects();
        }
    }
}
