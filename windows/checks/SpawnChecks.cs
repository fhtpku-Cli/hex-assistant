using System;
using System.Globalization;

namespace HexAssistant {
    // 仅用 SessionChecks.TimedSample 的离线自绘合成数据，直接单测 MatchSequence.Read 的开局事件判据。
    internal static class SpawnChecks {
        const long PriorStamp = 1000;
        const long FirstStamp = 3001;
        const long SecondStamp = 3331;
        const double FirstTime = 0.30;
        const double SecondTime = 0.62;

        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("开局事件：" + message);
        }

        static string Number(double value) {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        static string Quoted(string value) {
            return "\"" + value + "\"";
        }

        // 不读取任何文件或网络；只把 TimedSample 的空 events.Events 换成当前用例的事件数组。
        static string WithEvents(double seconds, int level, string events, string champion = "芮尔") {
            string json = SessionChecks.TimedSample(seconds, level);
            const string slot = "\"Events\":[]";
            Check(json.IndexOf(slot, StringComparison.Ordinal) >= 0, "合成样例缺少空 Events");
            json = json.Replace(slot, "\"Events\":" + events);
            if (champion != "芮尔") json = json.Replace("芮尔", champion);
            return json;
        }

        static string One(string id, string nameJson, string time) {
            return "[{\"EventID\":" + id + ",\"EventName\":" + nameJson + ",\"EventTime\":" + time + "}]";
        }

        static string StartEvent(double eventTime) {
            return One("0", Quoted("GameStart"), Number(eventTime));
        }

        static string Start(double seconds, int level, double eventTime, string champion = "芮尔") {
            return WithEvents(seconds, level, StartEvent(eventTime), champion);
        }

        // 上一局已接收进度由调用方给定；返回原局次用于“没有换局”的断言。
        static MatchSequence Previous(double progress, out string session) {
            var seq = new MatchSequence();
            var seed = seq.Read(SessionChecks.TimedSample(progress, 9), PriorStamp);
            Check(seed != null, "上一局种子采样必须可接收");
            session = seed.Session;
            return seq;
        }

        static Player Accepts(string label, string first, long firstStamp, string second, long secondStamp) {
            return AcceptsFrom(label, 20, first, firstStamp, second, secondStamp);
        }

        static Player AcceptsFrom(string label, double prior, string first, long firstStamp, string second, long secondStamp) {
            string session;
            var seq = Previous(prior, out session);
            Check(seq.Read(first, firstStamp) == null, label + "：第一份不得单独换局");
            var p = seq.Read(second, secondStamp);
            Check(p != null && p.Session != session, label + "：两份有效开局才应换局");
            return p;
        }

        static void Rejects(string label, string first, long firstStamp, string second, long secondStamp) {
            RejectsFrom(label, 20, first, firstStamp, second, secondStamp);
        }

        static void RejectsFrom(string label, double prior, string first, long firstStamp, string second, long secondStamp) {
            string session;
            var seq = Previous(prior, out session);
            Check(seq.Read(first, firstStamp) == null, label + "：第一份不得换局");
            var p = seq.Read(second, secondStamp);
            Check(p == null || p.Session == session, label + "：不得换局");
        }

        // 两份都用同一个事件数组的负例；时间与等级仍保持“若事件合法就会换局”的基线。
        static void RejectsEvents(string label, string events) {
            Rejects(label, WithEvents(FirstTime, 1, events), FirstStamp,
                WithEvents(SecondTime, 3, events), SecondStamp);
        }

        static void LateStart() {
            string old;
            var seq=Previous(60,out old);
            Check(seq.Read(Start(7,3,.1),14000)==null,"晚启动第一份");
            Check(seq.Read(Start(7.3,3,.1),14300)==null,"晚启动第二份");
            var confirmed=seq.Read(Start(7.6,3,.1),14600);
            Check(confirmed!=null && confirmed.Session!=old && seq.RestartedAt==14600,"时间与等级回退，三次相符后才确认");
            for (int n=0;n<12;n++) {
                seq=new MatchSequence();
                var initial=seq.Read(SessionChecks.TimedSample(n==0 ? 12 : 60,n==1 ? 3 : 9),1000);
                long begin=n==2 ? 3000 : 14000;
                Check(initial!=null && seq.Read(Start(7,3,.1),begin)==null,"晚启动反例第一份");
                string middle=Start(7.3,3,.1);
                if(n==3) middle=Start(7.3,3,.2);
                if(n==4) middle=Start(7.3,3,.1,"卡莎");
                if(n==5) middle=Start(7.3,4,.1);
                if(n==6) middle=Start(7.3,1,.1);
                if(n==7) middle=SessionChecks.TimedSample(7.3,3);
                if(n==8) middle=Start(7.59,3,.1);
                if(n==9) middle=Start(7,3,.1);
                Check(seq.Read(middle,begin+300)==null,"晚启动反例第二份");
                long end=begin+(n==10 ? 1051 : n==11 ? 490 : 600);
                Check(seq.Read(Start(7.6,3,.1),end)==null,"晚启动冲突仍需静默 "+n);
            }
        }

        static void CatchUp() {
            string old;
            var seq=Previous(20,out old);
            for (int i=0;i<16;i++) {
                var sample=SessionChecks.TimedSample(6+i,3);
                Check(seq.Read(sample,4000+i*1000)==null,"错过整段开局后追平不得复用旧局");
            }
            Check(seq.Read(Start(.3,1,.1),23000)==null,"隔局后先等待");
            var fresh=seq.Read(Start(.6,3,.1),23300);
            Check(fresh!=null && fresh.Session!=old,"新的完整开局可清除冲突");
            seq=Previous(20,out old);
            Check(seq.Read(SessionChecks.TimedSample(6,3),4000)==null,"过期进度不采纳");
            Check(seq.Read(SessionChecks.TimedSample(19.9,9),6000)==null,"轻微延迟不采纳");
            var same=seq.Read(SessionChecks.TimedSample(20.1,9),6200);
            Check(same!=null && same.Session==old,"两个不连续的晚到响应不应永久阻止同局恢复");
        }

        internal static void Run() {
            CatchUp();
            LateStart();
            string gameStart = StartEvent(0.1);

            // 正向：同/不同英雄，等级 1→3、1→1、3→3，以及各项数值边界。
            var opened = Accepts("同英雄有效开局对", Start(FirstTime, 1, 0.1), FirstStamp, Start(SecondTime, 3, 0.1), SecondStamp);
            Check(opened.Level == 3, "新局应返回第二份开局样本");
            var other = Accepts("不同英雄有效开局对", Start(FirstTime, 1, 0.1, "卡莎"), FirstStamp,
                Start(SecondTime, 3, 0.1, "卡莎"), SecondStamp);
            Check(other.Champion == GameData.Heroes["卡莎"].Alias, "不同英雄新局应返回本对局的英雄");
            AcceptsFrom("上一局进度正好 10 秒", 10, Start(FirstTime, 1, 0.1), FirstStamp, Start(SecondTime, 3, 0.1), SecondStamp);
            Accepts("采样间隔最小 1ms", Start(1, 1, 0.5), 3001, Start(1.001, 1, 0.5), 3002);
            Accepts("采样间隔最大 750ms", Start(1, 1, 0.5), 3001, Start(1.75, 3, 0.5), 3751);
            Accepts("进度增量比采样间隔快 250ms 的边界", Start(1, 1, 0.5), 3001, Start(1.45, 3, 0.5), 3201);
            Accepts("进度增量比采样间隔慢 250ms 的边界", Start(1, 1, 0.5), 3001, Start(1.05, 3, 0.5), 3301);
            Accepts("两份进度允许从 0 秒起点严格递增", Start(0, 1, 0), 3001, Start(0.0005, 1, 0), 3002);
            Rejects("前局结束仅两秒，新局不足五秒", Start(4.9, 3, 0.5), 3001, Start(5, 3, 0.5), 3101);
            Accepts("第二份进度可为 5 秒", Start(4.9, 3, 0.5), 13001, Start(5, 3, 0.5), 13101);
            Accepts("EventTime 可取 0.999", Start(1, 1, 0.999), 3001, Start(1.1, 3, 0.999), 3101);
            Accepts("EventTime 等于 gameTime 可接受", Start(0.3, 1, 0.3), FirstStamp, Start(0.62, 3, 0.3), SecondStamp);
            Accepts("EventTime 整数与小数写法数值相等可接受",
                WithEvents(0.3, 1, One("0", Quoted("GameStart"), "0")), FirstStamp,
                WithEvents(0.62, 3, One("0", Quoted("GameStart"), "0.0")), SecondStamp);

            // 上一局进度门槛与断流门槛。
            RejectsFrom("上一局进度不足 10 秒", 9.99, Start(FirstTime, 1, 0.1), FirstStamp, Start(SecondTime, 3, 0.1), SecondStamp);
            Rejects("断流恰好 2000ms 不算超过", Start(FirstTime, 1, 0.1), 3000, Start(SecondTime, 3, 0.1), 3330);
            Rejects("断流不足 2000ms", Start(FirstTime, 1, 0.1), 2999, Start(SecondTime, 3, 0.1), 3329);

            // 采样间隔与两份进度本身的边界。
            Rejects("同一时间戳不能算第二份", Start(FirstTime, 1, 0.1), FirstStamp, Start(SecondTime, 3, 0.1), FirstStamp);
            Rejects("采样间隔 751ms 超出上限", Start(1, 1, 0.5), 3001, Start(1.751, 3, 0.5), 3752);
            Rejects("第二份进度未严格递增", Start(FirstTime, 1, 0.1), 3001, Start(FirstTime, 1, 0.1), 3100);
            Rejects("同局首 5 秒回退且进度倒退", Start(2.5, 3, 0.5), 3001, Start(2, 3, 0.5), 3331);
            Rejects("第一份进度为负", Start(-0.01, 1, 0), 3001, Start(0.3, 1, 0), 3101);
            Rejects("第二份进度超过 5 秒", Start(4.9, 3, 0.5), 13001, Start(5.01, 3, 0.5), 13101);
            Rejects("第一份进度超过 5 秒", Start(5.01, 3, 0.5), 13001, Start(5.02, 3, 0.5), 13101);
            Rejects("进度增量比采样间隔快 251ms", Start(1, 1, 0.5), 3001, Start(1.451, 3, 0.5), 3201);
            Rejects("进度增量比采样间隔慢 251ms", Start(1, 1, 0.5), 3001, Start(1.049, 3, 0.5), 3301);

            // 正常断线和同局早期回退没有完整开局证据时不得换局。
            string session;
            var disconnect = Previous(20, out session);
            var resumed = disconnect.Read(SessionChecks.TimedSample(21, 9), 4000);
            Check(resumed != null && resumed.Session == session, "正常断线后继续推进不得换局");
            Rejects("断线后首 5 秒回退但无事件", WithEvents(2, 3, "[]"), 3001, WithEvents(2.2, 3, "[]"), 3201);
            Rejects("只有第一份是有效开局事件", Start(0.3, 1, 0.1), 3001, WithEvents(0.62, 3, "[]"), 3331);
            Rejects("第一份加载态不能与第二份事件拼成开局对", WithEvents(0.3, 1, "[]"), 3001, Start(0.62, 3, 0.1), 3331);

            // 事件结构、字段类型、精确取值与跨样本一致性。
            RejectsEvents("两份都没有事件", "[]");
            string eventBody=gameStart.Substring(1,gameStart.Length-2);
            RejectsEvents("同时有两个事件", "[" + eventBody + "," + eventBody + "]");
            RejectsEvents("事件数组只有一个空对象", "[{}]");
            Rejects("Events 为 null", WithEvents(FirstTime, 1, "null"), FirstStamp, WithEvents(SecondTime, 3, "null"), SecondStamp);
            RejectsEvents("EventID 不是整型 0", One("0.0", Quoted("GameStart"), "0.1"));
            RejectsEvents("EventID 为字符串 0", One("\"0\"", Quoted("GameStart"), "0.1"));
            RejectsEvents("EventID 非零", One("1", Quoted("GameStart"), "0.1"));
            RejectsEvents("EventID 为小数", One("0.5", Quoted("GameStart"), "0.1"));
            RejectsEvents("缺少 EventID", "[{\"EventName\":\"GameStart\",\"EventTime\":0.1}]");
            RejectsEvents("EventName 大小写不精确", One("0", Quoted("gamestart"), "0.1"));
            RejectsEvents("EventName 带尾空格", One("0", Quoted("GameStart "), "0.1"));
            RejectsEvents("EventName 带前后缀", One("0", Quoted("GameStartEvent"), "0.1"));
            RejectsEvents("EventName 非字符串", One("0", "null", "0.1"));
            RejectsEvents("缺少 EventName", "[{\"EventID\":0,\"EventTime\":0.1}]");
            RejectsEvents("EventTime 为负", One("0", Quoted("GameStart"), "-0.01"));
            RejectsEvents("EventTime 取 1 超出 [0,1)", One("0", Quoted("GameStart"), "1"));
            RejectsEvents("EventTime 大于 1", One("0", Quoted("GameStart"), "1.5"));
            RejectsEvents("EventTime 为字符串", One("0", Quoted("GameStart"), "\"0.1\""));
            RejectsEvents("EventTime 为 null", One("0", Quoted("GameStart"), "null"));
            RejectsEvents("缺少 EventTime", "[{\"EventID\":0,\"EventName\":\"GameStart\"}]");
            RejectsEvents("EventTime 晚于第一份 gameTime", One("0", Quoted("GameStart"), "0.5"));
            Rejects("两份 EventTime 数值不同", Start(FirstTime, 1, 0.1), FirstStamp, Start(SecondTime, 3, 0.11), SecondStamp);
            Rejects("第二份 EventID 与第一份不同", Start(FirstTime, 1, 0.1), FirstStamp,
                WithEvents(SecondTime, 3, One("1", Quoted("GameStart"), "0.1")), SecondStamp);
            Rejects("第二份 EventName 与第一份不同", Start(FirstTime, 1, 0.1), FirstStamp,
                WithEvents(SecondTime, 3, One("0", Quoted("GameStart "), "0.1")), SecondStamp);

            // 等级、英雄与时间戳顺序。
            Rejects("等级 4 不属于开局", Start(.3,3,.1), FirstStamp, Start(.62,4,.1), SecondStamp);
            Rejects("等级 2 不在 1 或 3 内", Start(0.3, 2, 0.1), 3001, Start(0.62, 2, 0.1), 3331);
            Rejects("第二份等级 2 不在 1 或 3 内", Start(0.3, 1, 0.1), 3001, Start(0.62, 2, 0.1), 3331);
            Rejects("等级 3 后倒退到 1", Start(0.3, 3, 0.1), 3001, Start(0.62, 1, 0.1), 3331);
            Rejects("两份采样英雄不同", Start(0.3, 1, 0.1, "芮尔"), 3001, Start(0.62, 3, 0.1, "卡莎"), 3331);
            Rejects("第二份时间戳早于第一份", Start(0.3, 1, 0.1), 3001, Start(0.62, 3, 0.1), 3000);
            Rejects("第一份时间戳早于上一局采样", Start(0.3, 1, 0.1), 999, Start(0.62, 3, 0.1), 3001);
            Rejects("第一份时间戳等于上一局采样", Start(0.3, 1, 0.1), 1000, Start(0.62, 3, 0.1), 3001);

            // 确认新局后，再收到同一份读数不能再次换局。
            string before;
            var duplicateSeq = Previous(20, out before);
            Check(duplicateSeq.Read(Start(FirstTime, 1, 0.1), FirstStamp) == null, "重复确认前：第一份不得换局");
            var firstOpen = duplicateSeq.Read(Start(SecondTime, 3, 0.1), SecondStamp);
            Check(firstOpen != null && firstOpen.Session != before, "重复确认前：先确认新局");
            var duplicate = duplicateSeq.Read(Start(SecondTime, 3, 0.1), SecondStamp + 100);
            Check(duplicate == null || duplicate.Session == firstOpen.Session, "确认新局后重复同一读数不得再次换局");
        }
    }
}
