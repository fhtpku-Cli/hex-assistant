using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    // 只走离线自绘画面与 SessionHost 公共入口：没有游戏窗口、网络、个人数据或真实时钟。
    internal static class AlternatingWindowChecks {
        const string Names3 = "火上浇油|循环往复|坦克引擎";
        const string Names4 = "火上浇油|循环往复|坦克引擎|吞噬灵魂";
        const string OtherNames3 = "火上浇油|循环往复|吞噬灵魂";
        const string Full3 = "金色刷新2次|刷新1次|刷新0次";
        const string MidMissing3 = "金色刷新2次|刷新次|刷新0次";
        const string FirstMissing3 = "金色刷新次|刷新1次|刷新0次";
        const string FirstPlain3 = "刷新次|刷新1次|刷新0次";
        const string LastMissing3 = "金色刷新2次|刷新1次|刷新次";
        const string ChangedFull3 = "金色刷新1次|刷新1次|刷新0次";
        const string Full4 = "金色刷新2次|刷新1次|刷新0次|刷新3次";
        const string MidMissing4 = "金色刷新2次|刷新次|刷新0次|刷新3次";
        const string Target3 = "左栏升阶找巨像的勇气，刷新余2次";
        const string Target4 = "第1栏升阶找巨像的勇气，刷新余2次";

        static void Require(bool ok, string msg) {
            if (!ok) throw new InvalidOperationException("交替次数窗口：" + msg);
        }

        static string Show<T>(T[] values) {
            return values == null ? "null" : "[" + String.Join(",", values.Select(v => v.ToString()).ToArray()) + "]";
        }

        static Bitmap Draw(Size size, string names, string controls) {
            int width = names.Split('|').Length * 320;
            using (var row = RegionReaderChecks.Draw(width, 380, 32, false, "选择强化", names, controls, ""))
            using (var owned = RegionReaderChecks.Draw(640, 120, 32, false, "已选强化0"))
                return SessionChecks.Compose(size, row, owned);
        }

        // 模拟时钟只在帧边界前进；Drain 的等待是 UI 线程取回异步识别结果，不是新的采样时间。
        sealed class Probe : IDisposable {
            internal readonly SessionHost Host;
            internal readonly string Json;
            internal long Now;
            internal int Reads;
            internal Snapshot Seen;
            Bitmap previousScene;
            string previousResponse;
            readonly int columns;

            internal Probe(TestOwner owner, string json, int cols) {
                Json = json;
                columns = cols;
                Host = new SessionHost(owner, Pools, delegate { return Now; });
            }

            string[][] Pools(Snapshot s) {
                Reads++;
                Seen = s;
                var pools = new string[columns][];
                pools[0] = new[] { "巨像的勇气" };
                return pools;
            }

            internal void Frame(Bitmap scene, string label) { Step(scene, Json, label, 80); }
            internal void Frame(Bitmap scene, long gap, string label) { Step(scene, Json, label, gap); }
            internal void FrameResponse(Bitmap scene, string response, string label) { Step(scene, response, label, 80); }

            void Step(Bitmap scene, string response, string label, long gap) {
                Now += gap;
                bool different = !ReferenceEquals(previousScene, scene) || !String.Equals(previousResponse, response);
                previousScene = scene;
                previousResponse = response;
                Require(Host.SubmitTimed(response, scene, 1, Now, Now), label + "：新帧未被接收");
                // 完全相同的重复帧是原规则的下一次确认，不要求先清掉已达成的建议。
                if (different)
                    Require(!Host.Visible && Host.Current == null, label + "：画面或响应变化后未立即撤回旧建议");
                SessionChecks.Drain(Host);
            }

            public void Dispose() { Host.Dispose(); }
        }

        static void StaysHidden(Probe p, int reads, string label) {
            Require(!p.Host.Visible, label + "：应保持静默隐藏");
            Require(p.Reads == reads, label + "：未确认时不应询问刷新池（读取 " + p.Reads + " 次）");
        }

        static void ExpectState(Probe p, int[] slots, bool[] canReroll, bool[] golden, string label) {
            var s = p.Seen;
            Require(s != null && s.Ready, label + "：Drain 后没有就绪快照");
            Require(s.Current.SlotRemaining != null && s.Current.SlotRemaining.SequenceEqual(slots),
                label + "：次数行应为 " + Show(slots) + "，实际 " + Show(s.Current.SlotRemaining));
            Require(s.Current.CanReroll != null && s.Current.CanReroll.SequenceEqual(canReroll),
                label + "：CanReroll 应为 " + Show(canReroll) + "，实际 " + Show(s.Current.CanReroll));
            Require(s.Current.Golden != null && s.Current.Golden.SequenceEqual(golden),
                label + "：Golden 应为 " + Show(golden) + "，实际 " + Show(s.Current.Golden));
        }

        static void ExpectAdvice(SessionHost host, string refresh, int tips, string label) {
            Require(host.Visible && host.Current != null, label + "：Drain 后应显示建议");
            Require(host.Current.Tips != null && host.Current.Tips.Length == tips, label + "：建议条数应为 " + tips);
            Require(host.Current.Refresh == refresh,
                label + "：建议应为 [" + refresh + "]，实际 [" + host.Current.Refresh + "]");
        }

        static void ThirdRejected(TestOwner owner, string label, Bitmap first, Bitmap second, Bitmap third, int cols) {
            using (var probe = new Probe(owner, SessionChecks.TimedSample(400, 9), cols)) {
                probe.Frame(first, label + " 首帧");
                StaysHidden(probe, 0, label + " 首帧");
                probe.Frame(second, label + " 次帧");
                StaysHidden(probe, 0, label + " 次帧");
                probe.Frame(third, label + " 第三帧");
                StaysHidden(probe, 0, label + " 第三帧");
            }
        }

        // A 为完整，B 为缺字。隐藏阶段不允许访问目标池，恢复时按本次状态重新查询。
        static void Cycle(TestOwner owner, int cols, int hole, string order, string expected) {
            var slots = cols==3 ? new[] {2,1,0} : new[] {2,1,0,3};
            var gold = slots.Select((v,i)=>i==0).ToArray();
            var names = cols==3 ? Names3 : Names4;
            var partial = cols==4 ? MidMissing4 : hole==0 ? FirstMissing3 : MidMissing3;
            using (var a=Draw(owner.ClientSize,names,cols==3 ? Full3 : Full4))
            using (var b=Draw(owner.ClientSize,names,partial))
            using (var p=new Probe(owner,SessionChecks.TimedSample(400,9),cols)) {
                int reads=0;
                for (int i=0; i<order.Length; i++) {
                    string label=cols+"选 "+order+" 第"+(i+1)+"帧";
                    p.Frame(order[i]=='A' ? a : b,label);
                    if (expected[i]=='-') { StaysHidden(p,reads,label); continue; }
                    Require(p.Reads==++reads,label+" 需要重新确认本轮目标");
                    var left=(int[])slots.Clone();
                    if (expected[i]=='B') left[hole]=-1;
                    ExpectState(p,left,left.Select(v=>v>0).ToArray(),gold,label);
                    ExpectAdvice(p.Host,left[0]<0 ? "" : cols==3 ? Target3 : Target4,cols,label);
                    Require((p.Host.Current.Tips[0].Label=="可刷新") == (left[0]>0),label+" 首栏刷新标签");
                }
            }
        }
        // 单栏 A-B-A 后已知次数从 2 改成 1，不应拿更早的 2 做三帧恢复。
        static void KnownCountChangedMidRun(TestOwner owner) {
            using (var full = Draw(owner.ClientSize, Names3, Full3))
            using (var part = Draw(owner.ClientSize, Names3, MidMissing3))
            using (var changed = Draw(owner.ClientSize, Names3, ChangedFull3))
            using (var probe = new Probe(owner, SessionChecks.TimedSample(400, 9), 3)) {
                probe.Frame(full, "中途改2为1：第1帧 A");
                probe.Frame(part, "中途改2为1：第2帧 B");
                probe.Frame(full, "中途改2为1：第3帧 A");
                Require(probe.Reads == 1, "中途改2为1：前置交替窗口未确认");
                probe.Frame(changed, "中途改2为1：第4帧");
                StaysHidden(probe, 1, "中途改2为1：已知次数变化后不得沿用窗口");
            }
        }

        // 已确认的 A-B-A 之后，同一栏换成另一个缺字位置；不得把两个部分读数拼起来。
        static void MissingColumnChangedMidRun(TestOwner owner) {
            using (var full = Draw(owner.ClientSize, Names3, Full3))
            using (var midPart = Draw(owner.ClientSize, Names3, MidMissing3))
            using (var lastPart = Draw(owner.ClientSize, Names3, LastMissing3))
            using (var probe = new Probe(owner, SessionChecks.TimedSample(400, 9), 3)) {
                probe.Frame(full, "换缺字栏：第1帧 A");
                probe.Frame(midPart, "换缺字栏：第2帧 B");
                probe.Frame(full, "换缺字栏：第3帧 A");
                Require(probe.Reads == 1, "换缺字栏：前置交替窗口未确认");
                probe.Frame(lastPart, "换缺字栏：第4帧");
                StaysHidden(probe, 1, "换缺字栏：缺字位置变化后不得三帧恢复");
            }
        }

        internal static void Run() {
            // 用现有自绘素材的同一像素字体与布局，只画到离屏 TestOwner。
            using (var owner = new TestOwner {
                FormBorderStyle = FormBorderStyle.None, Opacity = 0, StartPosition = FormStartPosition.Manual,
                ShowInTaskbar = false, Bounds = new Rectangle(-24000, -23000, 1280, 720)
            }) {
                Require(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "TestOwner 必须在虚拟屏幕之外");
                owner.Show();
                try {
                    Cycle(owner,3,1,"ABABAA","--BBBA");
                    Cycle(owner,4,1,"ABABAA","--BBBA");
                    Cycle(owner,3,0,"BABAA","--BBA");
                    Cycle(owner,3,1,"ABBAA","--B-A");
                    KnownCountChangedMidRun(owner);
                    MissingColumnChangedMidRun(owner);

                    using (var full = Draw(owner.ClientSize, Names3, Full3))
                    using (var part = Draw(owner.ClientSize, Names3, MidMissing3))
                    using (var firstPlain = Draw(owner.ClientSize, Names3, FirstPlain3))
                    using (var lastPart = Draw(owner.ClientSize, Names3, LastMissing3))
                    using (var changedNames = Draw(owner.ClientSize, OtherNames3, Full3)) {
                        ThirdRejected(owner, "升阶变成普通刷新", full, firstPlain, full, 3);
                        ThirdRejected(owner, "同一排候选或面板改变", full, part, changedNames, 3);
                        ThirdRejected(owner, "缺字栏不同的新序列", full, part, lastPart, 3);

                        string originalJson = SessionChecks.TimedSample(400, 9);
                        string otherLevelJson = SessionChecks.TimedSample(400, 10);
                        using (var probe = new Probe(owner, originalJson, 3)) {
                            probe.Frame(full, "人物变化首帧");
                            probe.Frame(part, "人物变化次帧");
                            probe.FrameResponse(full, otherLevelJson, "人物变化第三帧");
                            StaysHidden(probe, 0, "人物变化：等级改变后不得三帧恢复");
                        }

                        // 中断把已有配对清掉；同一排的第三帧不能续接旧 A-B。
                        using (var probe = new Probe(owner, originalJson, 3)) {
                            probe.Frame(full, "中断前 A");
                            probe.Frame(part, "中断前 B");
                            StaysHidden(probe, 0, "中断前 B");
                            probe.Host.Interrupt();
                            SessionChecks.Drain(probe.Host);
                            probe.Frame(full, "中断后第一帧 A");
                            StaysHidden(probe, 0, "中断后 A：不得续接旧的 A-B");
                            probe.Frame(part, "中断后第二帧 B");
                            StaysHidden(probe, 0, "中断后 B");
                            probe.Frame(full, "中断后第三帧 A");
                            Require(probe.Reads == 1, "中断后新的 A-B-A 未确认");
                            ExpectState(probe, new[] { 2, -1, 0 }, new[] { true, false, false }, new[] { true, false, false }, "中断后第三帧 A");
                            ExpectAdvice(probe.Host, Target3, 3, "中断后第三帧 A");
                        }

                        // 首尾相隔恰好 750ms 仍可确认；>750ms 时第三帧保持静默。
                        using (var probe = new Probe(owner, originalJson, 3)) {
                            probe.Frame(full, 100, "恰好750ms 第1帧");
                            StaysHidden(probe, 0, "恰好750ms 第1帧");
                            probe.Frame(part, 300, "恰好750ms 第2帧");
                            StaysHidden(probe, 0, "恰好750ms 第2帧");
                            probe.Frame(full, 450, "恰好750ms 第3帧");
                            Require(probe.Reads == 1, "首尾相隔 750ms 应确认三帧");
                            ExpectState(probe, new[] { 2, -1, 0 }, new[] { true, false, false }, new[] { true, false, false }, "恰好750ms 第3帧");
                            ExpectAdvice(probe.Host, Target3, 3, "恰好750ms 第3帧");
                        }
                        using (var probe = new Probe(owner, originalJson, 3)) {
                            probe.Frame(full, 100, "超过750ms 第1帧");
                            StaysHidden(probe, 0, "超过750ms 第1帧");
                            probe.Frame(part, 300, "超过750ms 第2帧");
                            StaysHidden(probe, 0, "超过750ms 第2帧");
                            probe.Frame(full, 500, "超过750ms 第3帧");
                            StaysHidden(probe, 0, "首尾相隔 800ms 不得恢复");
                        }
                    }
                } finally {
                    owner.Close();
                }
            }
            Console.WriteLine("交替次数窗口：三选/四选 A-B-A-B-A-A、首栏缺字 B-A-B-A-A、连续缺字原规则、反例、中断及750ms边界通过");
        }
    }
}
