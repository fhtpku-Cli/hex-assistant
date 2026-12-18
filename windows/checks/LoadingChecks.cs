using System;
using System.Drawing;
using System.Windows.Forms;

namespace HexAssistant {
    // 只有接口响应、没有采样画面时的加载证据：只允许推进局次，不能借旧画面展示。
    internal static class LoadingChecks {
        sealed class Clock { internal long Now; }

        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("无画面加载：" + message);
        }

        internal static void Run() {
            var playing = SessionChecks.TimedSample(400,9);
            var loading = SessionChecks.TimedSample(.02,1);
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
                Bounds = new Rectangle(-24000,-23000,1440,810) })
            using (var cards = RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎",
                "金色刷新2次|刷新0次|刷新0次",""))
            using (var shop = RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var zero = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var oldScene = SessionChecks.Compose(owner.ClientSize,shop,one))
            using (var newScene = SessionChecks.Compose(owner.ClientSize,cards,zero)) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"宿主必须离屏");
                owner.Show();
                SwitchAfterSilence(owner,oldScene,newScene,playing,loading);
                MixedInputs(owner,oldScene,newScene,playing,loading);
                SameGameNextInput(owner,oldScene,playing,loading);
                BusyTaskCannotBackfill(owner,oldScene,playing,loading);
                InvalidStampsDoNotSwitch(owner,oldScene,playing,loading);
                SplitStart(owner,oldScene,newScene,playing);
                owner.Close();
                Console.WriteLine("无画面加载：静默双帧换局、同局恢复、忙时回填、图像先到、四类非法时钟共 8 组，另测 4 组开局中断");
            }
        }

        // 在两份原本合格的开局响应之间插入一份不合格画面。它必须中断换局确认。
        static void SplitStart(TestOwner owner, Bitmap oldScene, Bitmap newScene, string playing) {
            foreach (var kind in new[]{"偏差", "倒序", "未来", "缩放"}) {
                var clock = new Clock();
                using (var host = new SessionHost(owner,null,() => clock.Now)) {
                    ConfirmOld(host,oldScene,playing,clock);
                    Func<double,string> started = seconds => SessionChecks.TimedSample(seconds,3)
                        .Replace("\"Events\":[]", "\"Events\":[{\"EventName\":\"GameStart\",\"EventID\":0,\"EventTime\":0.02}]");
                    Check(!host.SubmitTimed(started(.5),newScene,1,clock.Now,clock.Now),kind+" 首条不得确认");
                    clock.Now+=100;
                    long image=clock.Now-(kind=="偏差" ? 251 : kind=="倒序" ? 101 : kind=="未来" ? -1 : 0);
                    Check(!host.SubmitTimed(started(.6),newScene,kind=="缩放" ? 0 : 1,clock.Now,image),kind+" 错帧须拒收");
                    clock.Now+=100;
                    Check(!host.SubmitTimed(started(.7),newScene,1,clock.Now,clock.Now),kind+" 不跨错帧确认");
                    Check(!host.Busy && !host.Visible,kind+" 不排队、不显示");
                    clock.Now+=100;
                    Check(host.SubmitTimed(playing,oldScene,1,clock.Now,clock.Now),kind+" 仍能接收上一局");
                    SessionChecks.Drain(host);
                }
            }
        }

        static void ConfirmOld(SessionHost host, Bitmap oldScene, string playing, Clock clock) {
            for (int i = 0; i < 2; i++) {
                clock.Now += 100;
                Check(host.SubmitTimed(playing,oldScene,1f,clock.Now,clock.Now),"旧局样本未接收");
                SessionChecks.Drain(host);
            }
            Check(host.Visible && host.Current != null && host.Current.Tips.Length == 1,"旧局未确认");
            clock.Now += 3000;
            host.Poll();
            Check(!host.Visible && host.Current == null,"长断流后未撤回旧局");
        }

        static void SwitchAfterSilence(TestOwner owner, Bitmap oldScene, Bitmap newScene,
            string playing, string loading) {
            var clock = new Clock();
            using (var host = new SessionHost(owner,null,() => clock.Now)) {
                ConfirmOld(host,oldScene,playing,clock);
                // 无效 dpi 与 imageMs 必须被忽略；第一份无图加载只建立证据，不换局。
                Check(!host.SubmitTimed(loading,null,float.NaN,clock.Now,-1),"首份无图加载不得接收画面");
                Check(!host.Visible && host.Current == null,"首份无图加载未立即撤回");
                Check(!host.Busy,"首份无图加载不应启动识别");
                clock.Now += 200;
                Check(!host.SubmitTimed(loading,null,-8f,clock.Now,long.MaxValue),"次份无图加载不得接收画面");
                Check(!host.Visible && host.Current == null,"次份无图加载未立即撤回");
                Check(!host.Busy,"无图换局不应启动识别");
                long evidence = clock.Now;
                // 旧截图配上新局响应，且 |imageMs-responseMs|=210<=250：仍不能用于新局。
                clock.Now += 150;
                Check(!host.SubmitTimed(loading,oldScene,1f,clock.Now,evidence-60),"跨局前旧画面被新局使用");
                Check(!host.Visible && host.Current == null,"旧画面被拒后仍有展示");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null,"旧画面被拒后迟到任务回填");
                // 被拒旧画面不能算新局第一帧。
                clock.Now += 100;
                Check(host.SubmitTimed(loading,newScene,1f,clock.Now,clock.Now),"新局第一帧未接收");
                Check(!host.Visible && host.Current == null,"新局第一帧提前展示");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null,"新局第一帧识别后提前展示");
                clock.Now += 100;
                Check(host.SubmitTimed(loading,newScene,1f,clock.Now,clock.Now),"新局第二帧未接收");
                SessionChecks.Drain(host);
                Check(host.Visible && host.Current != null && host.Current.Tips.Length == 3,"新局第二帧未显示三条强化建议");
                // 换局后，迟到的旧局响应和画面不能回来。
                clock.Now += 100;
                Check(!host.SubmitTimed(playing,oldScene,1f,clock.Now,clock.Now),"换局后迟到旧响应未拒绝");
                Check(!host.Visible && host.Current == null,"换局后迟到旧响应仍展示");
            }
        }

        static void MixedInputs(TestOwner owner, Bitmap oldScene, Bitmap newScene, string playing, string loading) {
            var clock = new Clock();
            using (var host = new SessionHost(owner,null,() => clock.Now)) {
                ConfirmOld(host,oldScene,playing,clock);
                Check(!host.SubmitTimed(loading,null,0,clock.Now,-1),"首份加载只读时钟");
                clock.Now += 150;
                Check(!host.SubmitTimed(loading,oldScene,1,clock.Now,clock.Now-50),"切局前 50 毫秒的画面不能参与识别");
                Check(!host.Busy && !host.Visible,"切局时不得排队旧图");
                for (int i=0;i<2;i++) {
                    clock.Now += 150;
                    Check(host.SubmitTimed(loading,newScene,1,clock.Now,clock.Now-50),"新局内图像先到应可接收");
                    SessionChecks.Drain(host);
                    Check(host.Visible==(i==1),"图像先到仍需两次确认");
                }
            }
        }

        static void SameGameNextInput(TestOwner owner, Bitmap oldScene, string playing, string loading) {
            var clock = new Clock();
            using (var host = new SessionHost(owner,null,() => clock.Now)) {
                for (int i = 0; i < 2; i++) {
                    clock.Now += 100;
                    Check(host.SubmitTimed(playing,oldScene,1f,clock.Now,clock.Now),"同局旧帧未接收");
                    SessionChecks.Drain(host);
                }
                Check(host.Visible && host.Current != null && host.Current.Tips.Length == 1,"同局旧局未确认");
                clock.Now += 50;
                Check(!host.SubmitTimed(loading,null,1f,clock.Now,-1),"短间隔无图加载不得接收画面");
                Check(!host.Visible && host.Current == null,"同局无图加载未立即撤回");
                Check(!host.Busy,"同局无图加载不应启动识别");
                // 无图响应在 250ms，下一张有效旧局画面在 240ms 采样、350ms 响应。
                // 它不早于上一张 200ms 的画面，不能因无图读秒而被判倒序。
                clock.Now += 100;
                Check(host.SubmitTimed(playing,oldScene,1f,clock.Now,clock.Now-110),"同局无图后有效非加载输入被拒");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null,"中断恢复第一帧提前出图");
                clock.Now += 100;
                Check(host.SubmitTimed(playing,oldScene,1f,clock.Now,clock.Now),"同局恢复第二帧未接收");
                SessionChecks.Drain(host);
                Check(host.Visible && host.Current != null && host.Current.Tips.Length == 1,"同局无图后未恢复原局识别");
            }
        }

        static void BusyTaskCannotBackfill(TestOwner owner, Bitmap oldScene, string playing, string loading) {
            var clock = new Clock();
            using (var host = new SessionHost(owner,null,() => clock.Now)) {
                for (int i = 0; i < 2; i++) {
                    clock.Now += 100;
                    Check(host.SubmitTimed(playing,oldScene,1f,clock.Now,clock.Now),"忙时前旧帧未接收");
                    SessionChecks.Drain(host);
                }
                Check(host.Visible && host.Current != null && host.Current.Tips.Length == 1,"忙时前旧局未确认");
                clock.Now += 100;
                Check(host.SubmitTimed(playing,oldScene,1f,clock.Now,clock.Now),"忙时旧帧未接收");
                Check(host.Busy && host.Visible,"未进入旧任务未提交状态");
                clock.Now += 100;
                Check(!host.SubmitTimed(loading,null,float.NaN,clock.Now,-7),"忙时无图加载不得接收画面");
                Check(!host.Visible && host.Current == null,"忙时无图加载未立即撤回");
                // now-sampled 仅 100ms，旧任务若未被丢弃仍可回填。
                SessionChecks.Drain(host);
                Check(!host.Busy && !host.Visible && host.Current == null,"忙时旧任务回填了无图加载后的展示");
            }
        }

        static void InvalidStampsDoNotSwitch(TestOwner owner, Bitmap oldScene, string playing, string loading) {
            for (int kind = 0; kind < 4; kind++) {
                string label = kind == 0 ? "重复时间戳" : kind == 1 ? "过期响应" : kind == 2 ? "未来响应" : "倒序响应";
                var clock = new Clock();
                using (var host = new SessionHost(owner,null,() => clock.Now)) {
                    ConfirmOld(host,oldScene,playing,clock);
                    if (kind == 0) {
                        Check(!host.SubmitTimed(loading,null,float.NaN,2800,-1), label + "的首份加载不得接收画面");
                        Check(!host.SubmitTimed(loading,null,float.NaN,2800,-1), label + "重复值不得确认换局");
                    } else if (kind == 1) {
                        Check(!host.SubmitTimed(loading,null,float.NaN,2300,-1), label + "不得接收画面");
                        Check(!host.SubmitTimed(loading,null,float.NaN,2800,-1), label + "后的首份有效加载仍不得确认换局");
                    } else if (kind == 2) {
                        Check(!host.SubmitTimed(loading,null,float.NaN,3300,-1), label + "不得接收画面");
                        clock.Now += 200;
                        Check(!host.SubmitTimed(loading,null,float.NaN,3350,-1), label + "后的首份有效加载仍不得确认换局");
                        clock.Now += 100;
                    } else {
                        Check(!host.SubmitTimed(loading,null,float.NaN,2800,-1), label + "的首份加载不得接收画面");
                        Check(!host.SubmitTimed(loading,null,float.NaN,2500,-1), label + "不得确认换局");
                    }
                    Check(!host.Visible && host.Current == null, label + "没有撤回展示");
                    // 仍在旧局时，400 秒的旧局响应应被宿主接收；若已换局会被迟到旧局规则拒绝。
                    Check(host.SubmitTimed(playing,oldScene,1f,clock.Now,clock.Now),label + "被用于拼接换局");
                    SessionChecks.Drain(host);
                }
            }
        }
    }
}
