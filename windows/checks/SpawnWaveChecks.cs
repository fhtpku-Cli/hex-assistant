using System;
using System.Globalization;

namespace HexAssistant {
    // 仅用 SessionChecks.TimedSample 的离线合成数据，直接单测 MatchSequence.Read 的出兵事件换局判据。
    // 只走 Read(json, stamp)、Player 字段和 RestartedAt，不调用新加的解析重载或任何内部签名。
    internal static class SpawnWaveChecks {
        const long PriorStamp = 1000;
        const long FirstStamp = 121001;
        const long SecondStamp = 121301;
        const long ThirdStamp = 121601;
        const double FirstTime = 50.2;
        const double SecondTime = 50.5;
        const double ThirdTime = 50.8;
        const double StartTime = 0.021;
        const double WaveTime = 50.049;

        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("出兵事件：" + message);
        }

        static string Number(double value) {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        static string Quoted(string value) {
            return "\"" + value + "\"";
        }

        // 不读取任何文件或网络；只把 TimedSample 的空 events.Events 换成当前用例的事件数组。
        static string WithEvents(double seconds, int level, string events) {
            string json = SessionChecks.TimedSample(seconds, level);
            const string slot = "\"Events\":[]";
            Check(json.IndexOf(slot, StringComparison.Ordinal) >= 0, "合成样例缺少空 Events");
            return json.Replace(slot, "\"Events\":" + events);
        }

        static string RawEvent(string id, string nameJson, string time) {
            return "{\"EventID\":" + id + ",\"EventName\":" + nameJson + ",\"EventTime\":" + time + "}";
        }

        static string StartEvent(double at) {
            return RawEvent("0", Quoted("GameStart"), Number(at));
        }

        static string WaveEvent(double at) {
            return RawEvent("1", Quoted("MinionsSpawning"), Number(at));
        }

        static string TwoEvents(double startAt, double waveAt) {
            return "[" + StartEvent(startAt) + "," + WaveEvent(waveAt) + "]";
        }

        static string Wave(double seconds, int level) {
            return WaveAt(seconds, level, WaveTime);
        }

        static string WaveAt(double seconds, int level, double waveAt) {
            return WithEvents(seconds, level, TwoEvents(StartTime, waveAt));
        }

        // 上一局 400 秒 9 级是“会走等级回退”的基线，三次出兵证据才有资格让它换局。
        static MatchSequence Seed(out string session) {
            var seq = new MatchSequence();
            var seed = seq.Read(SessionChecks.TimedSample(400, 9), PriorStamp);
            Check(seed != null, "上一局 400 秒 9 级种子采样必须可接收");
            session = seed.Session;
            return seq;
        }

        static void Rejects(string label, string first, string second, string third) {
            RejectsAt(label, first, FirstStamp, second, SecondStamp, third, ThirdStamp);
        }

        // 三份都是“若字段合法就会换局”的基线；任何时刻换局都失败，随后原局仍应能恢复。
        static void RejectsAt(string label, string first, long firstStamp, string second, long secondStamp, string third, long thirdStamp) {
            string old;
            var seq = Seed(out old);
            Check(seq.Read(first, firstStamp) == null, label + "：第一份不得换局");
            Check(seq.Read(second, secondStamp) == null, label + "：第二份不得换局");
            Check(seq.Read(third, thirdStamp) == null, label + "：第三份不得换局");
            Check(seq.RestartedAt == 0, label + "：不得记录换局时刻");
            var recovered = seq.Read(SessionChecks.TimedSample(400.5, 9), thirdStamp + 300);
            Check(recovered != null && recovered.Session == old && seq.RestartedAt == 0, label + "：拒绝后仍不得切换原局次");
        }

        static void RejectsEvents(string label, string events) {
            Rejects(label, WithEvents(FirstTime, 3, events), WithEvents(SecondTime, 3, events), WithEvents(ThirdTime, 3, events));
        }

        static void RejectsLevels(string label, int first, int second, int third) {
            Rejects(label, Wave(FirstTime, first), Wave(SecondTime, second), Wave(ThirdTime, third));
        }

        static string WithActiveLevel(string json, string levelJson) {
            const string marker = "\"activePlayer\":{";
            int at = json.IndexOf(marker, StringComparison.Ordinal);
            Check(at >= 0, "合成样例缺少 activePlayer");
            at += marker.Length;
            return json.Substring(0, at) + "\"level\":" + levelJson + "," + json.Substring(at);
        }

        // 边界正例：出兵时刻与当前 gameTime 可变，这里三次采样共跨 600 毫秒。
        static Player ConfirmsWithWave(string label, double firstSeconds, double secondSeconds, double thirdSeconds, double waveAt) {
            string old;
            var seq = Seed(out old);
            Check(seq.Read(WaveAt(firstSeconds, 3, waveAt), FirstStamp) == null, label + "：第一份不得换局");
            Check(seq.Read(WaveAt(secondSeconds, 3, waveAt), SecondStamp) == null, label + "：第二份不得换局");
            var p = seq.Read(WaveAt(thirdSeconds, 3, waveAt), ThirdStamp);
            Check(p != null && p.Session != old, label + "：第三份应确认换局");
            Check(p.Level == 3, label + "：应返回 3 级读数");
            Check(seq.RestartedAt == ThirdStamp, label + "：换局时刻应为第三份时间戳");
            return p;
        }

        static void Baseline() {
            string old;
            var seq = Seed(out old);
            Check(seq.Read(Wave(FirstTime, 3), FirstStamp) == null, "正例：第一份出兵采样不得单独换局");
            Check(seq.Read(Wave(SecondTime, 3), SecondStamp) == null, "正例：第二份不得换局");
            var fresh = seq.Read(Wave(ThirdTime, 3), ThirdStamp);
            Check(fresh != null, "正例：第三份必须确认换局");
            Check(fresh.Session != old, "正例：必须切换到新局次");
            Check(fresh.Level == 3, "正例：必须返回第三份的 3 级读数");
            Check(seq.RestartedAt == ThirdStamp, "正例：换局时刻必须是第三份采样毫秒");

            // 同局重连若重放了更低进度的三份读数，已经被确认的新局也不得再次切换。
            for (int i = 0; i < 3; i++) {
                var replay = seq.Read(Wave(FirstTime + i * 0.3, 3), 122001 + i * 300);
                Check(replay == null || replay.Session == fresh.Session, "确认新局后重放旧进度不得再次切换");
                Check(seq.RestartedAt == ThirdStamp, "确认新局后重放旧进度不得改写换局时刻");
            }
            var next = seq.Read(SessionChecks.TimedSample(51.1, 3), 123001);
            Check(next != null && next.Session == fresh.Session, "确认新局后正常推进不得再次换局");
            var reconnect = seq.Read(SessionChecks.TimedSample(52.0, 3), 125002);
            Check(reconnect != null && reconnect.Session == fresh.Session, "同局重连：确认新局后断流重连不得再次换局");
            Check(seq.RestartedAt == ThirdStamp, "同局重连：不得改写已确认的换局时刻");
        }

        static void SameGameReconnect() {
            string old;
            var seq = Seed(out old);
            var carried = seq.Read(SessionChecks.TimedSample(400.4, 9), 3001);
            Check(carried != null && carried.Session == old && seq.RestartedAt == 0, "同局重连：旧局 9 级继续推进不得切换");
            var carriedEvents = seq.Read(WithEvents(400.7, 9, TwoEvents(StartTime, WaveTime)), 3301);
            Check(carriedEvents != null && carriedEvents.Session == old && seq.RestartedAt == 0, "同局重连：旧局 9 级即使带出兵事件也不得切换");
            var carriedAgain = seq.Read(SessionChecks.TimedSample(402.0, 9), 6002);
            Check(carriedAgain != null && carriedAgain.Session == old && seq.RestartedAt == 0, "同局重连：旧局再次断流后仍保持原局次");
        }

        static void EventShape() {
            string start = StartEvent(StartTime), wave = WaveEvent(WaveTime);

            RejectsEvents("错序：出兵事件排在 GameStart 前", "[" + wave + "," + start + "]");

            RejectsEvents("重复：两个 GameStart", "[" + start + "," + start + "]");
            RejectsEvents("重复：两个 MinionsSpawning", "[" + wave + "," + wave + "]");
            RejectsEvents("重复：合法对后追加重复的 MinionsSpawning", "[" + start + "," + wave + "," + wave + "]");

            RejectsEvents("缺字段：GameStart 缺 EventID", "[{\"EventName\":\"GameStart\",\"EventTime\":" + Number(StartTime) + "}," + wave + "]");
            RejectsEvents("缺字段：GameStart 缺 EventName", "[{\"EventID\":0,\"EventTime\":" + Number(StartTime) + "}," + wave + "]");
            RejectsEvents("缺字段：GameStart 缺 EventTime", "[{\"EventID\":0,\"EventName\":\"GameStart\"}," + wave + "]");
            RejectsEvents("缺字段：MinionsSpawning 缺 EventID", "[" + start + ",{\"EventName\":\"MinionsSpawning\",\"EventTime\":" + Number(WaveTime) + "}]");
            RejectsEvents("缺字段：MinionsSpawning 缺 EventName", "[" + start + ",{\"EventID\":1,\"EventTime\":" + Number(WaveTime) + "}]");
            RejectsEvents("缺字段：MinionsSpawning 缺 EventTime", "[" + start + ",{\"EventID\":1,\"EventName\":\"MinionsSpawning\"}]");

            RejectsEvents("错误类型：GameStart EventID 为字符串", "[" + RawEvent(Quoted("0"), Quoted("GameStart"), Number(StartTime)) + "," + wave + "]");
            RejectsEvents("错误类型：GameStart EventID 为小数", "[" + RawEvent("0.0", Quoted("GameStart"), Number(StartTime)) + "," + wave + "]");
            RejectsEvents("错误类型：GameStart EventID 为布尔", "[" + RawEvent("false", Quoted("GameStart"), Number(StartTime)) + "," + wave + "]");
            RejectsEvents("错误类型：MinionsSpawning EventID 为字符串", "[" + start + "," + RawEvent(Quoted("1"), Quoted("MinionsSpawning"), Number(WaveTime)) + "]");
            RejectsEvents("错误类型：GameStart EventName 为数字", "[" + RawEvent("0", "0", Number(StartTime)) + "," + wave + "]");
            RejectsEvents("错误类型：GameStart EventName 为 null", "[" + RawEvent("0", "null", Number(StartTime)) + "," + wave + "]");
            RejectsEvents("错误类型：MinionsSpawning EventName 为对象", "[" + start + "," + RawEvent("1", "{}", Number(WaveTime)) + "]");
            RejectsEvents("错误类型：GameStart EventTime 为字符串", "[" + RawEvent("0", Quoted("GameStart"), Quoted(Number(StartTime))) + "," + wave + "]");
            RejectsEvents("错误类型：MinionsSpawning EventTime 为字符串", "[" + start + "," + RawEvent("1", Quoted("MinionsSpawning"), Quoted(Number(WaveTime))) + "]");
            RejectsEvents("错误类型：GameStart EventTime 为布尔", "[" + RawEvent("0", Quoted("GameStart"), "true") + "," + wave + "]");
            RejectsEvents("错误类型：MinionsSpawning EventTime 为 null", "[" + start + "," + RawEvent("1", Quoted("MinionsSpawning"), "null") + "]");

            string other = RawEvent("2", Quoted("GameEnd"), Number(50.1));
            RejectsEvents("额外事件：合法两事件后追加 GameEnd", "[" + start + "," + wave + "," + other + "]");
            RejectsEvents("额外事件：合法两事件前插入无关事件", "[" + other + "," + start + "," + wave + "]");

            RejectsEvents("事件数组为空", "[]");
            RejectsEvents("Event 为空对象", "[{}]");
            RejectsEvents("Events 为 null", "null");
            RejectsEvents("Events 为对象", "{}");
            RejectsEvents("事件不是对象", "[0]");
            string missingEvents = SessionChecks.TimedSample(FirstTime, 3).Replace("\"Events\":[]", "\"Other\":[]");
            Rejects("缺字段：响应没有 Events 字段", missingEvents, Wave(SecondTime, 3), Wave(ThirdTime, 3));
        }

        static void WaveMovement() {
            Rejects("出兵时刻变动：第二份变动后第三份又回到原值",
                WaveAt(FirstTime, 3, WaveTime), WaveAt(SecondTime, 3, 50.050), WaveAt(ThirdTime, 3, WaveTime));
            Rejects("出兵时刻变动：第三份变动",
                WaveAt(FirstTime, 3, WaveTime), WaveAt(SecondTime, 3, WaveTime), WaveAt(ThirdTime, 3, 50.048));
            Rejects("出兵时刻变动：三份各不相同",
                WaveAt(FirstTime, 3, 50.049), WaveAt(SecondTime, 3, 50.050), WaveAt(ThirdTime, 3, 50.051));
            Rejects("出兵时刻变动：第一份无出兵事件，后两份有",
                WithEvents(FirstTime, 3, "[" + StartEvent(StartTime) + "]"), Wave(SecondTime, 3), Wave(ThirdTime, 3));
            Rejects("出兵时刻变动：第三份缺少出兵事件",
                Wave(FirstTime, 3), Wave(SecondTime, 3), WithEvents(ThirdTime, 3, "[" + StartEvent(StartTime) + "]"));

            Rejects("出兵时刻下界外：49.999 不在 [50,51)",
                WaveAt(FirstTime, 3, 49.999), WaveAt(SecondTime, 3, 49.999), WaveAt(ThirdTime, 3, 49.999));
            Rejects("出兵时刻上界外：51.0 不在 [50,51)",
                WaveAt(51.0, 3, 51.0), WaveAt(51.3, 3, 51.0), WaveAt(51.6, 3, 51.0));
            Rejects("出兵时刻晚于当前 gameTime",
                WaveAt(FirstTime, 3, 50.201), WaveAt(SecondTime, 3, 50.201), WaveAt(ThirdTime, 3, 50.201));

            ConfirmsWithWave("出兵时刻下边界 50 可确认", FirstTime, SecondTime, ThirdTime, 50.0);
            ConfirmsWithWave("出兵时刻上边界 50.999 可确认", 51.0, 51.3, 51.6, 50.999);
            ConfirmsWithWave("出兵时刻等于当前 gameTime 可确认", FirstTime, SecondTime, ThirdTime, 50.2);
        }

        static void LevelConflicts() {
            RejectsLevels("等级冲突：第二份变 4 级", 3, 4, 3);
            RejectsLevels("等级冲突：第三份变 4 级", 3, 3, 4);
            RejectsLevels("等级冲突：第二份变 1 级", 3, 1, 3);
            RejectsLevels("等级冲突：第二份变 2 级", 3, 2, 3);
            RejectsLevels("等级冲突：三份都是 4 级", 4, 4, 4);
            RejectsLevels("等级冲突：三份都是 1 级", 1, 1, 1);

            // 同一响应里两处本人等级不一致时，PlayerParser 会返回 null，不得当作出兵换局证据。
            Rejects("等级冲突：第二份 activePlayer.level 与 allPlayers.level 不一致",
                Wave(FirstTime, 3), WithActiveLevel(Wave(SecondTime, 3), "4"), Wave(ThirdTime, 3));
            Rejects("等级冲突：第一份 activePlayer.level 与 allPlayers.level 不一致",
                WithActiveLevel(Wave(FirstTime, 3), "4"), Wave(SecondTime, 3), Wave(ThirdTime, 3));
        }

        static void GapAndSpan() {
            foreach (long gap in new long[]{2001, 45000, 49949})
                RejectsAt("断流时长不足以打到出兵进度 " + gap, Wave(FirstTime, 3), PriorStamp + gap,
                    Wave(SecondTime, 3), PriorStamp + gap + 300, Wave(ThirdTime, 3), PriorStamp + gap + 600);
            RejectsAt("断流不足：恰好 2000ms 仍不足", Wave(FirstTime, 3), 3000, Wave(SecondTime, 3), 3300, Wave(ThirdTime, 3), 3600);
            RejectsAt("断流不足：只有 1999ms", Wave(FirstTime, 3), 2999, Wave(SecondTime, 3), 3299, Wave(ThirdTime, 3), 3599);
            RejectsAt("断流不足：三份已跨 600ms 但首次距上次只 1500ms",
                Wave(FirstTime, 3), 2500, Wave(SecondTime, 3), 2800, Wave(ThirdTime, 3), 3100);
            RejectsAt("跨度不足：三次只跨 499ms", Wave(FirstTime, 3), 121001, Wave(SecondTime, 3), 121301, Wave(ThirdTime, 3), 121500);
            RejectsAt("跨度不足：三次只跨 249ms", Wave(FirstTime, 3), 121001, Wave(SecondTime, 3), 121101, Wave(ThirdTime, 3), 121250);

            string old;
            var seq = Seed(out old);
            Check(seq.Read(Wave(FirstTime, 3), FirstStamp) == null, "跨度边界：第一份不得换局");
            Check(seq.Read(Wave(SecondTime, 3), SecondStamp) == null, "跨度边界：第二份不得换局");
            var p = seq.Read(Wave(ThirdTime, 3), 121501);
            Check(p != null && p.Session != old && seq.RestartedAt == 121501, "跨度边界：三次跨度刚好 500ms 应确认");
        }

        static void InvalidHandoff() {
            string single = "[" + StartEvent(StartTime) + "]";
            foreach (double progress in new[] { 0.53, 7.5, 50.2, 50.4 }) {
                string old;
                var seq = Seed(out old);
                Check(seq.Read(WithEvents(progress, 3, single), FirstStamp) == null, "交接异常首份");
                for (int i = 0; i < 4; i++)
                    Check(seq.Read(Wave(FirstTime + i * .3, 3), SecondStamp + i * 300) == null,
                        "出兵时进度跳跃、停滞或倒退不得沿用换局资格 " + progress);
                Check(seq.RestartedAt == 0, "交接异常不得记录换局");
            }
        }

        // 出兵前后独立计数。前两份只有开局事件，后面仍需三份完整读数。
        static void WaveHandoff() {
            string old;
            var seq = Seed(out old);
            string single = "[" + StartEvent(StartTime) + "]";
            Check(seq.Read(WithEvents(49.6, 3, single), FirstStamp) == null, "交接：第一份单事件不得换局");
            Check(seq.Read(WithEvents(49.9, 3, single), SecondStamp) == null, "交接：第二份单事件不得换局");
            Check(seq.Read(Wave(50.2, 3), ThirdStamp) == null, "交接：首份双事件不得直接确认");
            Check(seq.Read(Wave(50.5, 3), 121901) == null, "交接：双事件第二份仍不够三次新确认");
            var p = seq.Read(Wave(50.8, 3), 122201);
            Check(p != null && p.Session != old && p.Level == 3, "交接：出现双事件后需三份连续新证据才确认");
            Check(seq.RestartedAt == 122201, "交接：换局时刻应为双事件第三份时间戳");
        }

        internal static void Run() {
            Baseline();
            SameGameReconnect();
            EventShape();
            WaveMovement();
            LevelConflicts();
            GapAndSpan();
            WaveHandoff();
            InvalidHandoff();
        }
    }
}
