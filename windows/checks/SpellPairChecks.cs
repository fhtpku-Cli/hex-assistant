using System;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;

namespace HexAssistant {
    internal static class SpellPairChecks {
        static void Check(bool ok, string reason) {
            if (!ok) throw new Exception("双槽技能：" + reason);
        }

        static object Spell(string key, string label) {
            return new { rawDisplayName="GeneratedTip_"+key+"_DisplayName", displayName=label };
        }
        static readonly object flash = Spell("SummonerSpell_SummonerFlash", "闪现");
        static readonly object snow = Spell("SummonerSpell_SummonerSnowball", "标记");
        static readonly object ghost = Spell("SummonerSpell_SummonerHaste", "幽灵疾步");
        static readonly object rocket = Spell("Spell_Augment_GetJinxed", "罪恶快感！");

        static string Body(object first, object second) {
            var pair = new { summonerSpellOne=first, summonerSpellTwo=second };
            return AnalysisChecks.Sample("Lux").Replace(@"""level"":9",
                @"""level"":9,""summonerSpells"":"+new JavaScriptSerializer().Serialize(pair));
        }

        static Snapshot State(object first, object second) {
            var p = PlayerParser.Parse(Body(first,second), "技能", true);
            p.ExpectedPicks=0;
            return new Snapshot { Ready=true, Player=p, Phase=Phase.Cards,
                Current=new Frame { Phase=Phase.Cards, Names=new[]{"火上浇油","循环往复","弹球"},
                    CanReroll=new[]{false,false,true}, SlotRemaining=new[]{0,0,2}, Golden=new bool[3] } };
        }

        static void Pairs() {
            // 只有第二槽由缺失变为幽灵疾步，闪现与标记的存在性均不变。
            var partial=State(flash,null).Player;
            var full=State(flash,ghost).Player;
            Check(!partial.SpellsKnown && full.SpellsKnown && partial.HasFlash && full.HasFlash &&
                !partial.HasSnowball && !full.HasSnowball,"单独补全双槽证据");
            Check(!RoundTracker.SameBuild(partial,full) && RoundTracker.SameBuild(partial,full,true),
                "技能证据变化只要求选牌重新确认");
            var choices = new[]{flash,snow,ghost,rocket};
            foreach (var first in choices) foreach (var second in choices) {
                if (first==second) continue;
                var s=State(first,second);
                Check(s.Player.SpellsKnown, "完整技能槽");
                foreach (string name in new[]{"闪光弹","闪现向前","冰雪爆裂","弹球"}) {
                    object required = name.StartsWith("闪", StringComparison.Ordinal) ? flash : snow;
                    var r=Synergy.Rate(s,name);
                    Check(r!=null && r.Inactive==(first!=required && second!=required), name);
                }
                foreach (string name in new[]{"神圣雪球","下雪天","史上最大雪球","闪闪现现"})
                    Check(!Synergy.Rate(s,name).Inactive,"自带技能不能受影响 "+name);
                var request=RoundTracker.PoolRequest(s);
                Check(request.Player.SpellsKnown && RoundTracker.SameRequest(s,request),"查询副本");
                request.Player.SpellsKnown=false;
                Check(!RoundTracker.SameRequest(s,request),"证据变化应撤回");
            }
            foreach (var other in new object[]{null,flash,Spell("Passive_SummonerRevive_Kiwi","重生"),
                Spell("SummonerSpell_SummonerSnowball","幽灵疾步"), Spell("Unknown","标记"),
                new {rawDisplayName="GeneratedTip_SummonerSpell_SummonerHaste_DisplayName"},
                new {displayName="幽灵疾步"}, new {displayName=1}, ""}) {
                var s=State(flash,other);
                Check(!s.Player.SpellsKnown && s.Player.HasFlash && !s.Player.HasSnowball &&
                    OfferPlan.BySlot(s,null).Tips.Length==0,"缺证不得否定或补齐雪球");
            }
            var changed=State(flash,ghost);
            changed.Chosen=new[]{"下雪天"}; changed.Player.ExpectedPicks=1;
            changed.Current.Names[2]="升级：无尽之刃";
            var pool=new string[][] {null,null,new[]{"弹球"}};
            Check(!OfferPlan.BySlot(changed,pool).Refresh.Contains("弹球"),"单靠已选不得追刷");
            changed.Player=State(flash,snow).Player; changed.Player.ExpectedPicks=1;
            Check(OfferPlan.BySlot(changed,pool).Refresh.Contains("弹球"),"恢复标记后应可追刷");
        }

        static void Switch(string name, object missing, object present) {
            var engine=new Analysis();
            string row=name=="闪光弹" ? "家园卫士|下雪天|闪光弹" : "火上浇油|循环往复|"+name;
            using(var panel=RegionReaderChecks.Draw(1080,380,32,false,"选择强化",row,"刷新0次|刷新0次|刷新2次",""))
            using(var history=RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using(var image=SessionChecks.Compose(new Size(1920,1080),panel,history)) {
                int time=0;
                foreach (var slot in new[]{missing,null,missing,present,missing}) {
                    for(int i=0;i<2;i++) {
                        var frame=engine.Scan(Body(ghost,slot),"技能",image);
                        Check(frame!=null && String.Join("|",frame.Panel.Names)==row,"识别整排 "+name);
                        Placement layout;
                        var a=engine.Commit(frame,time+=130,1,out layout);
                        Check(a.Refresh=="" && layout.Summary.IsEmpty,"没有池不能补充刷新建议");
                        if (slot==null || i==0) {
                            Check(a.Tips.Length==0 && layout.Strips.Length==0,"缺证或换技能的首帧 "+name);
                            continue;
                        }
                        Check(a.Tips.Length==3 && layout.Strips.Length==3 && a.Tips.Any(t=>t.Highlight) &&
                            (a.Tips[2].Label=="不适合")== (slot==missing) && (slot!=missing || !a.Tips[2].Highlight),name+" 恢复");
                    }
                }
            }
        }

        internal static void Run() {
            Pairs();
            foreach(var name in new[]{"弹球","冰雪爆裂"}) Switch(name,flash,snow);
            foreach(var name in new[]{"闪光弹","闪现向前"}) Switch(name,snow,flash);
            Console.WriteLine("双槽技能：12种有序组合、9种缺证、4张强化切换40帧");
        }
    }
}
