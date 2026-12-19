using System;
using System.Drawing;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class ShopContinuityChecks {
        static void Check(bool ok,string reason) {
            if (!ok) throw new Exception("商店连续显示："+reason);
        }

        static string Stats(string data,string values) {
            return data.Replace(@"""currentGold""",@"""championStats"":{"+values+@"},""currentGold""");
        }

        static void SameShop(TestOwner owner,Bitmap shop,Bitmap cards,bool split,bool busy,
            string original,string changed,bool keep) {
            long now=0;
            using (var host=new SessionHost(owner,null,()=>now))
            using (var input=new SessionInput(host)) {
                Action<string,Bitmap> send=(body,image)=>{
                    if (split) {
                        Check(input.Response(body,now+=40),"本人响应");
                        if (body==changed && image==shop) Check(host.Visible==keep,"独立响应到达");
                        input.Frame(image,1,now+=10);
                    } else {
                        now+=50;
                        host.SubmitTimed(body,image,1,now,now);
                    }
                };
                send(original,shop); SessionChecks.Drain(host);
                send(original,shop); SessionChecks.Drain(host);
                Check(host.Visible,"初始商店");
                var old=host.Current.Tips[0];
                if (busy) send(original,shop);
                send(changed,shop);
                Check(host.Visible==keep,"新图抵达");
                SessionChecks.Drain(host);
                Check(host.Visible==keep,"识别完成");
                if (!keep) return;
                Check(host.Current.Tips[0].Title==old.Title && host.Current.Tips[0].Reason==old.Reason,"原目标或理由改变");
                send(changed,cards);
                Check(!host.Visible,"转到选牌未撤下");
                SessionChecks.Drain(host);
                Check(!host.Visible,"一帧选牌不能显示");
                send(changed,cards); SessionChecks.Drain(host);
                Check(host.Visible && host.Current.Tips.Length==3,"选牌恢复");
                if (busy) send(changed,cards);
                send(original,cards);
                Check(!host.Visible,"选牌时应核查完整属性");
                SessionChecks.Drain(host);
                Check(!host.Visible,"选牌旧结果返回");
            }
        }

        static void ResponseOnly(TestOwner owner, Bitmap shop, Bitmap cards, string original, string changed) {
            long now=0;
            using (var host=new SessionHost(owner,null,()=>now))
            using (var input=new SessionInput(host)) {
                input.Response(original,now=10); input.Frame(shop,1,now=20); SessionChecks.Drain(host);
                Check(!host.Visible,"首次开店仍需两张图");
                input.Response(changed,now=110); input.Frame(shop,1,now=120); SessionChecks.Drain(host);
                Check(host.Visible,"两张图出装条件一致");
                input.Response(original,now=700);
                now=860; host.Poll(); Check(host.Visible,"750毫秒边界");
                now=861; host.Poll(); Check(!host.Visible,"仅有响应不得延长寿命");
                input.Response(original,now=900); input.Frame(shop,1,now=910); SessionChecks.Drain(host);
                Check(!host.Visible,"过期后一帧不能重开");
                input.Response(original,now=980); input.Frame(shop,1,now=990); SessionChecks.Drain(host);
                Check(host.Visible,"重新开店");
                input.Response(changed,now=1050);
                Check(host.Visible,"变化不影响已显示装备");
                input.Frame(cards,1,now=1060);
                Check(!host.Visible,"收到离店图时立即撤回");
                input.Response(original,now=1090); SessionChecks.Drain(host);
                Check(!host.Visible,"换技能期间不得补交旧选牌");
            }
            var state=new Snapshot { Phase=Phase.Shop, Current=new Frame {Phase=Phase.Shop},
                Player=PlayerParser.Parse(original,"商店",true) };
            var copy=RoundTracker.PoolRequest(state);
            Check(RoundTracker.SameRequest(state,copy),"完整请求副本");
            copy.Player.AbilityRanks=new[]{1,1,1,1};
            Check(!RoundTracker.SameRequest(state,copy),"不得放宽请求变更检查");
        }

        internal static void Run() {
            string sample=SessionChecks.TimedSample(400,9);
            var mana=Stats(sample,@"""resourceType"":""MANA"",""resourceMax"":1199");
            Func<string,string> spell=raw=>sample.Replace(@"""level"":9",
                @"""level"":9,""summonerSpells"":{""summonerSpellOne"":{""rawDisplayName"":""GeneratedTip_SummonerSpell_"+raw+@"_DisplayName""}}");
            var unrelated=new[]{spell("SummonerFlash"),spell("SummonerSnowball"),
                sample.Replace(@"""currentGold""",@"""abilities"":{""Q"":{""abilityLevel"":3}},""currentGold"""),
                Stats(sample,@"""abilityHaste"":40")};
            var relevant=new[]{Stats(sample,@"""maxHealth"":5000"), Stats(sample,@"""abilityPower"":200"),
                mana,SessionChecks.TimedSample(400,10),sample.Replace(@"""items"":[]",@"""items"":[{""slot"":0,""itemID"":3084}]")};
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None,Opacity=0,ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(-23000,-24000,1440,810) })
            using (var panel=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var history=RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var choices=RegionReaderChecks.Draw(1080,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎","刷新1次|刷新0次|刷新2次",""))
            using (var shop=SessionChecks.Compose(owner.ClientSize,panel,history))
            using (var cards=SessionChecks.Compose(owner.ClientSize,choices,history)) {
                Check(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"必须离屏");
                owner.Show();
                ResponseOnly(owner,shop,cards,sample,unrelated[0]);
                foreach(bool busy in new[]{false,true}) foreach(bool split in new[]{true,false}) {
                    foreach(var body in unrelated) SameShop(owner,shop,cards,split,busy,sample,body,true);
                    SameShop(owner,shop,cards,split,busy,mana,mana.Replace("1199","1200"),true);
                    foreach(var body in relevant) SameShop(owner,shop,cards,split,busy,sample,body,false);
                    var ryze=SessionChecks.TimedSample(400,6,0).Replace("芮尔","瑞兹");
                    SameShop(owner,shop,cards,split,busy,ryze,ryze.Replace(@"""currentGold"":0",@"""currentGold"":1200"),false);
                }
                owner.Close();
            }
            Console.WriteLine("商店显示：无关变化20组连续显示，转回选牌逐一撤回，出装变化24组及时隐藏");
        }
    }
}
