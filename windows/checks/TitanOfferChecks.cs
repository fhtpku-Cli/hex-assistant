using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class TitanOfferChecks {
        const string Target = "保持坚定";

        static void Check(bool ok, string why) {
            if (!ok) throw new Exception("保持坚定：" + why);
        }

        static void LaterPicks() {
            var app = new Analysis(OpeningStream.References());
            var row = new[]{Target,"虹吸","孤勇者"};
            var next = new[]{"坚不可破","秘术卫士","海洋龙魂"};
            var prior = new[]{"家园卫士"};
            var both = new[]{prior[0],Target};
            string json = AnalysisChecks.Sample("Lux");
            long t = 0;
            Snapshot seen = null;
            Func<Bitmap,Advice> pair = scene => {
                seen = null;
                Placement place;
                Func<Advice> read = () => app.Commit(app.Scan(json,"连续",scene),t+=100,1,out place,
                    sharedPool:s=>{seen=s; return null;});
                Check(read().Tips.Length==0 && seen==null,"首帧不可展示 " + t);
                return read();
            };
            Check(GameData.Augments[Target].SmallIcon==GameData.Augments[row[1]].SmallIcon,"同图对照失效");
            foreach (int slot in new[]{0,1}) {
                app.Reset();
                using (var offer=SharedFlowChecks.Scene(row,-1,false,prior))
                using (var mark=SharedFlowChecks.Scene(row,slot,false,both))
                using (var after=SharedFlowChecks.Scene(next,-1,false,both)) {
                    Check(pair(offer).Tips.Length==3 && !seen.TitanResists,"选前不计");
                    Check(pair(mark).Tips.Length==0,"选中时静默");
                    var tips=pair(after).Tips;
                    Check(tips.Length==3 && seen.Chosen.SequenceEqual(new[]{prior[0],row[slot]}) &&
                        seen.TitanResists==(slot==0),"同图按选中槽位消歧");
                    Check(tips[0].Reason.Contains("放大")== (slot==0),"护甲理由");
                    if(slot!=0) continue;
                    var copy=RoundTracker.PoolRequest(seen);
                    Check(copy.TitanResists && RoundTracker.SameRequest(seen,copy),"查池副本");
                    copy.TitanResists=false;
                    Check(!RoundTracker.SameRequest(seen,copy),"查池结果不得篡改双抗证据");
                    foreach(string n in new[]{"坚不可破","秘术卫士","超坚定风采","蛋白粉奶昔"}) {
                        var a=Synergy.Rate(seen,n); var b=Synergy.Rate(copy,n);
                        Check(a.Value>b.Value && a.Floor>b.Floor,n+"未考虑已确认双抗");
                    }
                }
            }
            var tracker=new RoundTracker();
            var hero=new Player{Champion="Lux",Session="甲",Level=9,ExpectedPicks=-1};
            var cards=new Frame{Phase=Phase.Cards,Names=next,Tier="银色",
                Anchors=Enumerable.Range(0,3).Select(i=>new Rectangle(i*110,0,100,80)).ToArray()};
            Func<string[],Snapshot> readIcons=names=>tracker.FollowIcons(cards,
                new Frame{Phase=Phase.Chosen,Names=names},hero,names.Length,t+=100);
            Func<string[],bool> verify=names=>{
                readIcons(names); var s=readIcons(names);
                Check(s.Ready && s.Chosen.SequenceEqual(names),"名单未确认 " + t + " " + String.Join("/",names));
                return s.TitanResists;
            };
            Action<string[]> pick=names=>tracker.FollowPick(new Frame{Phase=Phase.Chosen,Names=names},hero,names.Length,t+=100,row);
            Check(!verify(both),"重连不猜顺序");
            tracker.Reset();
            verify(new string[0]); pick(new[]{Target}); pick(new[]{Target});
            Check(!verify(new[]{Target,prior[0]}),"首选后追加不能补算");
            tracker.Reset();
            verify(prior); pick(both); pick(both);
            Check(verify(both),"已确认非首项");
            tracker.Interrupt();
            Check(verify(both),"同局重新看清名单");
            tracker.HoldGrant(hero,t+=100,RandomGrant.Box);
            var wrong = new[]{"火上浇油","循环往复"};
            Check(!readIcons(wrong).Ready && !readIcons(wrong).Ready,"金色不能冒充盒子结果");
            Check(!verify(new[]{"大地苏醒","尤里卡"}),"盒子替换");
            tracker.Reset(); verify(prior); pick(both); pick(both);
            Check(verify(both),"换局前应已确认");
            hero.Session="乙";
            Check(!verify(both),"换局不复用");
            Console.WriteLine("保持坚定：同图两槽 12 帧、4 种后续组合及替换、重连和换局通过");
        }

        // 模拟重连，只提供当下读到的已选，不提供曾经选过第一项的标记。
        internal static void Run() {
            LaterPicks();
            var engine = new Analysis();
            var json = AnalysisChecks.Sample("Rell");
            string session = "首局";
            long time = 0;
            int calls = 0;
            bool supply = true;
            Placement layout = null;
            Func<Bitmap,Bitmap,Advice> read = (panel,owned) => engine.Read(json,session,time+=125,
                new Size(1920,1080),1,panel,new Point(280,100),owned,null,out layout, state => {
                    calls++;
                    return supply ? new string[][] {null,null,new[]{Target}} : null;
                });
            Func<Bitmap,Bitmap,Advice> pair = (panel,owned) => {
                int before = calls;
                Check(read(panel,owned).Tips.Length == 0 && layout.Strips.Length == 0 && calls == before,
                    "切换时不应保留或提前查池 " + time);
                var result = read(panel,owned);
                Check(result.Tips.Length == 3 && layout.Strips.Length == 3 && calls == before+1,
                    "第二帧没有完成读取 " + time);
                return result;
            };
            const string row = "海洋龙魂|练腿日|大力";
            const string options = "刷新0次|刷新0次|刷新3次";
            using (var empty = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","家园卫士"))
            using (var lost = RegionReaderChecks.Draw(640,210,32,false,"已选强化2","家园卫士"))
            using (var two = RegionReaderChecks.Draw(640,210,32,false,"已选强化2","家园卫士|火上浇油"))
            using (var pool = RegionReaderChecks.Draw(960,380,32,false,"选择强化",row,options,""))
            using (var less = RegionReaderChecks.Draw(960,380,32,false,"选择强化",row,"刷新0次|刷新0次|刷新2次",""))
            using (var show = RegionReaderChecks.Draw(960,380,32,false,"选择强化","孤勇者|练腿日|保持坚定",options,"")) {
                Check(pair(pool,empty).Refresh == "暂不刷新", "首轮误算即时双抗");
                Check(pair(pool,one).Refresh == "右栏刷新找保持坚定，余3次", "非首项未计入追刷");
                supply = false;
                var noPool = read(pool,one);
                Check(noPool.Tips.Length == 3 && noPool.Refresh == "" && layout.Summary.IsEmpty, "池缺失后仍建议刷新");
                supply = true;
                Check(pair(less,one).Refresh == "暂不刷新", "剩两次未重算");
                int prior = calls;
                for (int i=0;i<2;i++) Check(read(pool,lost).Tips.Length == 0 && calls == prior, "名单不完整仍查池");
                Check(pair(pool,two).Refresh.Contains(Target), "第三项漏算即时双抗");
                var after = pair(show,two);
                Check(after.Tips.Single(t=>t.Highlight).Title == Target && after.Tips[2].Reason.Contains("20"),
                    "实际出现时未沿用同一收益判断");
                session = "换局";
                var fresh = pair(show,empty);
                Check(fresh.Tips.Single(t=>t.Highlight).Title == "孤勇者" && !fresh.Tips[2].Reason.Contains("20"),
                    "换局后仍保留补偿");
            }
            Console.WriteLine("保持坚定：15 帧自绘选卡、缺池、缺名单、余次改变与换局通过");
        }
    }
}
