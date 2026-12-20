using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace HexAssistant {
    // 首尾两张共用图案。用原排和选中位置消歧，后续没有额外文字名单。
    internal static class SharedFlowChecks {
        static readonly string[] first={"吵闹鬼","急救用具","防护面纱"};
        static readonly string[] second={"吞噬灵魂","循环往复","坦克引擎"};
        static readonly string[] third={"火上浇油","超强大脑","急速之追求"};
        static readonly string before=SessionChecks.TimedSample(400,9);
        static readonly string after=before.Replace("\"items\":[]","\"items\":[{\"slot\":0,\"itemID\":3084}]");

        static void Check(bool ok,string label) {
            if (!ok) throw new InvalidOperationException("共用图案跨轮："+label);
        }

        internal static Bitmap Scene(string[] row,int slot,bool shop,params string[] chosen) {
            var keys=GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct().ToList();
            var image=PickChecks.Draw(row,0,slot,PickChecks.Case.First,shop);
            using (var panel=GridChecks.Panel(60,chosen.Select(n=>keys.IndexOf(GameData.Augments[n].SmallIcon)+1).ToArray()))
            using (var g=Graphics.FromImage(image)) g.DrawImageUnscaled(panel,20,900);
            return image;
        }

        static TestOwner Window() {
            var owner=new TestOwner { Opacity=0,ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.None,
                StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(-24000,-23000,1920,1080) };
            Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"必须离屏");
            owner.Show();
            return owner;
        }

        // 固定采样时刻，分别让变化出现在成对读数之前、识别途中或买装时。
        internal static void Boundaries() {
            var grid=OpeningStream.References();
            using (var owner=Window())
            using (var opening=Scene(first,-1,false))
            using (var picked=Scene(first,0,false,first[0]))
            using (var quiet=Scene(null,-1,false,first[0]))
            using (var shop=Scene(null,-1,true,first[0]))
            using (var later=Scene(second,-1,false,first[0]))
            using (var other=Scene(null,-1,false,second[0]))
            using (var box=Scene(new[]{"潘朵拉的盒子","大地苏醒","巨像的勇气"},-1,false,first[0]))
            using (var conflict=Scene(null,-1,true,first[0])) {
                using (var g=Graphics.FromImage(conflict))
                using (var text=RegionReaderChecks.Draw(640,134,24,false,"已选强化1",first[2]))
                    g.DrawImageUnscaled(text,1050,920);
                ClosingConflicts(grid, opening, picked);
                ClosingMark(owner, grid, opening, later);
                var proof=new Analysis(grid).Scan(before,"冲突",conflict);
                Check(proof!=null && proof.History!=null && proof.History.Names.SequenceEqual(new[]{first[2]}),"同图异名反例");
                string[] pass={"正常","买装","独立关店","独立关卡","独立动画","忙时关店","买装关店","忙时买装","忙时买装重开"};
                string[] fail={"断流","过期","另图关店","单帧标记","在途异名","在途换图","在途盒子","遮挡后还原","同英雄新局","缩放切换","仅一帧候选"};
                foreach (string mode in pass.Concat(fail)) {
                    long now=0;
                    string response=before;
                    Snapshot seen=null;
                    using (var host=new SessionHost(owner,null,()=>now,null,grid))
                    using (var input=new SessionInput(host)) {
                        host.CardsConfirmed += s=>{seen=s;};
                        Action<Bitmap> start=scene=>{
                            Check(input.Response(response,now+=100),mode+" 响应");
                            Check(input.Frame(scene,1,now),mode+" 取图");
                        };
                        Action<Bitmap,bool> send=(scene,show)=>{
                            start(scene);
                            SessionChecks.Drain(host);
                            Check(host.Visible==show && (host.Current!=null)==show,mode+" 时间 "+now);
                        };
                        Action<Bitmap> probe=scene=>Check(!input.Frame(scene,1,now+=10) && !host.Visible && host.Current==null,mode+" 独立图");
                        send(opening,false);
                        if (mode!="仅一帧候选") send(opening,true);
                        if (mode=="独立动画") probe(picked);
                        send(picked,false);
                        if (mode!="单帧标记") send(picked,false);
                        if (mode=="独立关卡" || mode=="单帧标记") probe(quiet);
                        if (mode!="忙时买装重开") { send(quiet,false); send(quiet,false); }
                        send(shop,false); send(shop,mode!="单帧标记" && mode!="仅一帧候选");
                        if (mode=="独立关店") probe(quiet);
                        if (mode=="忙时关店") { start(shop); probe(quiet); }
                        if (mode=="另图关店") probe(other);
                        if (mode=="遮挡后还原") { probe(quiet); probe(other); probe(quiet); }
                        if (mode=="同英雄新局") {
                            response=SessionChecks.TimedSample(.02,1);
                            Check(!input.Response(response,now+=2001) && !host.Visible,mode+" 旧局没有撤回");
                        }
                        if (mode=="缩放切换") Check(!input.Frame(quiet,1.25f,now+=10) && !host.Visible,mode+" 未撤回");
                        if (mode=="断流") probe(null);
                        if (mode=="过期") { now+=741; probe(quiet); }
                        int completed=host.CompletedFrames;
                        if (mode.StartsWith("在途") || mode.StartsWith("忙时买装")) {
                            start(mode=="在途异名" ? conflict : mode=="在途换图" ? other : mode=="在途盒子" ? box : shop);
                            response=after;
                            Check(input.Response(response,now+=10) && !host.Visible,mode+" 在途未撤回");
                            Check(!input.Frame(quiet,1,now),mode+" 在途不应接收");
                            if (mode=="忙时买装重开") {
                                Check(input.Response(response,now+=10) && !host.Visible,mode+" 重开前旧建议复现");
                                Check(!input.Frame(shop,1,now+=10) && !host.Visible,mode+" 旧帧未完成就接受新图");
                            }
                        }
                        SessionChecks.Drain(host);
                        if (mode=="忙时买装重开")
                            Check(!host.Visible && host.Current==null && completed==host.CompletedFrames,mode+" 旧响应参与确认");
                        if (mode.Contains("买装")) {
                            response=after;
                            if (mode!="买装关店") {
                                send(shop,false); send(shop,true);
                                Check(host.Current.Tips.Single().Title=="千变者贾修",mode+" 重复推荐心之钢");
                            }
                        }
                        send(quiet,false); send(quiet,false);
                        seen=null;
                        send(later,false); send(later,pass.Contains(mode));
                        if (pass.Contains(mode)) Check(seen!=null && seen.FirstPickObserved &&
                            seen.Chosen.SequenceEqual(new[]{first[0]}),mode+" 丢失已选名称");
                        else Check(seen==null,mode+" 冲突后复用");
                    }
                }
                Console.WriteLine("共用图案：连续恢复 {0}，中断及冲突拒绝 {1}",pass.Length,fail.Length);
            }
        }

        static void ClosingConflicts(OwnedGrid grid, Bitmap opening, Bitmap marked) {
            var app = new Analysis(grid);
            var open = app.Scan(before, "复核", opening);
            var picked = app.Scan(before, "复核", marked);
            foreach (string test in new[] { "边界", "同刻", "超时", "待选", "位移", "异名", "数量", "换布局", "中断", "未撤回" }) {
                app.Reset();
                app.Confirm(open, 100, 1); app.Confirm(open, 200, 1);
                app.Confirm(picked, 300, 1); app.Confirm(picked, 400, 1);
                var late = app.Scan(before, "复核", marked);
                if (test == "待选") late.Panel.HasAvailableSlot = true;
                if (test == "位移") late.Panel.Anchors[0].Offset(1, 0);
                if (test == "异名") late.History = new Frame { Phase = Phase.Chosen, Names = new[] { first[2] } };
                if (test == "数量") late.Count++;
                if (test == "换布局") late.Compact = !late.Compact;
                long stamp = test == "同刻" ? 400 : test == "超时" ? 1151 : 1150;
                Check(app.PausePanel(picked.Player, 1150, picked.Owned, closingScan: true), test + " 未进入复核");
                if (test == "中断") app.Interrupt();
                bool accepted = app.PausePanel(late.Player, stamp, late.Owned, late, closingScan: test != "未撤回");
                Check(accepted == (test == "边界"), test + " 复核结果");
                if (accepted) Check(!app.PausePanel(late.Player, stamp, late.Owned, late, closingScan: true), "重复消费");
            }
        }

        // 两次完整标记已经确认。额外的识别在收起选牌后返回，只能否决原记录。
        static void ClosingMark(TestOwner owner, OwnedGrid grid, Bitmap opening, Bitmap later) {
            int kept = 0, refused = 0;
            foreach (int slot in new[] { 0, 2 }) {
                var altered = new[] { first[0], "灵巧", first[2] };
                using (var mark = Scene(first, slot, false, first[slot]))
                using (var other = Scene(first, 2-slot, false, first[2-slot]))
                using (var changed = Scene(altered, slot, false, first[slot]))
                using (var wrong = Scene(first, slot, false, second[0]))
                using (var shop = Scene(null, -1, true, first[slot]))
                foreach (string mode in new[] { "重复一次", "重复两次", "忙时切店", "买装", "仅一帧", "换槽", "换排", "换图", "已过期" }) {
                    long now = 0;
                    string json = before;
                    string label = slot + " 关卡 " + mode;
                    bool keep = mode.StartsWith("重复") || mode == "忙时切店" || mode == "买装";
                    using (var host = new SessionHost(owner, null, () => now, null, grid))
                    using (var input = new SessionInput(host)) {
                        Snapshot seen = null;
                        host.CardsConfirmed += s => { seen = s; };
                        Action<Bitmap> start = scene => Check(input.Response(json, now += 100) &&
                            input.Frame(scene, 1, now), label + " 未接收");
                        Action<Bitmap, bool> step = (scene, show) => {
                            start(scene);
                            SessionChecks.Drain(host);
                            Check(host.Visible == show, label + " 显示状态 " + now);
                        };
                        step(opening, false); step(opening, true);
                        seen = null;
                        step(mark, false);
                        if (mode != "仅一帧") step(mark, false);
                        if (mode == "重复两次") step(mark, false);
                        int completed = host.CompletedFrames;
                        start(mode == "换槽" ? other : mode == "换排" ? changed : mode == "换图" ? wrong : mark);
                        if (mode == "买装") json = after;
                        if (mode == "买装" || mode == "忙时切店")
                            Check(input.Response(json, now += 10), label + " 商店响应");
                        Check(!input.Frame(shop, 1, now += 10) && !host.Visible, label + " 提前展示");
                        SessionChecks.Drain(host);
                        Check(completed == host.CompletedFrames && seen == null && !host.Visible, label + " 迟到帧被提交");
                        // 最后一次已确认标记距新图 751 毫秒，迟到帧距新图仅 651 毫秒。
                        if (mode == "已过期") now += 541;
                        step(shop, false); step(shop, keep);
                        if (keep) Check(host.Current.Tips.Single().Title == (mode == "买装" ? "千变者贾修" : "心之钢"), label + " 装备");
                        step(later, false); step(later, keep);
                        if (keep) {
                            Check(seen != null && seen.FirstPickObserved && seen.Chosen.SequenceEqual(new[] { first[slot] }), label + " 选中名");
                            kept++;
                        } else {
                            Check(seen == null, label + " 误认");
                            refused++;
                        }
                    }
                }
            }
            Console.WriteLine("关卡时重复标记：保留 {0}，单帧、冲突和过期拒绝 {1}", kept, refused);
        }

        internal static void LateIcon() {
            var app=new Analysis(OpeningStream.References());
            Snapshot seen=null;
            app.CardsConfirmed += s=>{seen=s;};
            int recovered=0, refused=0;
            foreach(int slot in new[]{0,2}) foreach(int width in new[]{3,4}) {
                string one=first[slot], two=second[0];
                var row=width==3 ? second : second.Concat(new[]{"海洋龙魂"}).ToArray();
                Func<string[],int,string[],Analysis.Observation> scan=(names,index,picks)=>{
                    using(var image=Scene(names,index,false,picks)) {
                        var sample=app.Scan(before,"后续轮",image);
                        Check(sample!=null && sample.Pick==index && sample.Count==picks.Length &&
                            sample.IconKeys!=null && sample.Panel.Names.SequenceEqual(names),"后续轮输入");
                        return sample;
                    }
                };
                string[] held={one}, next={one,two};
                var open=scan(first,-1,new string[0]);
                var chosen=scan(first,slot,held);
                var offer=scan(row,-1,held);
                var mark=scan(row,0,held);
                var different=scan(row,1,held);
                var added=scan(third,-1,next);
                var wrong=scan(third,-1,new[]{one,row[1]});
                var prefix=scan(third,-1,new[]{"急救用具",two});
                var extra=scan(third,-1,new[]{one,two,row[2]});
                var random=(string[])row.Clone(); random[1]="质变：黄金阶";
                var randomRow=scan(random,-1,held);
                var randomMark=scan(random,0,held);
                var shared=(string[])row.Clone(); shared[0]=first[2-slot];
                var sharedRow=scan(shared,-1,held);
                var sharedMark=scan(shared,0,held);
                var duplicate=scan(third,-1,new[]{one,shared[0]});
                var conflict=scan(third,-1,next);
                conflict.History=new Frame {Phase=Phase.Chosen,Names=new[]{first[2-slot],two}};
                foreach(string mode in new[]{"连续","边界","单帧","换槽","错图","原图变化","多项","复核变化","中断","超时","随机入口","跳过","同图追加","首图异名","末图异名"}) {
                    app.Reset();
                    string label=mode+"/"+slot+"/"+width;
                    long time=0;
                    seen=null;
                    Placement layout;
                    Func<Analysis.Observation,int> read=frame=>app.Commit(frame,time+=100,1,out layout).Tips.Length;
                    var cards=mode=="随机入口" ? randomRow : mode=="同图追加" ? sharedRow : offer;
                    var marker=mode=="随机入口" ? randomMark : mode=="同图追加" ? sharedMark : mark;
                    Check(read(open)==0 && read(open)==3 && read(chosen)==0 && read(chosen)==0 &&
                        read(cards)==0 && read(cards)==width && seen.Chosen.SequenceEqual(held),label+" 原名单");
                    seen=null;
                    Check(read(marker)==0,label+" 标记一");
                    if(mode=="跳过") app.SkipSelection(0);
                    if(mode!="单帧") Check(read(mode=="换槽" ? different : marker)==0,label+" 标记二");
                    if(mode=="中断") app.Interrupt();
                    if(mode=="边界" || mode=="超时") time+=mode=="边界" ? 350 : 351;
                    var result=mode=="错图" ? wrong : mode=="原图变化" ? prefix : mode=="多项" ? extra : added;
                    if(mode=="同图追加") result=duplicate;
                    if(mode=="首图异名") result=conflict;
                    Check(read(result)==0 && seen==null,label+" 首图不出建议");
                    int count=read(mode=="复核变化" ? wrong : mode=="末图异名" ? conflict : result);
                    if(mode=="连续" || mode=="边界") {
                        if(count==third.Length && seen!=null && seen.Chosen.SequenceEqual(next) && read(added)==3) recovered++;
                    } else {
                        Check(count==0 && seen==null && read(added)==0 && read(added)==0,label+" 错误沿用");
                        refused++;
                    }
                }
            }
            Console.WriteLine("后续轮短标记 续接={0}/8 冲突拒绝={1}/52",recovered,refused);
            Check(recovered==8 && refused==52,"后续轮短标记");
        }

        internal static int Run(bool stream, bool delayed=false) {
            Console.InputEncoding=new System.Text.UTF8Encoding(false);
            string old=stream ? Console.ReadLine() : before, bought=stream ? Console.ReadLine() : after;
            var p=PlayerParser.Parse(old,"前",true);
            var q=PlayerParser.Parse(bought,"后",true);
            Check(p!=null && q!=null && p.Champion==q.Champion && !p.Items.Contains(3084) && q.Items.Contains(3084),"需要购买心之钢前后两份本人响应");
            using (var owner=Window()) foreach (int slot in new[]{0,2}) {
                string one=first[slot], two=second[0];
                using (var opening=Scene(first,-1,false))
                using (var pick=Scene(first,slot,false,one))
                using (var quiet=Scene(null,-1,false,one))
                using (var shop=Scene(null,-1,true,one))
                using (var later=Scene(second,-1,false,one))
                using (var more=Scene(second,0,false,delayed ? new[]{one} : new[]{one,two}))
                using (var closed=Scene(null,-1,false,one,two))
                using (var store=Scene(null,-1,true,one,two))
                using (var final=Scene(third,-1,false,one,two)) {
                    var images=new[]{opening,pick,quiet,shop,shop,quiet,later,more,closed,store,closed,final};
                    int requested=0, stage=0, reads=0, frames=0, shown=0, hides=0;
                    var counts=new int[images.Length];
                    Snapshot seen=null;
                    using (var host=new SessionHost(owner,null,null,null,OpeningStream.References()))
                    using (var sampler=new SessionSampler(host,token=>{
                        int i=Volatile.Read(ref requested);
                        Volatile.Write(ref stage,i);
                        Interlocked.Increment(ref counts[i]);
                        Interlocked.Increment(ref reads);
                        return i<4 ? old : bought;
                    },()=>{frames++; return (Bitmap)images[Volatile.Read(ref stage)].Clone();},()=>1f)) {
                        host.CardsConfirmed += s=>{seen=s;};
                        sampler.Start();
                        for (int i=0;i<images.Length;i++) {
                            int prior=host.CompletedFrames;
                            long begin=host.Now;
                            bool hidden=!host.Visible;
                            string[] row=i==0 ? first : i==6 ? second : i==11 ? third : null;
                            bool shopping=i==3 || i==4 || i==9;
                            seen=null;
                            Volatile.Write(ref requested,i);
                            while (true) {
                                Application.DoEvents();
                                int count=Volatile.Read(ref counts[i]);
                                string label="位置 "+slot+" 场景 "+i+" 读取 "+count;
                                Check(host.Now-begin<4000,label+" 超时");
                                Check(!owner.ContainsFocus && host.Visible==(host.Current!=null),label+" 焦点或显隐");
                                if (!host.Visible) {
                                    if (!hidden) hides++;
                                    hidden=true;
                                    // 至多一张上一幕的在途图。至少三次实际处理结束，确保当前幕已处理两张。
                                    int needed=delayed && i==7 ? 2 : 3;
                                    if (!shopping && row==null && host.CompletedFrames-prior>=needed && !host.Busy && count>=needed) break;
                                } else if (hidden) {
                                    Check(count>=2,label+" 未重新确认");
                                    var tips=host.Current.Tips;
                                    if (shopping) {
                                        Check(tips.Length==1 && tips[0].Title==(i==3 ? "心之钢" : "千变者贾修"),label+" 购买前后目标");
                                        Console.WriteLine("第{0}栏 场景{1} {2}",slot+1,i,tips[0].Title);
                                    } else {
                                        Check(row!=null && tips.Select(t=>t.Title).SequenceEqual(row) && seen!=null,label+" 非预期贴条");
                                        string[] expected=i==0 ? new string[0] : i==6 ? new[]{one} : new[]{one,two};
                                        Check(seen.Chosen.SequenceEqual(expected) && seen.Player.Items.Contains(3084)==(i!=0),label+" 名单或装备");
                                        var offered=first.Concat(second).Concat(third).Take(3*(1+expected.Length));
                                        Check(seen.Current.Seen.Length==3*(1+expected.Length) && !offered.Except(seen.Current.Seen).Any(),label+" 已见范围");
                                        if (i==6) Check(seen.FirstPickObserved && tips[0].Reason.Contains("300生命"),label+" 首选证据丢失");
                                    }
                                    shown++;
                                    break;
                                }
                                Thread.Sleep(2);
                            }
                        }
                    }
                    Check(shown==6 && hides==5 && !owner.ContainsFocus,"完整转场");
                    Console.WriteLine("共用图案第{0}栏 12幕 读取={1} 取图={2} 显示={3} 撤回={4}",slot+1,reads,frames,shown,hides);
                }
            }
            return 0;
        }
    }
}
