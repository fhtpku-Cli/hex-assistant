using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 版本内的机制评分，候选、刷新余额和池均为构造输入。
    internal static class InactiveRollChecks {
        static void Check(bool ok, string why) {
            if (!ok) throw new InvalidOperationException("整排无法触发：" + why);
        }

        static readonly string[] Cards = { "终极刷新", "你摸不到", "终极唤醒", "精怪魔法" };
        const string Target = "巨像的勇气";
        // 芮尔拿回归基本功后，这两张棱彩牌仍有效，前者评分高于后者。
        const string Valid = "科学狂人";
        const string Backup = "死亡之环";

        static void Quiet(Advice advice, string why) {
            Check(advice.Tips.Length == 0 && advice.Refresh == "", why + advice.Refresh);
        }

        static void OnlyRoll(Advice advice, int count, int slot) {
            Check(advice.Tips.Length == count && advice.Tips.All(t=>!t.Highlight && t.Reason.Length>0) &&
                advice.Tips.Count(t=>t.Label=="不适合")==count-1 && advice.Tips[slot].Label=="可刷新" &&
                advice.Refresh == (count==3 ? "左中右"[slot].ToString() : "第"+(slot+1)) + "栏刷新找"+Target+"，余1次",
                count+"栏第"+(slot+1)+"项应仅提示追刷，实际为「"+advice.Refresh+"」");
        }

        // 混合排的普通比较：只高亮首选，「科学狂人」是推荐，仍有效的「死亡之环」是备选，
        // 依赖被封印大招的牌都是「不适合」。
        static void MixedNoRoll(Advice advice, int count, string why) {
            Check(advice.Tips.Length == count && advice.Refresh == "" && advice.Tips.All(t => t.Reason.Length > 0) &&
                advice.Tips[0].Highlight && advice.Tips[0].Label == "推荐" &&
                !advice.Tips[1].Highlight && advice.Tips[1].Label == "备选" &&
                advice.Tips.Skip(2).All(t => !t.Highlight && t.Label == "不适合") &&
                advice.Tips.All(t => t.Label != "可刷新"),
                why);
        }

        // 「可刷新」覆盖被换的栏：被换的可能是备选，也可能是原本的不适合。其余牌保持原判断。
        static void MixedRoll(Advice advice, int count, int slot, string why) {
            string where = (count==3 ? "左中右"[slot].ToString() : "第"+(slot+1)) + "栏刷新找"+Target+"，余1次";
            Check(advice.Tips.Length == count && advice.Tips.All(t => t.Reason.Length > 0) &&
                advice.Tips.Count(t => t.Highlight) == 1 && advice.Tips[0].Highlight && advice.Tips[0].Label == "推荐" &&
                !advice.Tips[slot].Highlight && advice.Tips[slot].Label == "可刷新" &&
                advice.Tips.Skip(2).Where((t, k) => k + 2 != slot).All(t => !t.Highlight && t.Label == "不适合") &&
                (slot == 1 || (!advice.Tips[1].Highlight && advice.Tips[1].Label == "备选")) &&
                advice.Refresh == where,
                why);
        }

        static void Compare(int count, int slot, bool separate) {
            var f=new Frame { Phase=Phase.Cards, Names=Cards.Take(count).ToArray(), Tier="棱彩",
                Remaining=separate ? -1 : 1, CanReroll=new bool[count] };
            f.CanReroll[slot]=true;
            if (separate) { f.SlotRemaining=new int[count]; f.SlotRemaining[slot]=1; f.Golden=new bool[count]; }
            var s=new Snapshot { Phase=Phase.Cards, Ready=true, Current=f, Chosen=new[]{"回归基本功"},
                Player=new Player { Champion="芮尔", Level=9, ExpectedPicks=1 } };
            var pools=new string[count][];
            Func<string[],Advice> read=pool=>{
                pools[slot]=pool;
                return separate ? OfferPlan.BySlot(s,pools) : OfferPlan.Cards(s,pool);
            };
            var good=new[]{Target};
            OnlyRoll(read(good),count,slot);
            Quiet(read(null),"缺池");
            Quiet(read(new[]{"最终形态"}),"目标同样缺大招");
            Quiet(read(new[]{"不动如山"}),"品质不符");
            Quiet(read(new[]{"回归基本功"}),"已选");
            Quiet(read(f.Names),"在场");
            f.Seen=good;
            Quiet(read(good),"刚刷掉的目标");
            f.Seen=new string[0];
            f.CanReroll[slot]=false;
            if (separate) {
                f.SlotRemaining[slot]=-1;
                Quiet(read(good),"缺数字");
                f.SlotRemaining[slot]=0;
            } else f.Remaining=0;
            Quiet(read(good),"次数用完");
            f.Names[slot]=Target;
            var next=read(null);
            Check(next.Tips.Length==count && next.Tips.Single(t=>t.Highlight).Title==Target &&
                next.Tips[slot].Label=="推荐" && next.Refresh=="刷新已用完" &&
                next.Tips.Where((t,i)=>i!=slot).All(t=>!t.Highlight && t.Label=="不适合" && t.Reason.Length>0),
                "出现有效牌后只推荐有效项，其余依赖被封印大招的牌均为不适合");
        }

        static void Mixed(int count) {
            var names=new[]{Valid, Backup}.Concat(Cards.Take(count-2)).ToArray();
            for (int slot=0; slot<count; slot++)
            foreach (bool separate in new[]{false,true}) {
                var f=new Frame { Phase=Phase.Cards, Names=(string[])names.Clone(), Tier="棱彩",
                    Remaining=separate ? -1 : 1, CanReroll=new bool[count] };
                f.CanReroll[slot]=true;
                if (separate) { f.SlotRemaining=new int[count]; f.SlotRemaining[slot]=1; f.Golden=new bool[count]; }
                var s=new Snapshot { Phase=Phase.Cards, Ready=true, Current=f, Chosen=new[]{"回归基本功"},
                    Player=new Player { Champion="芮尔", Level=9, ExpectedPicks=1 } };
                var pools=new string[count][];
                Func<string[],Advice> read=pool=>{
                    pools[slot]=pool;
                    return separate ? OfferPlan.BySlot(s,pools) : OfferPlan.Cards(s,pool);
                };
                MixedNoRoll(read(null),count,count+"栏混合排缺池时不能追刷");
                var a=read(new[]{Target});
                if (slot==0)
                    MixedNoRoll(a,count,count+"栏混合排不能换掉唯一高亮的有效项");
                else {
                    MixedRoll(a,count,slot,count+"栏混合排应以可刷新覆盖被换的"+(slot+1)+"栏");
                    MixedNoRoll(read(null),count,count+"栏混合排撤池后仍应退回普通比较");
                }
            }
        }

        static void Flow(int count) {
            var engine=new Analysis();
            var size=new Size(1920,1080);
            var names=Cards.Take(count).ToArray();
            var pools=new string[count][];
            pools[1]=new[]{Target};
            int calls=0;
            Placement layout=null;
            long now=0;
            using (var owned=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","回归基本功"))
            for (int i=0; i<6; i++) {
                if (i==4) names[1]=Target;
                var buttons=Enumerable.Repeat("刷新0次",count).ToArray();
                if (i<4) buttons[1]="刷新1次";
                using (var panel=RegionReaderChecks.Draw(count*320,380,32,false,"选择强化",
                    String.Join("|",names),String.Join("|",buttons),""))
                using (var image=SessionChecks.Compose(size,panel,owned)) {
                    var frame=engine.Scan(AnalysisChecks.Sample("芮尔"),"整排失效",image);
                    Check(frame!=null && frame.Panel.Names.SequenceEqual(names),"未读到自绘牌名，第"+i+"帧");
                    var a=engine.Commit(frame,now+=120,1,out layout,null,s=>{
                        calls++;
                        if (i==2) throw new TimeoutException();
                        return pools;
                    });
                    if (i==0 || i==2 || i==4) {
                        Quiet(a,"单帧或查询超时");
                        Check(layout.Summary.IsEmpty && layout.Strips.Length==0,"残留刷新提示");
                    } else if (i==5) {
                        Check(a.Tips.Length==count && a.Tips[1].Highlight && a.Tips[1].Label=="推荐" &&
                            a.Tips.Where((t,j)=>j!=1).All(t=>!t.Highlight && t.Label=="不适合" && t.Reason.Length>0) &&
                            a.Refresh=="刷新已用完","刷新成功只推荐有效项");
                    } else {
                        OnlyRoll(a,count,1);
                        Check(!layout.Summary.IsEmpty && layout.Strips.Length==count,"刷新目标未显示");
                    }
                }
            }
            Check(calls==3,"只查前三次有机会的稳定帧，刷新已用完时不得查询");
        }

        static void MixedFlow(int count) {
            var engine=new Analysis();
            var size=new Size(1920,1080);
            var names=new[]{Valid, Backup}.Concat(Cards.Take(count-2)).ToArray();
            var pools=new string[count][];
            pools[1]=new[]{Target};
            int calls=0;
            Placement layout=null;
            long now=0;
            using (var owned=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","回归基本功"))
            for (int i=0; i<4; i++) {
                var buttons=Enumerable.Repeat("刷新0次",count).ToArray();
                buttons[1]="刷新1次";
                using (var panel=RegionReaderChecks.Draw(count*320,380,32,false,"选择强化",
                    String.Join("|",names),String.Join("|",buttons),""))
                using (var image=SessionChecks.Compose(size,panel,owned)) {
                    var frame=engine.Scan(AnalysisChecks.Sample("芮尔"),"整排失效",image);
                    Check(frame!=null && frame.Panel.Names.SequenceEqual(names),"未读到自绘混合牌名，第"+i+"帧");
                    var a=engine.Commit(frame,now+=120,1,out layout,null,s=>{
                        calls++;
                        return i==2 ? null : pools;
                    });
                    if (i==0) {
                        Quiet(a,"混合整窗首帧");
                        Check(layout.Summary.IsEmpty && layout.Strips.Length==0,"混合整窗首帧残留提示");
                    } else if (i==2) {
                        MixedNoRoll(a,count,"混合整窗缺池时不能追刷");
                        Check(layout.Summary.IsEmpty && layout.Strips.Length==count,"混合整窗缺池布局不符");
                    } else {
                        MixedRoll(a,count,1,"混合整窗应把备选栏改为可刷新");
                        Check(!layout.Summary.IsEmpty && layout.Strips.Length==count,"混合整窗刷新提示布局不符");
                    }
                }
            }
            Check(calls==3,"混合整窗查询时机不符");
        }

        internal static void Run() {
            foreach (int count in new[]{3,4}) {
                for (int i=0; i<count; i++) foreach (bool separate in new[]{false,true}) Compare(count,i,separate);
                Mixed(count);
                Flow(count);
                MixedFlow(count);
            }
            Console.WriteLine("整排无法触发：三四栏共14组共享和逐栏刷新、14组混合可刷与缺池，12帧整窗换牌及8帧混合整窗通过");
        }
    }
}
