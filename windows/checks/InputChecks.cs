using System;
using System.Drawing;
using System.Windows.Forms;

namespace HexAssistant {
    // 两路输入分开到达时的离线回归。所有可见性基准都由正常响应和自绘画面建立，不假定具体推荐。
    internal static class InputChecks {
        sealed class Clock { internal long Now; }

        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("输入配对：" + message);
        }

        // 两份各自独立的响应配两张递增的新画面，建立可见基准。
        static void Establish(SessionHost host, SessionInput input, Clock clock, string json, Bitmap scene) {
            for (int i = 0; i < 2; i++) {
                clock.Now += 100;
                input.Response(json, clock.Now);
                Check(input.Frame(scene, 1f, clock.Now), "正常输入第 " + (i + 1) + " 帧未接收");
                SessionChecks.Drain(host);
                if (i == 0) Check(!host.Visible && host.Current == null, "正常输入首帧提前显示");
            }
            Check(host.Visible && host.Current != null, "正常输入未建立可见基准");
        }

        static void FirstNeedsTwoResponses(TestOwner owner, string json, Bitmap shop) {
            var clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, clock.Now);
                Check(!host.Busy && !host.Visible && host.Current == null, "响应尚未配帧就启动或显示");
                Check(input.Frame(shop, 1f, clock.Now), "首份独立响应未配帧");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, "首份响应就显示建议");

                clock.Now += 100;
                input.Response(json, clock.Now);
                Check(input.Frame(shop, 1f, clock.Now), "第二份独立响应未配帧");
                SessionChecks.Drain(host);
                Check(host.Visible && host.Current != null, "两份独立响应后仍未显示");
            }
        }

        static void OneResponseCannotConfirmTwice(TestOwner owner, string json, Bitmap shop) {
            var clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, 1000);
                Check(input.Frame(shop, 1f, 1000), "首份响应未接收");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, "首份响应提前显示");

                clock.Now = 1100;
                Check(!input.Frame(shop, 1f, 1100), "无新响应时把同一份响应再次消费");
                Check(!host.Visible && host.Current == null, "重复消费同一响应后出现建议");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, "无新响应的同画面帧充当了确认");

                clock.Now = 1200;
                input.Response(json, 1200);
                Check(input.Frame(shop, 1f, 1200), "第三份新响应未接收");
                SessionChecks.Drain(host);
                Check(host.Visible && host.Current != null, "一次响应被认两次，或同画面无响应帧破坏了首帧证据");
            }
        }

        static void ShopCloseAndReopen(TestOwner owner, string json, Bitmap shop, Bitmap closed) {
            var clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                Establish(host, input, clock, json, shop);
                long oldFrameStamp = clock.Now;

                clock.Now += 100;
                Check(!input.Frame(closed, 1f, clock.Now), "无新响应的关店帧被当成有效确认");
                Check(!host.Visible && host.Current == null, "关店未同步撤回");
                Check(!host.Busy, "无新响应的关店帧启动了识别");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, "关店后迟到任务回填");

                clock.Now += 100;
                input.Response(json, clock.Now);
                Check(!input.Frame(shop, 1f, oldFrameStamp), "重开复用了关店前的旧帧");
                Check(!host.Visible && host.Current == null, "复用旧帧后出现建议");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, "旧帧被拒后仍由迟到任务回填");

                clock.Now += 100;
                input.Response(json, clock.Now);
                Check(input.Frame(shop, 1f, clock.Now), "重开的第一张新画面未接收");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, "重开仅一张新帧就沿用了关店前证据");

                clock.Now += 100;
                input.Response(json, clock.Now);
                Check(input.Frame(shop, 1f, clock.Now), "重开的第二份新响应未接收");
                SessionChecks.Drain(host);
                Check(host.Visible && host.Current != null, "两份新的响应和画面未重新显示");
            }
        }

        static void SameFrameKeepsWithoutRenewing(TestOwner owner, string json, Bitmap shop) {
            var clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                Establish(host, input, clock, json, shop);
                long shownStamp = clock.Now;
                var held = host.Current;

                clock.Now = shownStamp + 300;
                Check(!input.Frame(shop, 1f, clock.Now), "无新响应的同画面帧不应被接收");
                Check(host.Visible && host.Current == held, "无新响应的同画面帧未保持原建议");
                SessionChecks.Drain(host);
                Check(host.Visible && host.Current == held, "同画面帧处理后建议消失");

                clock.Now = shownStamp + 750;
                host.Poll();
                Check(host.Visible, "同画面帧让原有效期提前结束");
                clock.Now = shownStamp + 751;
                host.Poll();
                Check(!host.Visible && host.Current == null, "无新响应的同画面帧给旧建议续期");
            }
        }

        static void CardChangeWithdrawsWithoutResponse(TestOwner owner, string json, Bitmap cards, Bitmap changedCards) {
            var clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                Establish(host, input, clock, json, cards);

                clock.Now += 100;
                Check(!input.Frame(changedCards, 1f, clock.Now), "无新响应的换卡帧被接收");
                Check(!host.Visible && host.Current == null, "换卡未同步撤回旧建议");
                Check(!host.Busy, "无新响应的换卡帧启动了识别");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, "换卡后迟到任务回填");
            }
        }

        static void NullImageWithdrawsImmediately(TestOwner owner, string json, Bitmap shop) {
            var clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                Establish(host, input, clock, json, shop);

                clock.Now += 100;
                input.Response(json, clock.Now);
                Check(!input.Frame(null, 1f, clock.Now), "null 画面被当成有效帧");
                Check(!host.Visible && host.Current == null, "null 画面未立即撤回");
                Check(!host.Busy, "null 画面启动了识别");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, "null 画面后迟到任务回填");

                clock.Now += 100;
                input.Response(json, clock.Now);
                Check(input.Frame(shop, 1f, clock.Now), "null 之后的新响应未接收");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, "null 之后的单张新帧充当了确认");

                clock.Now += 100;
                input.Response(json, clock.Now);
                Check(input.Frame(shop, 1f, clock.Now), "null 之后第二份新响应未接收");
                SessionChecks.Drain(host);
                Check(host.Visible && host.Current != null, "null 撤回后未能重新由两份输入显示");
            }
        }

        static void BoundaryAndOrdering(TestOwner owner, string json, Bitmap shop) {
            var clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, 1000);
                clock.Now = 1250;
                Check(input.Frame(shop, 1f, 1250), "画面晚于响应恰好 250ms 被拒");
                SessionChecks.Drain(host);
            }

            clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, 1000);
                clock.Now = 1251;
                Check(!input.Frame(shop, 1f, 1251), "画面晚于响应超过 250ms 仍被接收");
                Check(!host.Visible && host.Current == null, "超过 250ms 后仍有展示");
                SessionChecks.Drain(host);
            }

            clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, 1000);
                Check(!input.Frame(shop, 1f, 999), "画面时间早于响应仍被接收");
                Check(!host.Visible && host.Current == null, "倒序画面后仍有展示");
                SessionChecks.Drain(host);
            }

            clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, 1000);
                Check(!input.Frame(shop, 1f, 1001), "画面时间超过 host.Now 仍被接收");
                Check(!host.Visible && host.Current == null, "未来画面后仍有展示");
                SessionChecks.Drain(host);
            }

            clock = new Clock { Now = 1750 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, 1000);
                Check(input.Frame(shop, 1f, 1000), "到达时恰好 750ms 的响应被提前作废");
                SessionChecks.Drain(host);
            }

            clock = new Clock { Now = 1751 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, 1000);
                Check(!input.Frame(shop, 1f, 1000), "到达时超过 750ms 的响应仍被接收");
                Check(!host.Visible && host.Current == null, "过期响应后仍有展示");
                SessionChecks.Drain(host);
            }

            clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, 1000);
                clock.Now = 1751;
                Check(!input.Frame(shop, 1f, 1000), "超过 750ms 的画面仍被接收");
                Check(!host.Visible && host.Current == null, "过期画面后仍有展示");
                SessionChecks.Drain(host);
            }
        }

        static void BadResponseInvalidatesPending(TestOwner owner, string json, Bitmap shop) {
            for (int kind = 0; kind < 6; kind++) {
                string label = kind == 0 ? "重复时间戳" : kind == 1 ? "倒序时间戳" : kind == 2 ? "空字符串" :
                    kind == 3 ? "null" : kind == 4 ? "纯空白" : "未来时间戳";
                var clock = new Clock { Now = 2000 };
                using (var host = new SessionHost(owner, null, () => clock.Now))
                using (var input = new SessionInput(host)) {
                    input.Response(json, 2000);
                    clock.Now = 2050;
                    if (kind == 0) input.Response(json, 2000);
                    else if (kind == 1) input.Response(json, 1999);
                    else if (kind == 2) input.Response("", 2030);
                    else if (kind == 3) input.Response(null, 2030);
                    else if (kind == 4) input.Response("   ", 2030);
                    else input.Response(json, 2060);

                    Check(!input.Frame(shop, 1f, 2050), label + "响应后仍留下可配对的缓存");
                    Check(!host.Visible && host.Current == null, label + "响应后仍出现展示");
                    SessionChecks.Drain(host);
                    Check(!host.Visible && host.Current == null, label + "响应后迟到任务回填");

                    clock.Now += 100;
                    input.Response(json, clock.Now);
                    Check(input.Frame(shop, 1f, clock.Now), label + "响应后正常输入无法恢复");
                    SessionChecks.Drain(host);
                }
            }

            // 已缓存的合格响应也必须被随后到达的过期响应作废。
            var expired = new Clock { Now = 3000 };
            using (var host = new SessionHost(owner, null, () => expired.Now))
            using (var input = new SessionInput(host)) {
                input.Response(json, 3000);
                expired.Now = 3100;
                input.Response(json, 2000);
                Check(!input.Frame(shop, 1f, 3100), "过期倒序响应到达后原缓存仍被配对");
                Check(!host.Visible && host.Current == null, "过期倒序响应作废缓存后仍有展示");
                SessionChecks.Drain(host);
            }
        }

        static void ChangedResponseWithdraws(TestOwner owner, string json, string changed, Bitmap shop, string reason) {
            Check(changed != json, reason + "样本与原响应相同");
            var clock = new Clock { Now = 1000 };
            using (var host = new SessionHost(owner, null, () => clock.Now))
            using (var input = new SessionInput(host)) {
                Establish(host, input, clock, json, shop);

                clock.Now += 100;
                input.Response(changed, clock.Now);
                Check(!host.Visible && host.Current == null, reason + "未在无新画面时立即撤回");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current == null, reason + "的响应后迟到任务回填旧建议");
            }
        }

        internal static void Run() {
            string json = SessionChecks.TimedSample(400, 9);
            string later = SessionChecks.TimedSample(400.1, 9);
            string bought = later.Replace("\"items\":[]", "\"items\":[{\"slot\":0,\"itemID\":3084}]");
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
                Bounds = new Rectangle(-24000, -23000, 1440, 810) })
            using (var shop = RegionReaderChecks.Draw(720, 300, 32, true, "装备商店", "", "出售|购买"))
            using (var one = RegionReaderChecks.Draw(640, 210, 32, false, "已选强化1", "火上浇油"))
            using (var zero = RegionReaderChecks.Draw(640, 120, 32, false, "已选强化0"))
            using (var cards = RegionReaderChecks.Draw(960, 380, 32, false, "选择强化", "火上浇油|循环往复|坦克引擎",
                "金色刷新2次|刷新0次|刷新0次", ""))
            using (var changed = RegionReaderChecks.Draw(960, 380, 32, false, "选择强化", "火上浇油|急救用具|坦克引擎",
                "金色刷新2次|刷新0次|刷新0次", ""))
            using (var shopScene = SessionChecks.Compose(owner.ClientSize, shop, one))
            using (var closedScene = SessionChecks.Compose(owner.ClientSize, null, one))
            using (var cardsScene = SessionChecks.Compose(owner.ClientSize, cards, zero))
            using (var changedScene = SessionChecks.Compose(owner.ClientSize, changed, zero)) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "宿主必须离屏");
                owner.Show();
                FirstNeedsTwoResponses(owner, json, shopScene);
                OneResponseCannotConfirmTwice(owner, json, shopScene);
                ShopCloseAndReopen(owner, json, shopScene, closedScene);
                SameFrameKeepsWithoutRenewing(owner, json, shopScene);
                CardChangeWithdrawsWithoutResponse(owner, json, cardsScene, changedScene);
                NullImageWithdrawsImmediately(owner, json, shopScene);
                BoundaryAndOrdering(owner, json, shopScene);
                BadResponseInvalidatesPending(owner, json, shopScene);
                ChangedResponseWithdraws(owner, json, bought, shopScene, "装备变化");
                string conflict=later.Replace("\"currentGold\"", "\"level\":18,\"currentGold\"");
                ChangedResponseWithdraws(owner, json, conflict, cardsScene, "本人等级冲突");
                owner.Close();
                Console.WriteLine("输入配对：双响应确认、单次消费、同画面保持不续期、无响应换卡/关店撤回、重开不复用旧帧、null 画面、装备变化、本人等级冲突及 250/750 毫秒与非法顺序全部通过");
            }
        }
    }
}
