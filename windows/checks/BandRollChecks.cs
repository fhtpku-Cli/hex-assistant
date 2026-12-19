using System;
using System.Linq;

namespace HexAssistant {
    // 只有指定池允许追刷。独立评分让大招的收益高于基础技能，避免因分数不够而误通过。
    internal static class BandRollChecks {
        static void Check(bool ok, string why) {
            if (!ok) throw new Exception("五杀乐队：" + why);
        }

        static void Compare(int level, bool separate, bool upgrade, int left) {
            var frame = new Frame { Phase=Phase.Cards, Tier="金色",
                Names=new[]{"活力焕发", "火上浇油", upgrade ? "冰寒" : "虚幻武器"},
                CanReroll=new[]{false,false,true}, Remaining=separate ? -1 : left,
                SlotRemaining=separate ? new[]{0,0,left} : null,
                Golden=upgrade ? new[]{false,false,true} : null };
            var s = new Snapshot { Ready=true, Phase=Phase.Cards, Current=frame,
                Player=new Player { Champion="芮尔", Level=level } };
            int doom=100, calls=0;
            Func<Snapshot,string,Rating> score=(state,name)=>{
                if (name=="厄运") calls++;
                int value = name=="厄运" ? doom : name=="活力焕发" ? 76 :
                    name=="重型" || name=="力量" || name=="鞭挞" ? 92 : 60;
                return new Rating { Value=value, Floor=value-20, Reason="模拟分数" };
            };
            Func<string[],Advice> read=pool=>separate
                ? OfferPlan.BySlot(s,new string[][]{null,null,pool},score)
                : OfferPlan.Cards(s,pool,score);
            string test = level+"级 / "+(upgrade ? "升阶" : separate ? "分栏" : "共享")+" / "+left+"次";
            bool early=level<18;
            var a=read(new[]{"厄运","循环往复"});
            Check(a.Tips.Length==3 && a.Tips[0].Highlight && a.Tips.Count(t=>t.Highlight)==1, test+" 改变首选");
            Check(early ? a.Refresh=="" && calls==0 && !a.Tips.Any(t=>t.Label=="可刷新")
                : a.Refresh.Contains(upgrade ? "右栏升阶找厄运" : "右栏刷新找厄运") && calls==1, test+" "+a.Refresh);
            string keep = !separate && left==1 ? "留住最后一次刷新" : "暂不刷新";
            Check(read(new[]{"循环往复"}).Refresh==keep, test+" 等级不能补出目标");
            foreach (var other in new[]{"重型","力量","鞭挞"}) {
                Check(read(new[]{"厄运",other}).Refresh.Contains(early ? other : "厄运"), test+" 同栏比较 "+other);
            }
            if (separate) {
                frame.CanReroll[1]=true;
                frame.SlotRemaining[1]=left;
                var split=OfferPlan.BySlot(s,new[]{null,new[]{"力量"},new[]{"厄运"}},score);
                Check(split.Refresh.Contains(early ? "中栏刷新找力量" : "右栏"), test+" 分栏比较 "+split.Refresh);
                frame.CanReroll[1]=false;
                frame.SlotRemaining[1]=0;
            }
            doom=80;
            Check(read(new[]{"厄运"}).Refresh==(early ? "" : keep), test+" 低分不追");
            frame.Names[0]="厄运";
            var shown=read(new[]{"循环往复"});
            Check(shown.Tips.Length==3 && shown.Tips[0].Highlight && shown.Refresh==keep, test+" 已显示的牌仍按当前收益判断");
        }

        internal static void Run() {
            Check(GameData.Augments["厄运"].Key=="GoH_PentakillAug_R", "大招名称绑定");
            foreach (int level in new[]{0,17,18,19})
            foreach (int left in new[]{1,2,3}) {
                Compare(level,false,false,left);
                Compare(level,true,false,left);
                Compare(level,true,true,left);
            }
            Console.WriteLine("五杀乐队：共享、分栏和升阶共36组等级与余量对照通过");
        }
    }
}
