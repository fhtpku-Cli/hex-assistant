using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;

namespace HexAssistant {
    public static class AnalysisChecks {
        static void Check(bool ok, string reason) {
            if (!ok) throw new InvalidOperationException("集成检查：" + reason);
        }

        internal static string Sample(string champion, object stats = null) {
            const string id = "测试#001";
            return new JavaScriptSerializer().Serialize(new {
                gameData = new { gameMode = "KIWI", mapNumber = 12 }, activePlayer = new { riotId = id, currentGold = 1260, championStats = stats },
                allPlayers = new[] { new { riotId = id, championName = champion, level = 9,
                    items = new[] { new { slot = 0, itemID = 3084 } } } }
            });
        }

        // 只量代码覆盖与输出形状。笛卡尔积不代表游戏可能抽出这些组合。
        static void Matrix(bool spells) {
            int pairs = 0, rated = 0, heroes = 0, shop = 0;
            var covered = new System.Collections.Generic.HashSet<string>();
            var names = GameData.Augments.Keys.ToArray();
            foreach (var h in GameData.Heroes.Values.Distinct()) {
                var s = new Snapshot { Ready=true, Phase=Phase.Shop,
                    Current=new Frame { Phase=Phase.Shop, Anchors=new[]{new Rectangle(1,1,200,220)} },
                    Player=new Player { Champion=h.Title, Level=9, Gold=650 } };
                if (spells) {
                    s.Player.HasFlash = s.Player.HasSnowball = true;
                    s.Player.AbilityRanks = new[] { 5, 2, 1, 1 };
                }
                heroes++;
                var items = ItemPlan.Shop(s);
                Check(items.Tips.Length <= 1, "成装只能一条");
                shop += items.Tips.Length;
                s.Current.Phase = s.Phase = Phase.Cards;
                foreach (var name in names) {
                    pairs++;
                    var r = Synergy.Rate(s,name);
                    if (r == null) continue;
                    rated++; covered.Add(name);
                    Check(r.Value >= 0 && r.Value <= 100 && r.Floor >= 0 && r.Floor <= 100 &&
                        !String.IsNullOrWhiteSpace(r.Reason) && r.Reason.Length <= 17, name + "：评分或理由越界");
                }
            }
            Console.Write(spells ? "含标记、闪现和技能等级 " : "无技能证据 ");
            Console.WriteLine("matrix heroes={0} shop={1} rated={2}/{3} names={4}/{5}",heroes,shop,rated,pairs,covered.Count,names.Length);
            Console.WriteLine("未覆盖：" + String.Join("、", names.Except(covered)));
        }

        static void CheckSlots(Bitmap panel, Bitmap owned) {
            var engine = new Analysis();
            int calls = 0;
            Func<Snapshot,string[][]> legal = s => {
                calls++;
                Check(s.Ready && s.Current.Golden[0] && s.Current.SlotRemaining[0] == 2, "稳定后才读取分槽池");
                return new[] { new[] { "巨像的勇气" }, new string[0], new string[0] };
            };
            long t = 100;
            Placement layout = null;
            Func<Func<Snapshot,string[][]>,Advice> read = source => engine.Read(Sample("镕铁少女"),"slot-test",t+=100,
                new Size(1920,1080),1f,panel,new Point(160,90),owned,new[]{"不动如山"},out layout,source);
            Check(read(legal).Tips.Length == 0 && calls == 0, "首帧不读候选池");
            var decision = read(legal);
            Check(calls == 1 && decision.Tips.Length == 3 && decision.Tips[0].Label == "可刷新" &&
                decision.Refresh.Contains("巨像的勇气") && !layout.Summary.IsEmpty, "升阶只用对应位置的棱彩目标");
            var without = read(null);
            Check(without.Tips.Length == 3 && without.Refresh == "" && layout.Summary.IsEmpty, "逐槽合法池消失不回用共享池或旧池");
        }

