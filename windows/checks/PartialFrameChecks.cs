using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class PartialFrameChecks {
        static void Require(bool ok, string msg) {
            if (!ok) throw new InvalidOperationException("单栏次数缺失：" + msg);
        }

        const string Names = "火上浇油|循环往复|坦克引擎";
        internal static void Matrix() {
            // 同图二次识别只接受完整且与已知栏完全一致的结果。
            Func<int,int,int,bool,Frame> row = (a,b,c,gold) => new Frame {
                SlotRemaining = new[]{a,b,c}, Golden = new[]{gold,false,false},
                CanReroll = new[]{a>0,b>0,c>0} };
            var first = row(2,-1,0,true);
            Require(RegionReader.BetterControls(first,row(2,1,0,true)),"相符的完整读数未恢复");
            Require(!RegionReader.BetterControls(first,row(-1,1,0,true)),"拼接两次缺项");
            Require(!RegionReader.BetterControls(first,row(2,1,0,false)),"升阶标记冲突");
            Require(!RegionReader.BetterControls(first,row(1,1,0,true)),"已知次数被改写");
            Require(!RegionReader.BetterControls(first,new Frame { Remaining=1, CanReroll=new bool[3] }),"改成共用次数");
            var reader = new RegionReader();
            int total = 0;
            foreach (int cols in new[]{3,4}) foreach (int px in new[]{16,24,32,40})
            foreach (bool gold in new[]{false,true}) for (int i=0; i<cols; i++) {
                string names = Names + (cols == 4 ? "|急救用具" : "");
                string[] buttons = { "金色刷新2次", "刷新0次", "刷新0次", "刷新1次" };
                buttons[i] = gold ? "金色刷新次" : "刷新次";
                string controls = String.Join("|",buttons.Take(cols));
                using (var b = RegionReaderChecks.Draw(cols*10*px,380*px/32,px,false,"选择强化",names,controls,"")) {
                    int count;
                    var f = reader.Read(b,out count);
                    Require(f.Phase == Phase.Cards && count == -1 && String.Join("|",f.Names) == names &&
                        RegionReaderChecks.ExactPartial(f,controls), cols+"栏 "+px+"px "+controls);
                    total++;
                }
            }
            Console.WriteLine("逐栏数字缺失：完整核对 {0} 张",total);
            Covered(reader);
            AlternatingImages();
        }

        // 一处按钮数字隔帧消失。明确的目标放在第一栏，缺该栏时绝不能借另一帧的 2 次。
        static void AlternatingImages() {
            var engine = new Analysis();
            string json = AnalysisChecks.Sample("芮尔");
            long time=0;
            int frames=0, shown=0, swaps=0;
            Snapshot observed=null;
            engine.CardsConfirmed+=s=>observed=s;
            using (var empty = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            foreach (int cols in new[]{3,4}) foreach (int px in new[]{16,24,32,40})
            foreach (bool dark in new[]{false,true}) for (int slot=0;slot<cols;slot++) {
                string row=Names+(cols==4 ? "|急救用具" : "");
                var buttons=Enumerable.Repeat("刷新0次",cols).ToArray();
                buttons[0]="金色刷新2次";
                string full=String.Join("|",buttons);
                buttons[slot]=slot==0 ? "金色刷新次" : "刷新次";
                string label=cols+"栏 "+px+"px 深色="+dark+" 缺字栏="+(slot+1);
                using (var a=RegionReaderChecks.Draw(cols*10*px,380*px/32,px,dark,"选择强化",row,full,""))
                using (var b=RegionReaderChecks.Draw(cols*10*px,380*px/32,px,dark,"选择强化",row,String.Join("|",buttons),"")) {
                    engine.Reset();
                    for (int k=0;k<4;k++) {
                        frames++;
                        Placement placement;
                        observed=null;
                        int queries=0;
                        var advice=engine.Read(json,"隔帧",time+=100,new Size(1920,1080),1,k%2==0?a:b,
                            new Point(130,100),empty,null,out placement,s=>{
                                queries++;
                                var pool=new string[cols][];
                                pool[0]=new[]{"巨像的勇气"};
                                return pool;
                            });
                        int expect=k<2 ? 0 : cols;
                        Require(advice.Tips.Length==expect && placement.Strips.Length==expect,label+" 帧="+k);
                        if (k<2) { Require(observed==null && queries==0,label+" 过早询问刷新池"); continue; }
                        Require(queries==(slot==0 ? 0 : 1),label+" 查询与实际可刷栏不符");
                        shown++;
                        Require(observed!=null && observed.Current.SlotRemaining[slot]==-1 &&
                            !observed.Current.CanReroll[slot],label+" 误用缺字栏");
                        Require(String.Join("|",advice.Tips.Select(t=>t.Title))==row,label+" 候选串位");
                        if (slot==0) Require(advice.Refresh=="" && advice.Tips.All(t=>t.Label!="可刷新"),label+" 误报次数");
                        else {
                            Require(advice.Tips[0].Label=="可刷新" && advice.Refresh.Contains("巨像的勇气"),label+" 丢失明确目标");
                            swaps++;
                        }
                    }
                }
            }
            Console.WriteLine("交替缺字：自绘={0} 恢复={1} 有独立目标={2}",frames,shown,swaps);
        }

        // 用同位置的 2 和 8 定位数字，擦掉数字时保留字间距，再对照左右各多遮一个像素。
        static void Covered(RegionReader reader) {
            int exact = 0, wider = 0, hidden = 0, namesOnly = 0;
            foreach (int px in new[]{16,24,32,40}) foreach (bool dark in new[]{true,false})
            foreach (bool gold in new[]{false,true}) foreach (int n in new[]{3,4}) for (int i=0; i<n; i++) {
                string names = Names + (n == 4 ? "|急救用具" : "");
                string[] buttons = { "刷新1次", "刷新2次", "刷新0次", "刷新3次" };
                buttons[i] = gold ? "金色刷新2次" : "刷新2次";
                string row = String.Join("|",buttons.Take(n));
                buttons[i] = buttons[i].Replace("2","8");
                using (var first = RegionReaderChecks.Draw(px*10*n,px*12,px,dark,"选择强化",names,row,""))
                using (var other = RegionReaderChecks.Draw(px*10*n,px*12,px,dark,"选择强化",names,String.Join("|",buttons.Take(n)),"")) {
                    int left = first.Width, right = 0;
                    for (int x=px*(i*10+2); x<px*(i*10+8); x++) for (int y=px*6; y<px*9; y++) {
                        if (first.GetPixel(x,y) == other.GetPixel(x,y)) continue;
                        left = Math.Min(left,x);
                        right = Math.Max(right,x);
                    }
                    Require(right > left && right-left <= px,"未定位数字");
                    for (int pad=0; pad<=1; pad++) {
                        using (var g = Graphics.FromImage(first))
                            g.FillRectangle(dark ? Brushes.MidnightBlue : Brushes.Ivory,left-pad,px*6,right-left+1+2*pad,px*3);
                        int count;
                        var f = reader.Read(first,out count);
                        Require(count == -1 && f.Remaining == -1,"凭空出现名单或总次数");
                        if (pad == 1 && f.Phase == Phase.Quiet) { hidden++; continue; }
                        Require(f.Phase == Phase.Cards && String.Join("|",f.Names) == names,"遮挡后卡名有误");
                        if (pad == 1 && f.SlotRemaining == null && f.CanReroll == null && f.Golden == null) {
                            namesOnly++;
                            continue;
                        }
                        Require(RegionReaderChecks.ExactPartial(f,row,i),"误读被遮挡数字或相邻栏 " + row);
                        if (pad == 0) exact++; else wider++;
                    }
                }
            }
            Console.WriteLine("原间距只遮数字={0} 扩边保留其余栏={1} 隐藏={2} 只留卡名={3}",exact,wider,hidden,namesOnly);
        }

        static Bitmap Draw(Size size, string controls) {
            using (var row = RegionReaderChecks.Draw(960,380,32,false,"选择强化",Names,controls,""))
            using (var owned = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
                return SessionChecks.Compose(size,row,owned);
        }

        internal static void Window(TestOwner owner) {
            long now = 0;
            string json = SessionChecks.TimedSample(400,9);
            int reads = 0;
            bool hasPool = true;
            Action<Snapshot> change = null;
            Func<Snapshot,string[][]> pools = s => {
                reads++;
                if (change != null) change(s);
                return hasPool ? new[] { new[]{"巨像的勇气"}, null, null } : null;
            };
            using (var left = Draw(owner.ClientSize,"金色刷新次|刷新0次|刷新0次"))
            using (var middle = Draw(owner.ClientSize,"金色刷新2次|刷新次|刷新0次"))
            using (var full = Draw(owner.ClientSize,"金色刷新2次|刷新0次|刷新0次"))
            using (var empty = Draw(owner.ClientSize,"刷新0次|刷新0次|刷新0次"))
            using (var host = new SessionHost(owner,pools,()=>now)) {
                Func<Bitmap,bool> submit = scene => {
                    now += 80;
                    return host.SubmitTimed(json,scene,1,now,now);
                };
                Action<Bitmap,string> expect = (scene,summary) => {
                    int calls = reads;
                    Require(submit(scene),"首帧未接收");
                    Require(!host.Visible && host.Current == null,"变化后未立即撤回 " + summary);
                    SessionChecks.Drain(host);
                    Require(!host.Visible && reads == calls,"首帧复用旧建议");
                    Require(submit(scene),"第二帧未接收");
                    SessionChecks.Drain(host);
                    int expectedReads = scene == full || scene == middle ? 1 : 0;
                    Require(host.Visible && reads == calls+expectedReads && host.Current.Tips.Length == 3 &&
                        host.Current.Refresh == summary,"稳定后预期 ["+summary+"]，实际 ["+
                        (host.Current == null ? "隐藏" : host.Current.Refresh)+"]");
                };
                const string target = "左栏升阶找巨像的勇气，刷新余2次";
                expect(full,target);
                Require(submit(full) && !submit(left) && !host.Visible,"忙时未撤回");
                SessionChecks.Drain(host);
                Require(!host.Visible && reads == 1,"迟到回调恢复旧次数");
                expect(left,"");
                expect(middle,target);
                hasPool = false;
                Require(submit(middle),"缺池帧未接收");
                SessionChecks.Drain(host);
                Require(host.Visible && host.Current.Refresh == "" && host.Current.Tips.All(t=>t.Label != "可刷新"),
                    "无池复用旧目标");
                hasPool = true;
                // 回调改写的牌序、次数、已见和构筑会让返回结果与实际画面不再对应。
                foreach (Action<Snapshot> edit in new Action<Snapshot>[] {
                    s => s.Current.Names[1] = "超强大脑", s => s.Current.SlotRemaining[0] = 1,
                    s => s.Current.Seen[0] = "巨像的勇气", s => s.Player.Items = new[]{3083},
                    s => s.Current.Anchors[0] = Rectangle.Empty, s => s.Chosen = new[]{"吞噬灵魂"},
                    s => { throw new TimeoutException(); }
                }) {
                    change = edit;
                    Require(submit(middle),"异常帧未接收");
                    SessionChecks.Drain(host);
                    Require(host.Visible && host.Current.Refresh == "" && host.Current.Tips.All(t=>t.Label != "可刷新") &&
                        String.Join("|",host.Current.Tips.Select(t=>t.Title)) == Names,"刷新查询影响了本排比较");
                    change = null;
                    Require(submit(middle),"恢复帧未接收");
                    SessionChecks.Drain(host);
                    Require(host.Visible && host.Current.Refresh == target,"恢复查询后未按原画面重算");
                }
                expect(empty,"刷新已用完");
                expect(left,"");
                expect(full,target);
            }
            Console.WriteLine("单个数字缺失：离屏窗口 6 次稳定确认，忙时撤回、换栏、缺池及恢复通过");
        }
    }
}
