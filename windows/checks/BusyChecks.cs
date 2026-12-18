using System;
using System.Drawing;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class BusyChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("连续提交：" + message);
        }

        internal static void Run() {
            var playing = SessionChecks.TimedSample(400,9);
            var later = SessionChecks.TimedSample(400.1,9);
            var bought = later.Replace("\"items\":[]", "\"items\":[{\"slot\":0,\"itemID\":3084}]");
            Check(bought != later, "购买样本缺少物品");
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Bounds = new Rectangle(-24000,-23000,1440,810) })
            using (var shop = RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var open = SessionChecks.Compose(owner.ClientSize,shop,one))
            using (var closed = SessionChecks.Compose(owner.ClientSize,null,one)) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "宿主必须离屏");
                owner.Show();
                foreach (bool busy in new[] { true, false }) {
                    Scenario(owner,playing,open,"关店",later,closed,busy);
                    Scenario(owner,playing,open,"购买装备",bought,open,busy);
                }
                Scenario(owner,playing,open,"无效响应","{}",open,true);
                Scenario(owner,playing,open,"换局加载",SessionChecks.TimedSample(.02,1),open,true);
                Scenario(owner,playing,open,"构筑不变",later,open,true,true);
                var ryze = SessionChecks.TimedSample(30,4,398).Replace("芮尔","瑞兹");
                Scenario(owner,ryze,open,"自然涨金",SessionChecks.TimedSample(30.1,4,399).Replace("芮尔","瑞兹"),open,true,true);
                Scenario(owner,ryze,open,"达到泪价格",SessionChecks.TimedSample(30.1,4,400).Replace("芮尔","瑞兹"),open,true);
                Restart(owner,open);
                Console.WriteLine("并发与空闲切换 9 组，跨局连续切换 1 组");
                owner.Close();
            }
        }

        // 前一局最后一次读图尚未提交，加载证据必须保留，图片本身不得排队。
        static void Restart(TestOwner owner, Bitmap open) {
            long now = 0;
            using (var header = RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎",
                "金色刷新2次|刷新0次|刷新0次",""))
            using (var zero = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var cards = SessionChecks.Compose(owner.ClientSize,header,zero))
            using (var host = new SessionHost(owner,null,() => now)) {
                string old = SessionChecks.TimedSample(400,9), next = SessionChecks.TimedSample(.02,1);
                Action<string,Bitmap,int> step = (json,scene,count) => {
                    now += 100;
                    Check(host.SubmitTimed(json,scene,1f,now,now),"换局时未接收新画布");
                    SessionChecks.Drain(host);
                    Check((host.Current==null ? 0 : host.Current.Tips.Length)==count && host.Visible==(count>0),
                        "换局过程中展示错误 " + now);
                };
                step(old,open,0); step(old,open,1);
                now += 100;
                Check(host.SubmitTimed(old,open,1f,now,now),"旧局末帧未接收");
                now += 3000;
                Check(!host.SubmitTimed(next,cards,1f,now,now) && !host.Visible,"加载期未撤回");
                SessionChecks.Drain(host);
                Check(!host.Visible,"末帧覆盖新局");
                step(next,cards,0); step(next,cards,3);
                step(next,open,0); step(next,open,1);
                now += 100;
                Check(!host.SubmitTimed(old,open,1f,now,now) && !host.Visible,"跨局迟到响应");
            }
        }

        static void Scenario(TestOwner owner, string playing, Bitmap open, string name, string response,
            Bitmap scene, bool busy, bool keep = false) {
            long now = 0;
            string label = (busy ? "忙时" : "空闲时") + name;
            using (var host = new SessionHost(owner,null,() => now)) {
                Func<string,Bitmap,bool> submit = (json,canvas) => {
                    now += 100;
                    return host.SubmitTimed(json,canvas,1f,now,now);
                };
                for (int i = 0; i < 2; i++) {
                    Check(submit(playing,open), label + "未接收初始商店");
                    SessionChecks.Drain(host);
                }
                var original = host.Current;
                Check(host.Visible && original != null && original.Tips.Length == 1, label + "缺少初始建议");
                // 同一 UI 线程不处理消息，后台识别即使完成也还没有提交结果。
                if (busy) Check(submit(playing,open) && host.Busy && host.Visible && host.Current == original,
                    label + "同画面提交中断展示");
                Check(submit(response,scene) == !busy, label + "接收状态错误");
                Check(host.Visible == keep && host.Current == (keep ? original : null), label + "即时展示错误");
                SessionChecks.Drain(host);
                Check(host.Visible == keep && (host.Current != null) == keep, label + "回调后展示错误");
            }
        }
    }
}