        // 系统 OCR + 真实机制评分。候选、逐槽余额和可选池仍由测试构造。
        static void PoolTradeoffs() {
            using (var owned=RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            foreach (bool equal in new[]{false,true}) {
                var engine=new Analysis();
                string names=equal ? "循环往复|坦克引擎|火上浇油" : "活力焕发|火上浇油|神射法师";
                string controls=equal ? "刷新0次|刷新1次|刷新0次" : "刷新0次|刷新1次|刷新1次";
                using (var panel=RegionReaderChecks.Draw(960,380,32,false,"选择强化",names,controls,"")) {
                    var pools=equal ? new string[][]{null,new[]{"不动如山"},null} :
                        new string[][]{null,new[]{"不动如山","钢化你心"},new[]{"不动如山","超强大脑"}};
                    long t=0;
                    Placement layout=null;
                    Func<Advice> next=()=>engine.Read(Sample("芮尔"),"逐栏取舍",t+=100,new Size(1920,1080),1,
                        panel,new Point(160,90),owned,null,out layout,s=>pools);
                    Check(next().Tips.Length==0,"逐栏取舍等待第二帧");
                    var a=next();
                    Check(a.Tips.Length==3 && a.Tips[0].Highlight && a.Tips[1].Label=="可刷新" &&
                        a.Refresh=="中栏刷新找不动如山，余1次" && !layout.Summary.IsEmpty,
                        equal ? "保留同上限更高保底的循环往复" : "中栏还能找到钢化你心");
                    if (!equal) {
                        Array.Reverse(pools,1,2);
                        Check(next().Refresh=="右栏刷新找不动如山，余1次","重新读取候选池，不沿用中栏");
                        pools[1] = new[]{"高压锅"};
                        pools[2] = new[]{"高压锅","超强大脑"};
                        var unsure = next();
                        Check(unsure.Tips.Length==3 && unsure.Refresh=="" && layout.Summary.IsEmpty,
                            "高压锅有英雄排除冲突，不能沿用旧建议或断言不刷");
                        pools[1] = new[]{"高压锅","钢化你心"};
                        Check(next().Refresh=="中栏刷新找钢化你心，余1次","同栏仍可追无冲突目标");
                    }
                }
            }
        }

        static void SharedFooter() {
            var client=new Size(1920,1080);
            using (var owned=RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            foreach (int columns in new[]{3,4})
            foreach (int top in new[]{90,680}) {
                var engine=new Analysis();
                string names="火上浇油|循环往复|坦克引擎"+(columns==4?"|吞噬灵魂":"");
                string buttons="可刷新|已刷新|可刷新"+(columns==4?"|可刷新":"");
                string[] pool={"不动如山"};
                long t=0;
                foreach (bool valid in new[]{true,false,true}) {
                    const string footer="剩余刷新2次";
                    using (var b=RegionReaderChecks.Draw(columns*320,384,32,false,"选择强化",names,
                        valid?buttons:footer,valid?footer:buttons)) {
                        var bounds=new Rectangle(new Point(200,top),b.Size);
                        Placement layout=null;
                        Func<Advice> next=()=>engine.Read(Sample("芮尔"),"共享次数",t+=100,client,1f,b,
                            bounds.Location,owned,pool,out layout);
                        Check(next().Tips.Length==0,"次数错位或恢复时不保留旧建议");
                        var a=next();
                        Check(a.Tips.Length==columns && a.Tips.Any(tip=>tip.Highlight) &&
                            a.Tips.Any(tip=>tip.Label=="可刷新")==valid && !layout.Summary.IsEmpty==valid &&
                            (valid ? a.Refresh.Contains("不动如山，余2次") : a.Refresh==""),"刷新和选卡分开确认");
                        Check(!layout.Strips.Any(strip=>strip.IntersectsWith(bounds)) &&
                            !layout.Summary.IntersectsWith(bounds),"局部贴条遮挡标题或次数");
                    }
                }
            }
        }

        static void ReturningTarget() {
            var engine=new Analysis();
            Placement layout=null;
            long time=0;
            using (var zero=RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var before=RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|不动如山|坦克引擎",
                "可刷新|可刷新|可刷新","剩余刷新2次"))
            using (var after=RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎",
                "可刷新|已刷新|可刷新","剩余刷新1次")) {
                Func<Bitmap,string[],Advice> read=(panel,pool)=>engine.Read(Sample("芮尔"),"已见",time+=100,
                    new Size(1920,1080),1f,panel,new Point(200,90),zero,pool,out layout);
                var mixed=new[]{"不动如山","超强大脑"};
                Check(read(before,mixed).Tips.Length==0 && read(before,mixed).Tips.Length==3 &&
                    read(after,mixed).Tips.Length==0,"刷新时重新确认候选");
                var a=read(after,mixed);
                Check(a.Tips.Length==3 && a.Refresh=="" && layout.Summary.IsEmpty,"旧目标是否再出现不明，只留选卡");
                Check(read(after,new[]{"超强大脑"}).Refresh=="留住最后一次刷新" && !layout.Summary.IsEmpty,
                    "明确只有低收益结果时保留次数");
                Check(read(after,mixed).Refresh=="" && layout.Summary.IsEmpty,"目标池再次变化时撤下过时摘要");
            }
        }

