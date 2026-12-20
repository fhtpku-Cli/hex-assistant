using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class SelectionBusyChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new InvalidOperationException("同框选中：" + message);
        }

        internal static void Run() {
            var ids = GameData.Augments.Values.Select(a => a.SmallIcon).Distinct()
                .Select((key,i) => new { key, id=i+1 }).ToDictionary(x => x.key,x => x.id);
            var grid = new OwnedGrid(k => GridChecks.Tile(k=="" ? 0 : ids[k],60,false),
                (tier,chosen) => GridChecks.Tile(chosen ? 601 : 602,60,false));
            string[] row = { "吵闹鬼", "急救用具", "防护面纱" };
            string[] next = { "火上浇油", "循环往复", "坦克引擎" };
            int icon = ids[GameData.Augments[row[2]].SmallIcon];
            Check(icon == ids[GameData.Augments[row[0]].SmallIcon],"首尾卡必须共用图案");
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Bounds = new Rectangle(-24000,-23000,1920,1080) })
            using (var cards = PickChecks.Draw(row,0,-1,PickChecks.Case.Last,false))
            using (var mark = PickChecks.Draw(row,0,2,PickChecks.Case.Last,false))
            using (var picked = PickChecks.Draw(row,icon,2,PickChecks.Case.Last,false))
            using (var shop = PickChecks.Draw(null,icon,-1,PickChecks.Case.Last,true))
            using (var later = PickChecks.Draw(next,icon,-1,PickChecks.Case.Last,false)) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"宿主必须离屏");
                owner.Show();
                string json = SessionChecks.TimedSample(400,9);
                var scan = new Analysis(grid);
                var plain = scan.Scan(json,"样本",cards);
                var early = scan.Scan(json,"样本",mark);
                var full = scan.Scan(json,"样本",picked);
                Check(plain != null && early != null && full != null && plain.Pick == -1 && early.Pick == 2 && full.Pick == 2 &&
                    early.Count == 0 && plain.Count == 0 && full.Count == 1 && full.History == null &&
                    full.IconKeys != null && full.IconKeys.SequenceEqual(new[]{GameData.Augments[row[2]].SmallIcon}) &&
                    new[]{plain,early,full}.All(o => o.Panel.Names.SequenceEqual(row) && o.Panel.Anchors.SequenceEqual(plain.Panel.Anchors)),
                    "样本必须保持原排和卡框，第三槽先出现标记，再新增共用图案");
                foreach (bool busy in new[]{true,false}) foreach (int frames in new[]{0,1,2}) {
                    string label = (busy ? "忙时" : "空闲") + (frames == 0 ? "仅标记" : "完整选中帧数=" + frames);
                    long now = 0;
                    string[] chosen = null;
                    bool first = false;
                    using (var host = new SessionHost(owner,null,() => now,null,grid)) {
                        host.CardsConfirmed += s => { chosen = s.Chosen; first |= s.FirstPickObserved; };
                        Func<Bitmap,bool> submit = scene => {
                            now += 100;
                            return host.SubmitTimed(json,scene,1f,now,now);
                        };
                        Action<string> hidden = stage => Check(!host.Visible && host.Current == null,label + stage);
                        Action<Bitmap,int> step = (scene,count) => {
                            Check(submit(scene),label + "未接收 t=" + now);
                            SessionChecks.Drain(host);
                            if (count == 0) hidden("提前展示 t=" + now);
                            else Check(host.Visible && host.Current != null && host.Current.Tips.Length == count,
                                label + "预期贴条数=" + count + " t=" + now);
                        };
                        step(cards,0); step(cards,3);
                        var original = host.Current;
                        Check(original.Tips.Select(t => t.Title).SequenceEqual(row),label + "初始卡名错误");
                        // 暂不处理 UI 消息，使同排普通帧等待提交。
                        if (busy) Check(submit(cards) && host.Busy && host.Visible && host.Current == original,
                            label + "普通帧打断展示");
                        var change = frames == 0 ? mark : picked;
                        Check(submit(change) == !busy,label + "选中帧接收状态错误");
                        hidden("选中当下未撤回");
                        SessionChecks.Drain(host);
                        hidden("回调后恢复旧建议");
                        if (frames == 0) { Check(!first,label + "首选证据错误"); continue; }
                        // 忙时被拒的一帧不计入确认。单帧组与双帧组只差一次成功提交。
                        if (busy) step(picked,0);
                        if (frames == 2) step(picked,0);
                        step(shop,0); step(shop,frames == 2 ? 1 : 0);
                        chosen = null;
                        step(later,0); step(later,frames == 2 ? 3 : 0);
                        if (frames == 1) Check(chosen == null,label + "单帧选中进入下一轮推荐");
                        else Check(host.Current.Tips.Select(t => t.Title).SequenceEqual(next) && chosen != null &&
                            chosen.SequenceEqual(new[]{row[2]}),label + "下一轮未确认第三槽防护面纱");
                        Check(first == (frames == 2),label + "首选证据错误");
                    }
                }
                // 标记领先于图标。即使第一帧被宿主丢弃，也只能等原槽位的新图标独立确认。
                using (var other = PickChecks.Draw(row,icon,0,PickChecks.Case.First,false))
                foreach (bool busy in new[]{true,false})
                foreach (string test in new[]{"确认","单帧","错槽","过期","退回旧图标"}) {
                    long time=0;
                    string label=(busy ? "忙时" : "空闲") + "标记领先 " + test;
                    string[] chosen=null;
                    bool firstSeen=false;
                    using (var host=new SessionHost(owner,null,()=>time,null,grid)) {
                        host.CardsConfirmed += s=>{chosen=s.Chosen;firstSeen|=s.FirstPickObserved;};
                        Func<Bitmap,bool> submit=scene=>{
                            time+=80;
                            return host.SubmitTimed(json,scene,1f,time,time);
                        };
                        Action<Bitmap,int> show=(scene,count)=>{
                            Check(submit(scene),label+" 未接收 "+time);
                            SessionChecks.Drain(host);
                            Check(count==0 ? !host.Visible && host.Current==null :
                                host.Visible && host.Current.Tips.Length==count,label+" 提示错误 "+time);
                        };
                        show(cards,0); show(cards,3);
                        if (busy) Check(submit(cards),label+" 未进入忙时");
                        Check(submit(mark)!=busy && !host.Visible,label+" 未立即撤回");
                        SessionChecks.Drain(host);
                        Check(host.Current==null,label+" 旧任务恢复");
                        show(mark,0);
                        if (test=="过期") time+=520;
                        var selected=test=="错槽" ? other : picked;
                        show(selected,0);
                        if (test=="退回旧图标") show(mark,0);
                        if (test!="单帧") show(selected,0);
                        bool valid=test=="确认";
                        show(shop,0); show(shop,valid ? 1 : 0);
                        chosen=null;
                        show(later,0); show(later,valid ? 3 : 0);
                        Check(valid ? chosen!=null && chosen.SequenceEqual(new[]{row[2]}) : chosen==null,
                            label+" 已选名称不符");
                        Check(firstSeen==valid,label+" 首选证据错误");
                    }
                }
                // 无新响应的标记图只能撤回和限制槽位，不能代替两次带响应的完整图。
                foreach (string mode in new[]{"同槽确认","标记前断流","首次新增后断流","切局"}) {
                    long now=0;
                    bool first=false;
                    string[] chosen=null;
                    using (var host=new SessionHost(owner,null,()=>now,null,grid))
                    using (var input=new SessionInput(host)) {
                        host.CardsConfirmed += s=>{chosen=s.Chosen;first|=s.FirstPickObserved;};
                        string response=json;
                        Action<Bitmap,int> pair=(scene,count)=>{
                            input.Response(response,now+=100);
                            Check(input.Frame(scene,1f,now),mode+" 未接收 "+now);
                            SessionChecks.Drain(host);
                            Check(count==0 ? !host.Visible && host.Current==null :
                                host.Visible && host.Current.Tips.Length==count,mode+" 提示错误 "+now);
                        };
                        Action<Bitmap> withdraw=scene=>{
                            Check(!input.Frame(scene,1f,now+=100),mode+" 不应接收未配对帧");
                            Check(!host.Visible && host.Current==null && !host.Busy,mode+" 未立即撤回");
                        };
                        pair(cards,0); pair(cards,3);
                        if (mode!="标记前断流") withdraw(mark);
                        if (mode.EndsWith("断流")) {
                            if (mode=="首次新增后断流") pair(picked,0);
                            withdraw(null);
                            pair(picked,0); pair(picked,0);
                            pair(later,0); pair(later,0);
                            Check(!first,mode+" 共用图案误记为首选");
                            continue;
                        }
                        pair(picked,0); pair(picked,0);
                        pair(shop,0); pair(shop,1);
                        chosen=null; first=false;
                        pair(later,0); pair(later,3);
                        Check(first && chosen!=null && chosen.SequenceEqual(new[]{row[2]}),mode+" 未确认第三槽防护面纱");
                        if (mode!="切局") continue;
                        first=false;
                        now+=3000;
                        for (int i=0;i<2;i++) {
                            input.Response(SessionChecks.TimedSample(.02,1),now+=100);
                            Check(!input.Frame(null,0,now) && !host.Visible && !host.Busy,"切局 加载期未撤回 "+i);
                        }
                        response=SessionChecks.TimedSample(.12,3);
                        pair(cards,0); pair(cards,3);
                        Check(!first,"切局 沿用上一局首选");
                    }
                }
                owner.Close();
            }
            Console.WriteLine("同框选中：忙时与空闲各含仅标记、单帧和双帧共 6 组，标记领先 10 组，无新响应标记领先 1 组，断流 2 组，切局 1 组");
        }
    }
}
