using System;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;

namespace HexAssistant {
    internal static class RankReplay {
        static void Check(bool ok,string why) {
            if (!ok) throw new InvalidOperationException("部分技能："+why);
        }

        static string Sample(object abilities) {
            return SessionChecks.TimedSample(400,9).Replace("\"currentGold\"",
                "\"abilities\":"+new JavaScriptSerializer().Serialize(abilities)+",\"currentGold\"");
        }

        // 同一排不换牌，只把本人等级从17推进到18。池为测试输入。
        static void CheckBandLevel() {
            Func<int,string,string> response=(level,local)=>SessionChecks.TimedSample(900,level).Replace("\"currentGold\"",
                "\"level\":"+local+",\"abilities\":{\"R\":{\"abilityLevel\":3}},\"currentGold\"");
            string at17=response(17,"17"), at18=response(18,"18");
            foreach (string bad in new[]{"17","null","true","18.5","\"18\""})
                Check(PlayerParser.Parse(response(18,bad),"test",true)==null,"本人等级冲突或格式有误");
            using (var owned=RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var cards=RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|神射法师|坦克引擎",
                "刷新0次|刷新3次|刷新0次","")) {
                var engine=new Analysis();
                long time=0;
                int calls=0;
                Placement layout=null;
                Func<string,Advice> read=json=>engine.Read(json,"test",time+=100,new Size(1920,1080),1,
                    cards,new Point(160,90),owned,null,out layout,s=>{
                        calls++;
                        return new string[][] {null,new[]{"厄运"},null};
                    });
                Check(read(at17).Tips.Length==0,"不采纳初帧");
                var early=read(at17);
                Check(early.Tips.Length==3 && early.Refresh=="" && layout.Summary.IsEmpty,"17级只比较当前三张");
                Check(read(at18).Tips.Length==0 && calls==1,"升级首帧撤回并等待确认");
                Check(read(at18).Refresh.Contains("中栏刷新找厄运") && !layout.Summary.IsEmpty,"18级未按模拟池比较");
                Check(read(response(17,"18")).Tips.Length==0 && layout.Strips.Length==0 && layout.Summary.IsEmpty,
                    "等级冲突仍保留旧提示");
                Check(read(at18).Tips.Length==0 && calls==2,"冲突后不能单帧恢复");
                Check(read(at18).Refresh.Contains("厄运") && calls==3,"恢复后重新读取池");
                Console.WriteLine("五杀乐队：升级与等级冲突7帧，稳定后比较3次");
            }
        }

        internal static void CheckPanels() {
            CheckBandLevel();
            var q=new {abilityLevel=4};
            var w=new {abilityLevel=1};
            var e=new {abilityLevel=2};
            foreach(object bad in new object[]{null, -1, -2, 7, true, "4", 1.5}) {
                var raw=Sample(new {Q=q,W=w,E=e,R=new {abilityLevel=bad}});
                var player=PlayerParser.Parse(raw,"test",true);
                Check(player.AbilityRanks.SequenceEqual(new[]{4,1,2,-1}),"异常等级污染其他技能");
                Check(Synergy.Rate(new Snapshot {Player=player},"厄运")==null,"缺失不能视为未学习");
            }
            Check(PlayerParser.Parse(Sample(new {Q=new {abilityLevel=7}}),"test",true).AbilityRanks==null,"全缺");
            string noR=Sample(new { Q=q,W=w,E=e });
            string noW=Sample(new { Q=q,E=e,R=w });
            string noQ=Sample(new { W=w,E=e,R=w });
            string higher=Sample(new { Q=q,E=new {abilityLevel=5},R=w });
            var pool=new string[][] { null,new[]{"重型"},null };
            using (var owned=RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var refresh=RegionReaderChecks.Draw(960,380,32,false,"选择强化","活力焕发|火上浇油|神射法师",
                "刷新0次|刷新2次|刷新0次",""))
            using (var current=RegionReaderChecks.Draw(960,380,32,false,"选择强化","重型|循环往复|火上浇油",
                "刷新0次|刷新0次|刷新0次","")) {
                var engine=new Analysis();
                long time=0;
                Placement layout=null;
                Func<string,Bitmap,Advice> read=(json,frame)=>engine.Read(json,"test",time+=100,new Size(1920,1080),1,
                    frame,new Point(160,90),owned,null,out layout,s=>pool);
                Func<string,Bitmap,Advice> twice=(json,frame)=>{
                    Check(read(json,frame).Tips.Length==0,"改变后未撤旧建议");
                    return read(json,frame);
                };
                var a=twice(noR,current);
                Check(a.Tips.Length==3 && a.Tips[0].Highlight && layout.Strips.Length==3,"无关大招影响当前 Q 牌");
                Check(twice(noW,current).Tips.Length==0 && layout.Strips.Length==0,"W 可能反超");
                Check(twice(higher,current).Tips.Length==3,"E 已更高，无需知道 W");
                Check(twice(noQ,current).Tips.Length==0,"不可复用之前的 Q 等级");
                var seen=twice(noR,refresh);
                Check(seen.Tips.Length==3 && seen.Refresh=="","同局已经展示过重型，不追离场目标");
                engine.Reset();
                var chase=twice(noR,refresh);
                Check(chase.Refresh=="中栏刷新找重型，余2次" && !layout.Summary.IsEmpty,
                    "目标证据已齐，实际提示="+chase.Refresh+" 贴条="+chase.Tips.Length+" 摘要="+layout.Summary);
                var unclear=twice(noW,refresh);
                Check(unclear.Tips.Length==3 && unclear.Refresh=="" && layout.Summary.IsEmpty,"保留当前三选，撤回不明目标");
                Check(twice(noQ,refresh).Refresh=="" && layout.Summary.IsEmpty,"不能断言收益过低");
                Check(twice(noR,refresh).Refresh.Contains("重型"),"恢复后未重新比较");
                Console.WriteLine("技能单槽缺失：7 种异常值，18 帧当前候选与刷新目标核对通过");
            }
        }