        static void RapidRefresh() {
            var engine = new Analysis();
            var player = Sample("芮尔");
            var pool = new[] { new[]{"巨像的勇气"}, null, null };
            long time = 0;
            int calls = 0;
            Placement layout;
            using (var zero = RegionReaderChecks.Draw(640,120,32,false,"已选强化0")) {
                Func<string,string,Advice> read = (titles,counts) => {
                    using (var panel = RegionReaderChecks.Draw(960,380,32,false,"选择强化",titles,counts,""))
                        return engine.Read(player,"连刷",time+=100,new Size(1920,1080),1f,panel,new Point(160,90),zero,
                            null,out layout,s=>{
                                calls++;
                                Check(s.Current.Seen.Contains("巨像的勇气") && !s.Current.Seen.Contains("超强大脑"),
                                    "连续同槽出现才进入已见");
                                return pool;
                            });
                };
                Check(read("火上浇油|巨像的勇气|超强大脑","金色刷新2次|刷新1次|刷新1次").Tips.Length==0 &&
                    read("火上浇油|巨像的勇气|坦克引擎","金色刷新2次|刷新1次|刷新0次").Tips.Length==0,
                    "连刷期间不提前显示");
                Func<Advice> last = ()=>read("火上浇油|循环往复|坦克引擎","金色刷新2次|刷新0次|刷新0次");
                Check(last().Tips.Length==0 && calls==0, "整排稳定前不读取目标池");
                var a = last();
                Check(calls==1 && a.Tips.Length==3 && a.Refresh=="", "不再追已刷掉的巨像的勇气");
            }
        }

        static void ManaRefresh() {
            using (var panel=RegionReaderChecks.Draw(960,380,32,false,"选择强化","大力|灵巧|强力护盾","刷新0次|刷新0次|刷新2次",""))
            using (var zero=RegionReaderChecks.Draw(640,120,32,false,"已选强化0")) {
                var engine = new Analysis();
                long t=0;
                Placement layout=null;
                Func<string,int,int,Advice> next = (resource,max,current) => engine.Read(
                    Sample("Lux", new { resourceType=resource, resourceMax=max, resourceValue=current }),
                    "mana", t+=100, new Size(1920,1080), 1f, panel, new Point(160,90), zero, null, out layout,
                    s=>new string[][] { null, null, new[]{"由心及物"} });
                Check(next("MANA",1199,50).Tips.Length==0 && next("MANA",1199,50).Refresh=="暂不刷新", "法力不足不追刷");
                Check(next("MANA",1200,50).Tips.Length==0 && next("MANA",1200,50).Refresh.Contains("由心及物"), "法力上限变化后二次确认");
                Check(next("MANA",1200,0).Refresh.Contains("由心及物"), "只消耗当前法力不撤销");
                Check(next("ENERGY",1200,0).Tips.Length==0 && next("ENERGY",1200,0).Refresh=="暂不刷新", "非蓝条不能套用先前法力");
            }
        }

        static void AttributeChanges() {
            var engine = new Analysis();
            long t = 0;
            Placement where;
            using (var panel = RegionReaderChecks.Draw(960,380,32,false,"选择强化","超强大脑|循环往复|急速之追求","可刷新|已刷新|可刷新","剩余刷新2次"))
            using (var zero = RegionReaderChecks.Draw(640,120,32,false,"已选强化0")) {
                Func<int,int,Advice> next = (power,haste) => engine.Read(
                    Sample("芮尔", new { abilityPower = power, abilityHaste = haste }),
                    "attrs", t+=100, new Size(1440,810), 1f, panel, new Point(240,110), zero, null, out where);
                Check(next(0,0).Tips.Length == 0 && next(0,0).Tips.Any(x=>x.Highlight && x.Title=="循环往复"), "初始技能循环");
                Check(next(0,40).Tips.Length == 0 && next(0,41).Tips.Any(x=>x.Highlight && x.Title=="急速之追求"), "跨区间等两帧，同区间不闪烁");
                Check(next(210,40).Tips.Length == 0 && next(210,40).Tips.Any(x=>x.Highlight && x.Title=="超强大脑"), "已有法强换护盾");
                Check(next(0,0).Tips.Length == 0 && next(0,0).Tips.Any(x=>x.Highlight && x.Title=="循环往复"), "属性回落时撤销");
            }
        }

