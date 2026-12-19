using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class UltimateSourceChecks {
        const string Seal = "回归基本功";

        static void Check(bool ok, string what) {
            if (!ok) throw new Exception("大招来源：" + what);
        }

        static Rating Rate(string hero, string candidate, params string[] picked) {
            var s = new Snapshot { Player = new Player { Champion=hero, Level=11, ExpectedPicks=picked.Length }, Chosen=picked };
            var r = Synergy.Rate(s,candidate);
            Check(r != null && r.Reason.Length <= 17 && r.Floor <= r.Value, hero + candidate);
            return r;
        }

        static void Sources(string target, string lost, string reduced, string kept) {
            foreach (var hero in (lost + " " + reduced + " " + kept).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)) {
                bool off = lost.Split(' ').Contains(hero), weak = reduced.Split(' ').Contains(hero);
                var plain = Rate(hero,target);
                var after = Rate(hero,target,Seal);
                Check(plain.Value >= 80 && !plain.Inactive && after.Inactive == off, hero + target);
                Check(off || weak ? after.Value < 70 : after.Value == plain.Value, hero + " 封印后收益");
                var before = Rate(hero,Seal,target);
                Check((before.Value < Rate(hero,Seal).Value) == (off || weak), hero + " 反向选择");
                Check(before.Reason.Contains("浪费") == off && before.Reason.Contains("削弱") == weak, hero + " 反向说明");
            }
        }

        static void GeneralHaste() {
            foreach (string name in new[]{"急急小子","单曲红人","超负荷","急速之追求","回响施放","三重射击"}) {
                var s = new Snapshot { Player=new Player { Champion="Garen", Level=11, HighHaste=true } };
                var high = Synergy.Rate(s,name);
                var low = Rate("Garen",name);
                Check(high.Value > low.Value, name + " 需要急速对照");
                foreach (var source in new[]{Seal,"循环往复","无限循环往复"}) {
                    var fixedBonus = Rate("Garen",name,source);
                    s.Chosen = new[]{source};
                    s.Player.ExpectedPicks = 1;
                    var both = Synergy.Rate(s,name);
                    Check(fixedBonus.Value == high.Value && fixedBonus.Floor == high.Floor &&
                        both.Value == high.Value && both.Floor == high.Floor, source + name + " 重复或漏算");
                }
                foreach (var source in new[]{"终极循环往复","终极唤醒","面包和黄油","史上最大雪球","闪闪现现"})
                    Check(Rate("Garen",name,source).Value == low.Value, source + " 被当成通用急速");
            }
        }

        // 同一套装备和候选。仅在模拟中栏给出单个目标，下一排显示这张牌。
        static void Panels(string hero, string target, bool gold, bool retained) {
            var data = AnalysisChecks.Sample(GameData.Heroes[hero].Name);
            const string buttons = "刷新0次|刷新2次|刷新0次";
            string row = gold ? "神圣干预|老练狙神|星界躯体" : "练腿日|水果化|山脉龙魂";
            string arrival = row.Replace(gold ? "老练狙神" : "水果化",target);
            using (var first = RegionReaderChecks.Draw(960,380,32,false,"选择强化","回归基本功|大法师|利刃华尔兹",buttons,""))
            using (var zero = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1",Seal))
            using (var roll = RegionReaderChecks.Draw(960,380,32,false,"选择强化",row,buttons,""))
            using (var result = RegionReaderChecks.Draw(960,380,32,false,"选择强化",arrival,buttons,""))
            foreach (bool sealedR in new[]{false,true}) {
                var engine = new Analysis();
                Placement placement = null;
                long time=0;
                Func<Bitmap,Bitmap,Advice> next = (panel,owned) => engine.Read(data,"对照",time+=100,
                    new Size(1920,1080),1,panel,new Point(250,100),owned,null,out placement,
                    s => new[]{null,new[]{target},null});
                Func<Bitmap,Bitmap,Advice> pair = (panel,owned) => {
                    Check(next(panel,owned).Tips.Length == 0 && placement.Strips.Length == 0, hero + " 切换时未撤回");
                    var advice = next(panel,owned);
                    Check(advice.Tips.Length == 3 && placement.Strips.Length == 3, hero + " 未识别三栏");
                    return advice;
                };
                pair(first,zero);
                var chosen = sealedR ? one : zero;
                bool good = !sealedR || retained;
                var action = pair(roll,chosen);
                Check(action.Refresh.Contains(target) == good && (action.Tips[1].Label == "可刷新") == good,
                    hero + target + " 刷新错误 " + action.Refresh);
                var cards = pair(result,chosen);
                Check(cards.Tips[1].Title == target && cards.Tips[1].Highlight == good && cards.Tips.Any(t=>t.Highlight),
                    hero + target + " 落牌错误");
            }
        }

        static void LastRoll() {
            var f = new Frame { Phase=Phase.Cards, Tier="金色", Names=new[]{"急速之追求","老练狙神","尖端发明家"},
                CanReroll=new[]{false,true,false}, SlotRemaining=new[]{0,2,0} };
            var s = new Snapshot { Phase=Phase.Cards, Ready=true, Current=f,
                Player=new Player { Champion="Zyra", ExpectedPicks=1, Level=11 } };
            var pools = new[]{null,new[]{"仆从大师"},null};
            foreach (var pick in new[]{Seal,"循环往复","无限循环往复","终极循环往复","家园卫士"}) {
                s.Chosen = new[]{pick};
                f.SlotRemaining[1] = 2;
                Check(OfferPlan.BySlot(s,pools).Refresh.Contains("仆从大师"),pick + " 婕拉仍能用植物");
                f.SlotRemaining[1] = 1;
                var action = OfferPlan.BySlot(s,pools);
                bool keep = pick != "终极循环往复" && pick != "家园卫士";
                Check(action.Tips[0].Highlight && (keep ? action.Refresh == "暂不刷新" : action.Refresh.Contains("仆从大师")),
                    pick + " 未按通用急速和剩余次数重算");
            }
        }

        public static void Run() {
            LastRoll();
            Sources("仆从大师","Annie Ivern","","Zyra Malzahar Yorick Shaco Heimerdinger");
            Sources("旋转至胜","MonkeyKing","Samira Katarina","Garen Tryndamere");
            Sources("别停止引导","MissFortune Karthus Velkoz Katarina Jhin Malzahar","Nunu Warwick Xerath","FiddleSticks");
            foreach (string name in new[]{"终极刷新","终极循环往复","奥术公理","终极唤醒","终极不可阻挡","你摸不到",
                "最终形态","和我一起困在这里","精怪魔法","杀戮时间到了","厄运"})
                Check(Rate("Lux",name,Seal).Inactive && Rate("Lux",Seal,name).Value < Rate("Lux",Seal).Value, name);
            foreach (var order in new[]{new[]{"旋转至胜","别停止引导"},new[]{"别停止引导","旋转至胜"}})
                Check(Rate("Katarina",Seal,order).Reason.Contains("浪费"),"多个冲突与顺序无关");
            GeneralHaste();
            Panels("Annie","仆从大师",true,false);
            Panels("Zyra","仆从大师",true,true);
            Panels("MonkeyKing","旋转至胜",false,false);
            Panels("Garen","旋转至胜",false,true);
            Panels("MissFortune","别停止引导",false,false);
            Panels("FiddleSticks","别停止引导",false,true);
            Console.WriteLine("封印大招：22组技能来源、11项直接依赖、通用急速、72帧自绘刷新和落牌通过");
        }
    }
}
