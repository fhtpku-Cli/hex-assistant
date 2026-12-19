using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class TearBudgetChecks {
        static void Check(bool ok,string why) {
            if (!ok) throw new Exception("买泪时机："+why);
        }

        static readonly int price = GameData.Items[3070].Price;
        static void Samples() {
            var shop=new Frame { Phase=Phase.Shop, Anchors=new[]{new Rectangle(0,0,720,300)} };
            var cards=new Frame { Phase=Phase.Cards, Names=new[]{"火上浇油","循环往复","坦克引擎"},
                Anchors=new[]{new Rectangle(1,1,5,5),new Rectangle(7,1,5,5),new Rectangle(13,1,5,5)} };
            int changes=0, kept=0;
            foreach(string hero in new[]{"瑞兹","卡萨丁","艾尼维亚","卡西奥佩娅","伊泽瑞尔","杰斯","斯莫德"})
            foreach(bool up in new[]{true,false})
            foreach(string kind in new[]{"选卡","空包","已有泪","泪系成装","普通成装","冲突组件","法力转换","任务","双转"}) {
                int[] bag=new int[0];
                string[] list=new string[0];
                switch(kind) {
                    case "已有泪": bag=new[]{3070}; break;
                    case "泪系成装": bag=new[]{3042}; break;
                    case "普通成装": bag=new[]{3089}; break;
                    case "冲突组件": bag=new[]{3155}; break;
                    case "法力转换": list=new[]{"没法力，没问题"}; break;
                    case "任务": list=new[]{"钢化你心"}; break;
                    case "双转": list=new[]{"物理转魔法","魔法转物理"}; break;
                }
                var owned=new Frame { Phase=Phase.Chosen,Names=list };
                var panel=kind=="选卡" ? cards : shop;
                var p=new Player { Champion=hero, Session="金", Level=5, Items=bag, Gold=up ? price-1 : price, ExpectedPicks=list.Length };
                var tracker=new RoundTracker();
                long now=0;
                Func<Snapshot> next=()=>tracker.Follow(panel,owned,p,list.Length,now+=100);
                Check(!next().Ready,"首帧");
                var before=next();
                p.Gold+=up ? 1 : -1;
                var edge=next();
                var after=next();
                bool flip=kind=="空包" || (kind=="冲突组件" && (hero=="伊泽瑞尔" || hero=="杰斯" || hero=="斯莫德"));
                Check(before.Ready && after.Ready && edge.Ready!=flip,hero+kind+up);
                if (flip) changes++; else kept++;
                if (panel==cards) {
                    var request=RoundTracker.PoolRequest(edge);
                    request.Player.Gold++;
                    Check(!RoundTracker.SameRequest(edge,request),"不能篡改查询副本");
                    continue;
                }
                Func<Snapshot,string> target=s=>String.Join("/",ItemPlan.Shop(s).Tips.Select(t=>t.Title));
                if (flip) Check(target(up ? after : before)=="女神之泪" && target(up ? before : after)!="女神之泪",hero+kind);
                else Check(target(before)==target(edge) && target(after)==target(edge) && target(edge)!="女神之泪",hero+kind);
            }
            Console.WriteLine("跨过买泪价格：保持={0} 重新确认={1}",kept,changes);
        }

        static string Body(int gold,bool owned=false) {
            string json=SessionChecks.TimedSample(120,5,gold).Replace("芮尔","瑞兹");
            return owned ? json.Replace(@"""items"":[]",@"""items"":[{""slot"":0,""itemID"":3070}]") : json;
        }

        static void Sequence(TestOwner owner,Bitmap shop,Bitmap cards,bool split,bool busy) {
            long now=0;
            using (var host=new SessionHost(owner,null,()=>now))
            using (var input=new SessionInput(host)) {
                Action<string,Bitmap,bool> send=(body,image,accepted)=>{
                    bool sent;
                    if (split) {
                        Check(input.Response(body,now+=40),"响应");
                        sent=input.Frame(image,1,now+=10);
                    } else {
                        now+=50;
                        sent=host.SubmitTimed(body,image,1,now,now);
                    }
                    Check(sent==accepted,"忙闲");
                };
                string below=Body(price-1), above=Body(price), bought=Body(0,true);
                Action<string,Bitmap> read=(body,image)=>{send(body,image,true); SessionChecks.Drain(host);};
                Action<string,string> change=(body,target)=>{
                    send(body,shop,true); Check(!host.Visible,"条件变化立即隐藏");
                    SessionChecks.Drain(host); Check(!host.Visible,"单帧不能确认");
                    read(body,shop);
                    Check(host.Visible && host.Current.Tips.Single().Title==target,"预期 "+target);
                };
                read(below,cards); read(below,cards);
                Check(host.Visible && host.Current.Tips.Length==3,"稳定选牌");
                if (busy) send(below,cards,true);
                send(above,cards,!busy); Check(host.Visible,"攒够买泪不能打断选牌");
                SessionChecks.Drain(host); Check(host.Visible,"选牌完成");
                read(below,shop); read(below,shop);
                Check(host.Visible && host.Current.Tips.Single().Title!="女神之泪","金币不足");
                change(above,"女神之泪");
                change(bought,"大天使之杖");
                if (busy) send(bought,shop,true);
                send(Body(price,true),shop,!busy); Check(host.Visible,"已有泪不闪烁");
                SessionChecks.Drain(host);
                Check(host.Visible && host.Current.Tips.Single().Title=="大天使之杖","已有泪续读");
                change(Body(price*2),"女神之泪");
            }
        }

        internal static void Run() {
            Samples();
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None,Opacity=0,ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(-23000,-24000,1440,810) })
            using (var panel=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var history=RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var choices=RegionReaderChecks.Draw(1080,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎","刷新1次|刷新0次|刷新2次",""))
            using (var shop=SessionChecks.Compose(owner.ClientSize,panel,history))
            using (var cards=SessionChecks.Compose(owner.ClientSize,choices,history)) {
                Check(!owner.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"必须离屏");
                owner.Show();
                foreach(bool split in new[]{true,false}) foreach(bool busy in new[]{true,false})
                    Sequence(owner,shop,cards,split,busy);
                owner.Close();
            }
            Console.WriteLine("离屏买泪：选牌、跨价、买入、再攒够、撤销，四种时序");
        }
    }
}
