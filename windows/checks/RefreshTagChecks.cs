using System;
using System.Linq;

namespace HexAssistant {
    internal static class RefreshTagChecks {
        static void Check(bool ok, string reason) {
            if (!ok) throw new Exception("刷新排除标签：" + reason);
        }

        static Snapshot Sample(string hero, string[] names, bool separate) {
            var frame = new Frame { Phase=Phase.Cards, Tier=GameData.Augments[names[0]].Tier, Names=names,
                CanReroll=names.Select((_,i)=>i==1).ToArray(), Remaining=separate ? -1 : 3,
                SlotRemaining=separate ? names.Select((_,i)=>i==1 ? 3 : 0).ToArray() : null };
            return new Snapshot { Ready=true, Phase=Phase.Cards, Current=frame,
                Player=new Player { Champion=hero, Level=9, Items=new[]{3084} } };
        }

        internal static void Run() {
            foreach (int count in new[]{3,4})
            foreach (bool separate in new[]{false,true}) {
                var names = new[]{"活力焕发","火上浇油","神射法师","超强大脑"}.Take(count).ToArray();
                var s = Sample("芮尔",names,separate);
                Func<string[],Advice> read = pool => separate
                    ? OfferPlan.BySlot(s, names.Select((_,i)=>i==1 ? pool : null).ToArray())
                    : OfferPlan.Cards(s,pool);
                foreach (var pool in new[]{ new[]{"高压锅"}, new[]{"高压锅","循环往复"},
                    new[]{"升级：耀光"}, new[]{"全心为你"}, new[]{"老练狙神"} }) {
                    var a = read(pool);
                    Check(a.Refresh=="" && a.Tips.Length==count && a.Tips.All(t=>t.Label!="可刷新"),
                        "冲突项不能支持刷新或不刷 " + pool[0]);
                }
                Check(read(new[]{"高压锅","钢化你心"}).Refresh.Contains("钢化你心"), "保留有独立证据的提升");
                Check(read(new[]{"循环往复"}).Refresh=="暂不刷新", "完整低收益池保留不刷判断");
                Check(read(null).Refresh=="", "标签和兜底表不能补出候选池");
                names[1]="高压锅";
                var shown = read(null);
                Check(shown.Tips.Length==count && shown.Tips[1].Highlight && shown.Tips[1].Title==names[1],
                    "已出现的牌不得被静态标签推翻");
            }
            var gold = Sample("镕铁少女", new[]{"活力焕发","冰寒","神射法师"},true);
            gold.Current.Golden = new[]{false,true,false};
            var pools = new string[][]{null,new[]{"高压锅"},null};
            Check(OfferPlan.BySlot(gold,pools).Refresh=="", "升阶目标也应核对称号对应的英雄");
            pools[1]=new[]{"高压锅","不动如山"};
            Check(OfferPlan.BySlot(gold,pools).Refresh.Contains("升阶找不动如山"), "银升金仍可保留其他目标");
        }

        // 只测试引擎如何处理外部传入的候选。固定足以追刷的分数，不估计实际出现率。
        internal static void Sweep() {
            int conflict=0, partial=0, passed=0, early=0;
            var heroes = GameData.Heroes.Values.Distinct().ToArray();
            foreach (var target in GameData.Augments.Values) {
                var names = GameData.Augments.Values.Where(a=>a.Tier==target.Tier && a!=target)
                    .Select(a=>a.Name).Take(3).ToArray();
                foreach (var hero in heroes) {
                    var s=Sample(hero.Alias,names,false);
                    int calls=0;
                    Func<Snapshot,string,Rating> score=(state,name)=>{
                        if (name==target.Name) calls++;
                        return new Rating { Value=name==target.Name ? 98 : (name==names[0] ? 68 : 30),
                            Floor=35, Reason="模拟机制" };
                    };
                    if (target.Name=="厄运") {
                        var before=OfferPlan.Cards(s,new[]{target.Name},score);
                        Check(before.Tips.Length==3 && calls==0 && before.Refresh=="", hero.Alias+" / 9级厄运");
                        early++;
                        s.Player.Level=18;
                    }
                    var result=OfferPlan.Cards(s,new[]{target.Name},score);
                    int overlap=hero.ExcludedTags & target.Tags;
                    Check(result.Tips.Length==3 && (overlap==0 ? calls==1 && result.Refresh.Contains(target.Name)
                        : calls==0 && result.Refresh==""), hero.Alias+" / "+target.Name);
                    if (overlap==0) passed++;
                    else { conflict++; if (overlap!=target.Tags) partial++; }
                }
            }
            Check(conflict>0 && partial>0 && passed>0 && early==heroes.Length, "排除标签或对照组缺失");
            Console.WriteLine("另测9级厄运不追={0}",early);
            Console.WriteLine("刷新标签组合={0} 冲突={1} 其中部分相交={2} 无相交={3}",conflict+passed,conflict,partial,passed);
        }
    }
}
