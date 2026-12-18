using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class HistoryBusyChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("已选变化：" + message);
        }

        internal static void Icons() {
            int count=GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct().Count();
            int total=0;
            foreach (int size in new[]{30,60,90}) for (int slot=0;slot<5;slot++) {
                var samples=new CardChanges[count+2];
                var tiles=Enumerable.Range(1,slot+1).ToArray();
                for (int i=0;i<samples.Length;i++) {
                    tiles[slot]=i<=count ? i : OpeningStream.AvailableTile;
                    using (var panel=GridChecks.Panel(size,tiles)) {
                        var area=new Rectangle(Point.Empty,panel.Size);
                        samples[i]=new CardChanges(panel,new[]{area},true);
                        for (int j=0;j<i;j++) {
                            if (!samples[i].Differs(samples[j])) throw new InvalidOperationException(
                                String.Format("已选区未检出变化 {0}px 第{1}格 图案{2}与{3}",size,slot+1,i,j));
                            total++;
                        }
                    }
                }
            }
            Console.WriteLine("已选图案变化 {0} 对，含空槽、待选、五个位置与三档尺寸",total);
        }

        internal static void Run() {
            var ids = GameData.Augments.Values.Select(a => a.SmallIcon).Distinct()
                .Select((key,i) => new { key, id=i+1 }).ToDictionary(x => x.key,x => x.id);
            var grid = new OwnedGrid(key => GridChecks.Tile(key=="" ? 0 : ids[key],60,false));
            Func<string,int> id = name => ids[GameData.Augments[name].SmallIcon];
            int one = id("吞噬灵魂"), other = id("火上浇油"), shared = id("吵闹鬼");
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Bounds = new Rectangle(-24000,-23000,1920,1080) }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "宿主必须离屏");
                owner.Show();
                using (var shop = new Bitmap(1920,1080))
                using (var cards = SeparateChecks.Draw(1920,1080,3,1,"缺名单"))
                using (var icons = GridChecks.Panel(60,one))
                using (var more = GridChecks.Panel(60,one,other))
                using (var extra = GridChecks.Panel(60,one,0,0,0,0,other))
                using (var faint = GridChecks.Panel(60,one))
                using (var swap = GridChecks.Panel(60,other))
                using (var same = GridChecks.Panel(60,shared))
                using (var proof = RegionReaderChecks.Draw(640,134,24,false,"已选强化1","吵闹鬼"))
                using (var conflict = RegionReaderChecks.Draw(640,134,24,false,"已选强化1","防护面纱"))
                using (var first = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","吞噬灵魂"))
                using (var replaced = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
                using (var both = RegionReaderChecks.Draw(640,210,32,false,"已选强化2","吞噬灵魂|火上浇油"))
                using (var badge = RegionReaderChecks.Draw(640,120,32,false,"已选数量1"))
                using (var changed = RegionReaderChecks.Draw(640,120,32,false,"已选数量2")) {
                    using (var g = Graphics.FromImage(shop))
                    using (var store = RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买")) {
                        g.Clear(Color.SlateGray);
                        g.DrawImageUnscaled(store,600,100);
                    }
                    // 与象牙底色的亮度差很小，不会触发通用文字边缘比较。
                    using (var g=Graphics.FromImage(faint)) g.FillRectangle(Brushes.Beige,153,81,60,60);
                    foreach (bool busy in new[]{true,false}) {
                        Scenario(owner,busy,"商店右下额外图案",shop,grid,icons,extra,recovery:icons);
                        Scenario(owner,busy,"商店右下浅色遮挡",shop,grid,icons,faint,recovery:icons);
                        Scenario(owner,busy,"商店新增图标",shop,grid,icons,more);
                        Scenario(owner,busy,"商店等量换图",shop,grid,icons,swap,recovery:more);
                        Scenario(owner,busy,"分栏同图换名",cards,grid,same,same,proof,conflict);
                        Scenario(owner,busy,"分栏丢失文字",cards,grid,same,same,proof,null);
                        Scenario(owner,busy,"商店原位换名",shop,null,first,replaced,recovery:both);
                        Scenario(owner,busy,"商店原位改数量",shop,null,badge,changed,recovery:both,seed:first);
                    }
                }
                owner.Close();
            }
            Console.WriteLine("已选变化：忙时与空闲各 8 组，检查即时撤回、冲突拒绝和追加恢复");
        }

        static Bitmap Draw(Bitmap basis, Bitmap owned, Bitmap proof) {
            var scene = (Bitmap)basis.Clone();
            using (var g = Graphics.FromImage(scene)) {
                g.DrawImageUnscaled(owned,30,scene.Height-owned.Height-26);
                if (proof!=null) g.DrawImageUnscaled(proof,1050,920);
            }
            return scene;
        }

        static void Scenario(TestOwner owner, bool busy, string label, Bitmap basis, OwnedGrid grid,
            Bitmap before, Bitmap after, Bitmap oldProof=null, Bitmap newProof=null, Bitmap recovery=null, Bitmap seed=null) {
            label += busy ? "（忙时）" : "（空闲）";
            long now = 0;
            string json = SessionChecks.TimedSample(400,9);
            using (var old = Draw(basis,before,oldProof))
            using (var next = Draw(basis,after,newProof))
            using (var host = new SessionHost(owner,null,() => now,null,grid)) {
                Func<Bitmap,bool> submit = scene => {
                    now += 100;
                    return host.SubmitTimed(json,scene,1f,now,now);
                };
                Action<string> hidden = stage => Check(!host.Visible && host.Current==null,label+stage);
                Action<Bitmap,bool> step = (scene,show) => {
                    Check(submit(scene),label+"未接收帧 "+now);
                    SessionChecks.Drain(host);
                    if (!show) hidden("提前展示或采用冲突名单 "+now);
                    else Check(host.Visible && host.Current!=null && host.Current.Tips.Length==(oldProof==null ? 1 : 3),
                        label+"未稳定展示 "+now);
                };
                // 单独的数量标记只能延续已确认的名单。
                if (seed!=null) using (var initial = Draw(basis,seed,null)) {
                    step(initial,false); step(initial,true);
                } else step(old,false);
                step(old,true);
                var original = host.Current;
                Check(submit(old) && host.Visible && host.Current==original,label+"原图闪烁");
                if (busy) {
                    Check(!submit(old) && host.Busy && host.Visible && host.Current==original,label+"忙时原图闪烁");
                } else {
                    SessionChecks.Drain(host);
                    Check(host.Visible && host.Current!=null,label+"原图回调撤下");
                }
                Check(submit(next)==!busy,label+"接收状态错误");
                hidden("提交返回时未撤回");
                SessionChecks.Drain(host);
                hidden(busy ? "旧任务恢复建议" : "变化首帧提前展示");
                if (busy) step(next,false);
                bool append = recovery==null && oldProof==null;
                step(next,append);
                if (recovery!=null) using (var valid = Draw(basis,recovery,null)) {
                    step(valid,false); step(valid,true);
                }
            }
        }
    }
}
