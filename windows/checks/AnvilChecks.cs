using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class AnvilChecks {
        const string Top="属性叠属性叠属性！";
        static readonly string[] Names={"属性！","属性叠属性！",Top};
        static readonly string[] Tiers={"银色","金色","棱彩"};

        static void Check(bool ok,string why) {
            if (!ok) throw new Exception("锻造器："+why);
        }

        static Rating Chain(Snapshot s,bool bonus) {
            Rating prior=null;
            for (int i=0; i<Names.Length; i++) {
                string name=Names[i], count=(i+2)+"个";
                var a=GameData.Augments[name];
                var r=Synergy.Rate(s,name);
                Check(a.Tier==Tiers[i] && a.ImmediateAmount==i+2 && a.Text.Contains(count),name+" 目录");
                Check(r!=null && !r.Inactive && r.Value>=r.Floor && r.Reason.Length<=17 && r.Reason.Contains(count),name+" 理由");
                Check((r.Reason.Contains("多刷") || r.Reason.Contains("刷新"))==(i==2 && bonus),name+" 时机");
                if (i==2 && bonus) Check(r.Reason.Contains("下轮各栏"),"当轮不能加次数");
                if (prior!=null) Check(r.Value>prior.Value && r.Floor>prior.Floor,name+" 收益倒挂");
                prior=r;
            }
            return prior;
        }

        static void Pool(Snapshot s) {
            var f=s.Current;
            foreach (string chosen in Names) {
                s.Player.ExpectedPicks=1; s.Chosen=new[]{chosen};
                f.Names=new[]{"小丑学院","回归基本功","大腕"}; f.Tier="棱彩";
                f.CanReroll=new bool[3]; f.SlotRemaining=new int[3]; f.Golden=new bool[3];
                var a=OfferPlan.BySlot(s,null);
                Check(a.Tips.Length==3 && a.Refresh=="刷新已用完" && a.Tips.All(t=>t.Label!="可刷新"),chosen+" 不能补次数");
            }
            s.Player.ExpectedPicks=0; s.Chosen=new string[0];
            for (int tier=0;tier<2;tier++) {
                f.Tier=Tiers[tier];
                f.Names=GameData.Augments.Values.Where(a=>a.Tier==f.Tier && !Names.Contains(a.Name))
                    .Select(a=>new{a.Name,Rate=Synergy.Rate(s,a.Name)}).Where(x=>x.Rate!=null && !x.Rate.Inactive)
                    .OrderBy(x=>x.Rate.Value).ThenBy(x=>x.Name,StringComparer.Ordinal).Take(3).Select(x=>x.Name).ToArray();
                f.CanReroll=new[]{true,true,true};
                for (int i=tier+1;i<3;i++) {
                    var target=new[]{Names[i]};
                    f.Remaining=2; f.SlotRemaining=null; f.Golden=null;
                    var shared=OfferPlan.Cards(s,target);
                    f.Remaining=-1; f.SlotRemaining=new[]{2,2,2}; f.Golden=new bool[3];
                    var separate=OfferPlan.BySlot(s,new[]{target,target,target});
                    foreach (var a in new[]{shared,separate})
                        Check(a.Tips.Length==3 && a.Refresh=="" && a.Tips.All(t=>t.Label!="可刷新"),"普通刷新不能跨档");
                }
            }
        }

        // 分别拿普通装备、进化装备与任务奖励，同一排只让中栏可刷。
        static void Screen(string names,string target,int[] items,bool[] want) {
            var engine=new Analysis();
            var size=new Size(1920,1080);
            using (var owned=RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var panel=RegionReaderChecks.Draw(1080,380,32,false,"选择强化",names,"刷新0次|刷新3次|刷新0次",""))
            using (var image=SessionChecks.Compose(size,panel,owned))
            for (int i=0;i<items.Length*2;i++) {
                var body=AnalysisChecks.Sample("Lux").Replace("3084",items[i/2].ToString()).Replace(@"""level"":9",@"""level"":16");
                var frame=engine.Scan(body,"装备进度",image);
                Check(frame!=null && frame.Player.Level==16 && frame.Player.Items.Single()==items[i/2] &&
                    String.Join("|",frame.Panel.Names)==names,"自绘整窗读数 "+names);
                Placement layout;
                var a=engine.Commit(frame,120*(i+1),1,out layout,null,s=>new string[][]{null,new[]{target},null});
                if (i%2==0) Check(a.Tips.Length==0 && a.Refresh=="" && layout.Summary.IsEmpty,"换装单帧");
                else {
                    bool roll=want[i/2];
                    string expected=roll ? "中栏刷新找"+target+"，余3次" : "暂不刷新";
                    Check(a.Tips.Length==3 && a.Refresh==expected && !layout.Summary.IsEmpty &&
                        (a.Tips[1].Label=="可刷新")==roll,target+" 装备 "+items[i/2]+" 输出 "+a.Refresh);
                }
            }
        }

        internal static void Run() {
            foreach (string hero in new[]{"Jax","Lux"}) foreach (var bag in new[]{new int[0],new[]{3153,3071,3031,3124,6676}}) {
                var s=new Snapshot {Ready=true,Phase=Phase.Cards,Current=new Frame{Phase=Phase.Cards},
                    Player=new Player{Champion=hero,Level=6,Items=bag}};
                var first=Chain(s,true);
                s.Player.Level=12; Chain(s,true);
                s.Player.Level=16; var late=Chain(s,false);
                Check(first.Value>late.Value && first.Floor==late.Floor,"下轮只加上限");
                s.Player.Level=9; s.Player.ExpectedPicks=3; s.Chosen=new[]{"家园卫士","灵巧","循环往复"};
                Check(Chain(s,false).Value==late.Value,"已选三项不预支下轮");
                Pool(s);
            }
            const string prism="利刃华尔兹|回归基本功|小丑学院";
            Screen(prism,Top,new[]{3042},new[]{true});
            Screen(prism,"尊我为王",new[]{3070,3004,3042,228002},new[]{false,true,true,false});
            Screen("星界躯体|坦克引擎|火上浇油","捐赠",new[]{3070,3004,3042},new[]{true,false,false});
            Console.WriteLine("锻造收益 48 项，装备与刷新 16 帧，含进化、任务奖励和跨档反例");
        }
    }
}
