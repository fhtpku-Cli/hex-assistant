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

        static void Quiet(Advice advice, string why) {
            Check(advice.Tips.Length == 0 && advice.Refresh == "", why + advice.Refresh);
        }

        static void OnlyRoll(Advice advice, int count, int slot) {
            Check(advice.Tips.Length == count && advice.Tips.All(t=>!t.Highlight && t.Reason.Length>0) &&
                advice.Tips.Count(t=>t.Label=="不适合")==count-1 && advice.Tips[slot].Label=="可刷新" &&
                advice.Refresh == (count==3 ? "左中右"[slot].ToString() : "第"+(slot+1)) + "栏刷新找"+Target+"，余1次",
                count+"栏第"+(slot+1)+"项应仅提示追刷，实际为「"+advice.Refresh+"」");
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
                next.Refresh=="刷新已用完","出现有效牌后恢复普通比较");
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
                        Check(a.Tips.Single(t=>t.Highlight).Title==Target && a.Refresh=="刷新已用完","刷新成功未重算");
                    } else {
                        OnlyRoll(a,count,1);
                        Check(!layout.Summary.IsEmpty && layout.Strips.Length==count,"刷新目标未显示");
                    }
                }
            }
            Check(calls==4,"查询时机不符");
        }

        internal static void Run() {
            foreach (int count in new[]{3,4}) {
                for (int i=0; i<count; i++) foreach (bool separate in new[]{false,true}) Compare(count,i,separate);
                Flow(count);
            }
            Console.WriteLine("整排无法触发：三四栏共14组共享和逐栏刷新，12帧整窗换牌与池超时通过");
        }
    }
}