        // 每份完整响应只在内存里依次遮去一格。原始值用于核对，不能传给缺格侧的评分。
        internal static int Run() {
            Console.InputEncoding=new System.Text.UTF8Encoding(false);
            string line;
            int rows=0, same=0, rejected=0, early=0, chase=0, compared=0;
            var missing=new int[4];
            var names=new[]{"重型","力量","鞭挞","厄运"};
            while ((line=Console.ReadLine())!=null) {
                var player=PlayerParser.Parse(line,"history",true);
                if (player==null || player.AbilityRanks==null || player.AbilityRanks.Any(n=>n<0)) return 1;
                var ranks=player.AbilityRanks;
                player.ExpectedPicks=0;
                // 复用真实等级和背包，三张候选及中栏可刷目标为测试指定。
                var band=new Snapshot { Ready=true, Player=player, Phase=Phase.Cards,
                    Current=new Frame {Phase=Phase.Cards,Names=new[]{"火上浇油","神射法师","坦克引擎"},
                        CanReroll=new[]{false,true,false}, SlotRemaining=new[]{0,3,0}} };
                var result=OfferPlan.BySlot(band,new string[][]{null,new[]{"厄运"},null});
                if (player.Level<18) {
                    Check(result.Refresh=="","18级前不应使用含厄运的测试池");
                    early++;
                } else if (result.Refresh.Contains("厄运")) chase++;
                if (result.Tips.Length==3) compared++;
                var state=new Snapshot { Ready=true, Player=player, Phase=Phase.Cards,
                    Current=new Frame {Phase=Phase.Cards,Tier="金色",Names=new[]{"重型","循环往复","火上浇油"}} };
                rows++;
                for (int slot=0; slot<4; slot++) {
                    state.Current.Names[0]=names[slot];
                    player.AbilityRanks=ranks;
                    var before=OfferPlan.Cards(state,null);
                    Check(before.Tips.Length==3,"完整对照组缺失");
                    player.AbilityRanks=null;
                    Check(OfferPlan.Cards(state,null).Tips.Length==0,"丢弃全部技能时应静默");
                    for (int hole=0; hole<4; hole++) {
                        player.AbilityRanks=(int[])ranks.Clone();
                        player.AbilityRanks[hole]=-1;
                        var after=OfferPlan.Cards(state,null);
                        if (after.Tips.Length==0) { missing[hole]++; rejected++; continue; }
                        Check(hole!=slot && after.Tips.Length==3 && after.Refresh==before.Refresh,"缺失目标时仍给建议");
                        for(int i=0;i<3;i++) {
                            Tip a=before.Tips[i],b=after.Tips[i];
                            Check(a.Title==b.Title && a.Reason==b.Reason && a.Label==b.Label && a.Highlight==b.Highlight,"首选或说明与完整记录不同");
                        }
                        same++;
                    }
                }
            }
            Console.WriteLine("历史={0} 遮一槽={1} 保持一致={2} 静默={3} 按缺失 QWER 静默={4}",rows,rows*16,same,rejected,String.Join("/",missing));
            Console.WriteLine("模拟池：三选比较={0} 18级前不出刷新建议={1} 18级起追厄运={2}",compared,early,chase);
            return rows>0 && same>0 && same+rejected==rows*16 && missing[3]==rows ? 0 : 1;
        }
    }
}