        public static void Run() {
            Matrix(false); Matrix(true);
            AttributeChanges();
            ManaRefresh();
            SharedFooter();
            ReturningTarget();
            PoolTradeoffs();
            RapidRefresh();
            Check(GameData.Heroes["芮尔"] == GameData.Heroes["镕铁少女"] && GameData.Heroes["Kaisa"].Name == "卡莎", "中文称号和代号");
            Check(GameData.Augments["吞噬灵魂"].Id == 1375 && GameData.Augments["火上浇油"].Id == 1036 &&
                GameData.Augments["循环往复"].Id == 1068, "真实候选模式编号");
            Check(GameData.Items[322526].Finished && GameData.Items[322526].From.Contains(323070), "特殊进化前成装");
            var system = new Analysis();
            var json = Sample("镕铁少女");
            long t = 0;
            var client = new Size(1440,810);
            var position = new Point(240,110);
            Placement layout = null;
            Func<Bitmap,Bitmap,Advice> next = (panel,owned) => system.Read(json,"one",t+=100,client,1f,
                panel,position,owned,null,out layout);
            var timer = Stopwatch.StartNew();
            using (var panel = RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎","可刷新|已刷新|可刷新","剩余刷新2次"))
            using (var shop = RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var zero = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var pick = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var blank = new Bitmap(400,180)) {
                using (var slotted = RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎","金色刷新2次|刷新0次|刷新0次",""))
                    CheckSlots(slotted, zero);
                Check(next(panel,blank).Tips.Length == 0 && next(panel,blank).Tips.Length == 0, "未知数量不等于零");
                Check(next(panel,zero).Tips.Length == 0, "首次观察");
                var cards = next(panel,zero);
                Check(cards.Tips.Length == 3 && cards.Tips.Any(x=>x.Highlight) && cards.Refresh == "" && layout.Summary.IsEmpty, "不使用全量目录冒充本轮合法池");
                Check(layout.Strips.Length == 3 && layout.Strips[1].Contains(720,layout.Strips[1].Top) && layout.Strips[0].Top >= 350, "局部偏移还原");
                using (var canvas = new Bitmap(client.Width,client.Height)) {
                    using (var g = Graphics.FromImage(canvas)) StripOverlay.Paint(g,layout,cards,1f);
                    var rect = layout.Strips[0];
                    Check(canvas.GetPixel(rect.X+rect.Width/2,rect.Y+rect.Height/2).A > 0,"贴条实际绘制");
                }
                position.X += 35;
                Check(next(panel,zero).Tips.Length == 0 && next(panel,zero).Tips.Length == 3, "区域移动先隐藏再恢复");
                Check(next(blank,pick).Tips.Length == 0 && next(blank,pick).Tips.Length == 0, "选完不弹装备");
                Check(next(shop,pick).Tips.Length == 0 && next(shop,pick).Tips.Length == 1 && layout.Strips.Length == 1, "商店和完整已选");
                Check(!layout.Strips[0].IntersectsWith(new Rectangle(position,shop.Size)), "局部识别须避开完整商店");
                Check(next(blank,pick).Tips.Length == 0 && layout.Strips.Length == 0, "关店立刻隐藏");
                Check(next(shop,zero).Tips.Length == 0 && next(shop,zero).Tips.Length == 0, "已选倒退");
                json = "{}";
                Check(next(shop,zero).Tips.Length == 0, "接口丢失即隐藏");
                json = Sample("镕铁少女");
                position.X -= 10;
                Check(next(shop,zero).Tips.Length == 0 && next(shop,zero).Tips.Length == 0, "接口恢复和缩放不清空已选");
                json = Sample("未登记的英雄");
                Check(next(shop,pick).Tips.Length == 0 && next(shop,pick).Tips.Length == 0, "未知英雄不借用上局建议");
                json = Sample("芮尔");
                position = new Point(-1, 0);
                Check(next(panel,zero).Tips.Length == 0 && next(panel,zero).Tips.Length == 0, "越界隐藏");
            }
            Console.WriteLine("双区域 OCR → 接口合并 → 贴条绘制与关店检查通过，耗时 {0} ms",timer.ElapsedMilliseconds);
        }
    }
}
