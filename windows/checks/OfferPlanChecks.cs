using System;
using System.Linq;

namespace HexAssistant {
    public static class OfferPlanChecks {
        static void Check(bool ok, string message) {
            if (!ok) throw new Exception("OfferPlan: " + message);
        }

        static Rating Score(int value, int floor) {
            return new Rating { Value = value, Floor = floor, Reason = "模拟机制" };
        }

        // 同一组棱彩牌，固定右栏模拟池。只有背包和剩余次数不同。
        static void QuestRefresh() {
            const string quest = "沃格勒特的巫师帽";
            var f = new Frame { Phase=Phase.Cards, Tier="棱彩", Names=new[]{"科学狂人", "双发快射", "利刃华尔兹"},
                CanReroll=new[]{false,false,true}, SlotRemaining=new[]{0,0,2} };
            var s = new Snapshot { Ready=true, Phase=Phase.Cards, Current=f,
                Player=new Player { Champion="Lux", Level=9 } };
            var pool = new string[][] { null, null, new[]{quest, "战争交响乐"} };
            Check(OfferPlan.BySlot(s,pool).Refresh=="暂不刷新", "缺两件不追巫师帽");
            s.Player.Items = new[]{3089};
            Check(OfferPlan.BySlot(s,pool).Refresh.Contains(quest), "已持有死亡之帽且有两次机会可以追");
            Check(OfferPlan.BySlot(s,null).Refresh=="", "不能把任务进度当作刷新池证据");
            f.SlotRemaining[2]=1;
            Check(OfferPlan.BySlot(s,pool).Refresh=="暂不刷新", "当前提升不值得用最后一次");
            f.Names[2]=quest;
            var best = OfferPlan.BySlot(s,null).Tips.Single(t=>t.Highlight);
            Check(best.Title==quest && best.Reason.Contains("中娅"), "已出现的任务牌应说明还差中娅");
            s.Player.Items=new int[0];
            Check(OfferPlan.BySlot(s,null).Tips.Single(t=>t.Highlight).Title=="科学狂人", "卖出帽子后重算");
        }

        // 真实评分、构造的同品质候选与单槽池。只改变已选强化和可用次数。
        static void Snowball() {
            var f = new Frame { Phase=Phase.Cards, Tier="金色", Names=new[]{ "超强大脑", "循环往复", "弹球" },
                CanReroll=new[]{false,false,true}, SlotRemaining=new[]{0,0,2}, Seen=new string[0] };
            var s = new Snapshot { Ready=true, Phase=Phase.Cards, Current=f, Chosen=new[]{"家园卫士"},
                Player=new Player { Champion="Lux", ExpectedPicks=1, HasSnowball=true, Level=9 } };
            var pool = new string[][] { null, null, new[]{ "弹球" } };
            Func<Advice> run = () => OfferPlan.BySlot(s,pool);
            Check(run().Tips.Single(t=>t.Highlight).Title=="超强大脑", "未形成雪球联动时法强护盾领先");
            s.Chosen[0]="下雪天";
            Check(run().Tips.Single(t=>t.Highlight).Title=="弹球", "已有下雪天时同一组候选改变首选");
            f.Names[2]="升级：无尽之刃";
            Check(run().Tips[2].Label=="可刷新" && run().Refresh.Contains("弹球"), "可刷目标也应计入本轮联动");
            f.SlotRemaining[2]=1;
            Check(run().Tips[2].Label!="可刷新", "保留最后一次，不追小幅提升");
            f.SlotRemaining[2]=2;
            s.Chosen[0]="家园卫士";
            Check(run().Tips[2].Label!="可刷新", "没有联动时不追同一目标");
            s.Chosen[0]="下雪天";
            s.Player.HasSnowball=false;
            Check(run().Refresh=="" && run().Tips.Length==3, "技能证据丢失时撤销刷新目标");
            f.Names[2]="弹球";
            Check(run().Tips.Length==0, "当前候选依赖未确认技能时不猜首选");
        }

        // 单局本机历史数据，仅保留计数。候选和已选固定为反事实场景，不推断当时实际选择。
        internal static int ReplaySpells() {
            Console.InputEncoding = new System.Text.UTF8Encoding(false);
            var tracker = new RoundTracker();
            var owned = new Frame { Phase=Phase.Chosen, Names=new[] { "下雪天" } };
            var panel = new Frame { Phase=Phase.Cards, Tier="金色", Names=new[] { "超强大脑", "循环往复", "弹球" },
                Anchors=Enumerable.Range(0,3).Select(i=>new System.Drawing.Rectangle(i*200,0,180,200)).ToArray() };
            int total=0, missing=0, shown=0, recoveries=0, changed=0, losses=0;
            long last=-1;
            bool prior=false, pending=false;
            string line;
            while ((line=Console.ReadLine())!=null) {
                int sep=line.IndexOf((char)9);
                long stamp;
                if (sep<1 || !Int64.TryParse(line.Substring(0,sep),out stamp) || stamp<=last) return 1;
                var player=PlayerParser.Parse(line.Substring(sep+1),"spell",true);
                if (player==null) return 1;
                bool gap=last>=0 && stamp-last>750;
                if (gap) tracker.Interrupt();
                var state=tracker.Follow(panel,owned,player,1,stamp);
                var advice=OfferPlan.Cards(state,null);
                bool visible=advice.Tips.Length!=0;
                if (!player.HasSnowball) {
                    missing++;
                    if (prior) { pending=true; losses++; }
                    Check(!visible,"标记不可见时沿用弹球");
                } else if (!prior || gap || !state.Ready) {
                    changed++;
                    Check(!visible,"单帧恢复不能展示");
                } else {
                    Check(advice.Tips.Length==3 && advice.Tips[2].Title=="弹球" &&
                        advice.Tips[2].Reason.Contains("魔法伤害和真伤"),"稳定后未重算联动");
                    shown++;
                    if (pending) { recoveries++; pending=false; }
                }
                total++; last=stamp; prior=player.HasSnowball;
            }
            Console.WriteLine("模拟选卡={0} 标记缺失静默={1} 重新确认中={2} 完整展示={3} 中断={4} 恢复={5}",
                total,missing,changed,shown,losses,recoveries);
            return total>0 && shown>0 && total==missing+changed+shown ? 0 : 1;
        }

        static void Rapid(string[] n) {
            for (int count = 3; count <= 4; count++) {
                for (int test = 0; test <= 6; test++) {
                    var tracker = new RoundTracker();
                    var p = new Player { Session="快速刷新", Champion="芮尔", ExpectedPicks=-1 };
                    var f = new Frame { Phase=Phase.Cards, Tier="金色", Remaining=3, Names=n.Take(count).ToArray(),
                        Anchors=Enumerable.Range(0,count).Select(i=>new System.Drawing.Rectangle(i*110,0,100,80)).ToArray(),
                        CanReroll=Enumerable.Repeat(true,count).ToArray() };
                    long time=0;
                    Func<Snapshot> sample=()=>tracker.Follow(f,null,p,0,++time);
                    f.Names[0]=n[4];
                    Check(!sample().Ready, "快速刷新首帧静默");
                    if (test==1) tracker.Interrupt();
                    if (test==2) f.Anchors[0].Offset(1,0);
                    if (test==3) time+=2001;
                    if (test==4) p.Session="另一局";
                    if (test==5) { f.Names[0]=n[1]; f.Names[1]=n[4]; }
                    else f.Names[1]=n[5];
                    if (test==6) { p.Level++; p.Items=new[]{1001}; }
                    f.Remaining--;
                    Check(!sample().Ready, "有单槽连续读数时不提前展示");
                    f.Names=n.Take(count).ToArray();
                    f.Remaining--;
                    Check(!sample().Ready, "换掉目标后须等整排确认");
                    var s=sample();
                    bool keep=test==0 || test==6;
                    Check(s.Ready && s.Chosen.Length==0 && !s.Current.Seen.Contains(n[5]), "不采信一帧，不猜已选");
                    var a=OfferPlan.Cards(s,new[]{n[4]},(state,name)=>name==n[4]?Score(98,76):Score(50,44));
                    Check(a.Tips.Length==count && a.Refresh.Contains(n[4])==!keep,
                        count+"栏场景"+test+" 曾连续出现的目标不再追，实际提示「"+a.Refresh+"」");
                    Check(s.Current.Seen.Contains(n[4])==keep, "须连续同槽同位置");
                }
            }
        }

        // 只验证强化的触发条件，不从构造的混合品质候选推断游戏会给出这种组合。
        static void NoTrigger() {
            foreach (var names in new[] { new[]{"蓝色屏障","由心及物","溢流"},
                new[]{"终极刷新","终极唤醒","蓝色屏障","由心及物"} }) {
                var frame = new Frame { Phase=Phase.Cards, Names=names };
                var s = new Snapshot { Ready=true, Phase=Phase.Cards, Current=frame, Chosen=new[]{"回归基本功"},
                    Player=new Player { Champion="Kennen", Level=10, ExpectedPicks=1 } };
                Check(OfferPlan.BySlot(s,null).Tips.Length==0, "全部缺触发条件时不能硬选一张");
                names[0]="强力护盾";
                var a=OfferPlan.BySlot(s,null);
                Check(a.Tips.Length==names.Length && a.Tips.Single(t=>t.Highlight).Title==names[0],
                    "仍有能触发的选项时保留一条，即使收益一般");
            }
        }

        public static void Run() {
            NoTrigger();
            Snowball();
            QuestRefresh();
            // 只使用字典中的真实名字、品质，其余为可控的反事实输入。
            var n = GameData.Augments.Keys.Where(k => GameData.Augments[k].Tier == "金色" && GameData.Augments[k].Tags == 0)
                .OrderBy(k => k, StringComparer.Ordinal).Take(6).ToArray();
            string silver = GameData.Augments.Keys.First(k => GameData.Augments[k].Tier == "银色");
            var f = new Frame { Phase = Phase.Cards, Names = n.Take(3).ToArray(), Tier = "金色",
                Remaining = 2, Seen = new[] { n[4] }, CanReroll = new[] { true, true, true } };
            var s = new Snapshot { Phase = Phase.Cards, Ready = true, Current = f, Chosen = new[] { n[5] },
                Player = new Player { Champion = "芮尔", ExpectedPicks = 1, Level = 12 } };
            var pool = new[] { n[0], n[4], n[5], silver, null, "未核实强化", n[3], n[3] };
            var ratings = new[] { Score(75, 51), Score(62, 55), Score(52, 45), Score(87, 57) };
            int calls = 0;
            Func<Snapshot, string, Rating> rate = (state, name) => {
                int i = Array.IndexOf(n, name);
                Check(state == s && i >= 0 && i < ratings.Length, "排除项不应参与评分");
                if (i == 3) calls++;
                return ratings[i];
            };
            Func<Advice> run = () => OfferPlan.Cards(s, pool, rate);
            var a = run();
            Check(calls == 1 && a.Tips[2].Label == "可刷新" && a.Refresh.Contains(n[3]) &&
                a.Tips.Count(t => t.Highlight) == 1 && a.Tips[0].Highlight, "按槽保留首选，池中去重");
            f.Remaining = 1;
            Check(run().Tips.All(t => t.Label != "可刷新"), "最后一次不为小幅提升消耗");
            f.Remaining = 2;
            f.CanReroll[2] = false;
            Check(run().Tips.All(t => t.Label != "可刷新"), "唯一可换备选有保底价值，应保留");
            ratings[1] = Score(62, 40);
            Check(run().Tips[1].Label == "可刷新", "低分槽锁定时可换另一槽");
            ratings[1] = Score(70, 78);
            a = run();
            Check(a.Tips[1].Label == "稳健" && a.Tips[0].Label == "上限" &&
                a.Tips.Count(t => t.Highlight) == 2 && a.Refresh == "", "保留真正互补的两张卡");
            ratings[1] = Score(74, 78);
            Check(run().Tips.Count(t => t.Highlight) == 1, "上限太接近不强推两张");
            ratings[2] = Score(70, 75);
            Check(run().Tips.Count(t => t.Highlight) == 1, "不为凑分差推荐全面落后的卡");
            ratings[2] = Score(52, 45);
            ratings[1] = Score(65, 85);
            Check(run().Tips.Count(t => t.Highlight) == 1, "稳健但综合价值低不双推");
            f.CanReroll[2] = true;
            Check(OfferPlan.Cards(s, null, rate).Refresh == "", "没有池证据不找卡");
            f.Tier = "";
            Check(run().Refresh == "", "未知品质不找卡");
            f.Tier = "金色";
            f.CanReroll = null;
            Check(run().Refresh == "", "未知位置不找卡");
            f.CanReroll = new[] { true, true, true };
            f.Remaining = -1;
            Check(run().Refresh == "", "未知次数不找卡");
            f.Remaining = 0;
            Check(run().Refresh == "刷新已用完", "无次数不找卡");
            f.Remaining = 2;
            ratings[3] = null;
            Check(run().Refresh == "", "池中无可评分目标");
            ratings[2] = null;
            Check(run().Tips.Length == 0, "在场评分不全时隐藏");
            ratings[2] = Score(52, 45);
            ratings[0] = ratings[1] = ratings[2] = Score(41, 34);
            ratings[3] = Score(79,78);
            f.CanReroll = new[] { true, false, false };
            f.Remaining = 1;
            Check(run().Tips[0].Label == "可刷新", "并列时只可刷首槽也可保留其余同分项");
            f.Names[2] = n[5];
            Check(run().Tips.Length == 0, "已选与候选矛盾时隐藏");
            PreviouslySeen();
            PoolDepth();
            Rapid(n);
            Ties(n);
            Slots(n, silver);
        }

        // 同一上限和机会成本，另一种结果也能改善构筑的栏位更值得考虑。
        static void PoolDepth() {
            var n=GameData.Augments.Keys.Where(k=>GameData.Augments[k].Tier=="金色" && GameData.Augments[k].Tags==0)
                .OrderBy(k=>k,StringComparer.Ordinal).Take(9).ToArray();
            foreach (int count in new[]{3,4}) {
                var f=new Frame { Phase=Phase.Cards, Names=n.Take(count).ToArray(),
                    CanReroll=Enumerable.Range(0,count).Select(i=>i==1 || i==2).ToArray(),
                    SlotRemaining=Enumerable.Repeat(1,count).ToArray() };
                var s=new Snapshot { Phase=Phase.Cards, Ready=true, Current=f,
                    Player=new Player { Champion="芮尔", Level=9 } };
                var values=new[]{76,40,35,30,95,92,20,96,0};
                Func<Snapshot,string,Rating> rate=(state,name)=>name==n[8] ? null : Score(values[Array.IndexOf(n,name)],40);
                var pools=new string[count][];
                pools[1]=new[]{n[4],n[5]};
                pools[2]=new[]{n[4],n[6]};
                Func<int,bool> choose=i=>{
                    var a=OfferPlan.BySlot(s,pools,rate);
                    return a.Tips[0].Highlight && a.Tips[i].Label=="可刷新" && a.Refresh.Contains(n[4]);
                };
                Check(choose(1),"同样能刷到最高目标，优先另一结果也过门槛的栏");
                pools[1]=new[]{n[5],n[5],n[4]};
                Check(choose(1),"打乱顺序、重复目标不能改变结果");
                pools[2]=new[]{n[4],n[7],n[6]};
                Check(OfferPlan.BySlot(s,pools,rate).Refresh.Contains(n[7]),"上限有差距时仍优先高上限");
                pools[2]=new[]{n[4],n[6]};
                foreach (var uncertain in new[]{n[8],"不在目录",null,n[0]}) {
                    pools[1]=new[]{n[4],n[5],uncertain};
                    Check(choose(2),"缺评分或不适用条目不能帮助取得整池优势");
                }
                f.Seen=new[]{n[6]};
                pools[1]=new[]{n[4],n[5]};
                Check(choose(1),"剔除已见弱项不能制造整池优势");
                f.Seen=new string[0];
                pools[1]=new[]{n[4],n[6]};
                pools[2]=new[]{n[4],n[5]};
                Check(choose(2),"优势随栏位移动");
                values[4]=90; values[5]=89;
                Check(OfferPlan.BySlot(s,pools,rate).Refresh=="暂不刷新","多个小幅提升不能突破最后一次门槛");
            }
        }

        // 真实机制分和构造池。看过一张还没选的牌，不等于已知它不能再出现。
        static void PreviouslySeen() {
            foreach (int count in new[]{3,4})
            foreach (bool separate in new[]{false,true}) {
                var f=new Frame { Phase=Phase.Cards, Tier="金色",
                    Names=new[]{"火上浇油","循环往复","坦克引擎","急速之追求"}.Take(count).ToArray(),
                    Remaining=separate ? -1 : 1, CanReroll=Enumerable.Repeat(true,count).ToArray(),
                    SlotRemaining=separate ? Enumerable.Repeat(1,count).ToArray() : null };
                var s=new Snapshot { Phase=Phase.Cards, Ready=true, Current=f,
                    Player=new Player { Champion="芮尔", Level=9 } };
                Func<string[],Advice> run=pool=>separate ? OfferPlan.BySlot(s,Enumerable.Repeat(pool,count).ToArray())
                    : OfferPlan.Cards(s,pool);
                var mixed=new[]{"超强大脑","不动如山"};
                f.Seen=f.Names;
                Check(run(mixed).Refresh.Contains("不动如山"),"有未见目标时正常比较");
                f.Seen=f.Names.Concat(new[]{"不动如山"}).ToArray();
                var a=run(mixed);
                Check(a.Refresh=="" && a.Tips.Length==count && a.Tips.Any(t=>t.Highlight) &&
                    !a.Tips.Any(t=>t.Label=="可刷新"),"未证明旧牌能否再出现，不追旧牌也不据此判断低收益");
                Check(run(new[]{"超强大脑",f.Names[0]}).Refresh==(separate ? "暂不刷新" : "留住最后一次刷新"),
                    "当前在场的同名项不影响对其他结果的判断");
                f.Seen=f.Names.Concat(new[]{"超强大脑"}).ToArray();
                Check(run(mixed).Refresh.Contains("不动如山"),"有依据的未见提升仍可提示");
            }
        }

        static void Ties(string[] n) {
            var f = new Frame { Phase = Phase.Cards, Names = new[] { n[0], n[2], n[1] },
                Tier = "金色", CanReroll = new[] { true, true, true }, SlotRemaining = new[] { 2, 2, 2 } };
            var s = new Snapshot { Phase = Phase.Cards, Ready = true, Current = f,
                Player = new Player { Champion = "芮尔", Level = 12 } };
            var scores = new[] { Score(80, 50), Score(70, 78), Score(70, 78), Score(96, 80), Score(96, 80) };
            Func<Snapshot,string,Rating> rate = (state, name) => scores[Array.IndexOf(n, name)];
            var pools = new string[][] { null, null, null };
            Func<Advice> run = () => OfferPlan.BySlot(s, pools, rate);
            Check(run().Tips[2].Label == "稳健", "稳健同分时按名称稳定选择");
            f.Names = n.Take(3).ToArray();
            Check(run().Tips[1].Label == "稳健", "同分稳健项不随位置改变");
            scores[1] = Score(60, 45);
            scores[2] = Score(50, 40);
            pools[2] = new[] { n[4], n[3] };
            var a = run();
            Array.Reverse(pools[2]);
            Check(a.Refresh.Contains(n[3]) && a.Refresh == run().Refresh, "等分目标不随池顺序改变");
            scores[0] = scores[1] = Score(70, 50);
            pools[0] = pools[2];
            pools[2] = null;
            a = run();
            Check(a.Tips[0].Label == "可刷新" && a.Tips[1].Label == "推荐" && a.Tips[1].Highlight &&
                !a.Tips[0].Highlight, "等价首选留一张，只有另一槽能找到提升");
            // 保留另一张同等上限、同等保底的牌时，仍计最后一次刷新成本，但没有丢牌损失。
            scores[3] = scores[4] = Score(85, 55);
            f.SlotRemaining = new[] {1,0,0};
            Check(run().Tips[0].Label == "可刷新" && run().Tips[1].Highlight, "已有等价项不能再扣一次丢牌成本");
            f.SlotRemaining = new[] {0,1,0};
            pools[1]=pools[0];
            Check(run().Tips[1].Label == "可刷新" && run().Tips[0].Highlight, "同分首选位置对调后相同决策");
            scores[3] = scores[4] = Score(84, 55);
            Check(run().Refresh == "暂不刷新", "等价备选也须达到最后一次提升门槛");
            f.SlotRemaining = null;
            f.Remaining = 1;
            f.CanReroll = new[] {true,false,false};
            Check(OfferPlan.Cards(s,pools[0],rate).Refresh == "留住最后一次刷新", "共享最后一次也保留门槛");
            scores[3] = scores[4] = Score(85, 55);
            Check(OfferPlan.Cards(s,pools[0],rate).Tips[0].Label == "可刷新", "共享次数也不重复扣等价项损失");
            scores[1] = Score(70,49);
            f.CanReroll = new[] {false,true,false};
            Check(OfferPlan.Cards(s,pools[0],rate).Tips[1].Label == "可刷新", "同上限且留下更高保底时不重复扣分");
            scores[0]=Score(70,50);
            scores[1]=Score(69,51);
            Check(OfferPlan.Cards(s,pools[0],rate).Refresh == "留住最后一次刷新", "留下的高上限项保底更低，仍计备选损失");
            scores[2]=Score(50,60);
            Check(OfferPlan.Cards(s,pools[0],rate).Refresh == "留住最后一次刷新", "上限和保底分属不同卡不能合并");
            scores[1]=Score(69,49);
            Check(OfferPlan.Cards(s,pools[0],rate).Tips[1].Label == "可刷新", "保留一张两项更强的卡");
            scores[2]=Score(50,40);
            scores[1] = Score(70,50);
            scores[3] = scores[4] = Score(96,80);
            f.Remaining = -1;
            f.SlotRemaining = new[] {2,2,2};
            f.CanReroll = new[] {true,true,true};
            pools[1] = null;
            scores[0] = Score(71, 50);
            Check(run().Tips[0].Highlight && run().Refresh == "", "没有等价替代时保护首选");
            scores[0] = Score(80, 50);
            scores[1] = scores[2] = Score(70, 78);
            pools[1] = pools[0];
            a = run();
            Check(a.Tips[0].Label == "上限" && a.Tips[1].Label == "可刷新" && a.Tips[2].Label == "稳健",
                "等价稳健项也要保留一张");
        }

        static void Slots(string[] n, string silver) {
            string prism = GameData.Augments.Keys.First(k => GameData.Augments[k].Tier == "棱彩");
            var f = new Frame { Phase = Phase.Cards, Names = new[] { n[0], silver, n[2] },
                CanReroll = new[] { true, true, true }, Seen = new[] { n[4] },
                SlotRemaining = new[] { 0, 2, 1 }, Golden = new[] { false, true, true } };
            var s = new Snapshot { Phase = Phase.Cards, Ready = true, Current = f, Chosen = new[] { n[5] },
                Player = new Player { Champion = "芮尔", ExpectedPicks = 1 } };
            var pools = new[] { null, new[] { n[4], n[5], n[0], n[3], n[3] }, new[] { prism } };
            int goldCalls = 0, prismCalls = 0, goldValue = 87;
            Func<Snapshot,string,Rating> rate = (state, name) => {
                if (name == n[0]) return Score(75, 55);
                if (name == silver) return Score(60, 40);
                if (name == n[2]) return Score(45, 40);
                if (name == n[3]) { goldCalls++; return Score(goldValue, 52); }
                if (name == prism) { prismCalls++; return Score(91, 52); }
                throw new Exception("已选或已见不应参与评分");
            };
            Func<Advice> run = () => OfferPlan.BySlot(s, pools, rate);
            var a = run();
            Check(a.Tips[2].Label == "可刷新" && a.Refresh.Contains(prism) && a.Refresh.Contains("升阶") &&
                goldCalls == 1 && prismCalls == 1 && a.Tips.Count(t => t.Highlight) == 1, "多一次普通刷新不能压过更强的升阶目标");
            f.CanReroll[2] = false;
            Check(run().Tips.All(t => t.Label != "可刷新"), "升阶提升十二分，不因余两次放宽");
            goldValue = 90;
            Check(run().Refresh == "中栏升阶找" + n[3] + "，刷新余2次", "达到升阶门槛后区分刷新余量");
            f.CanReroll[2] = true;
            f.SlotRemaining[2] = 2;
            a = run();
            Check(a.Tips[2].Label == "可刷新" && a.Refresh.Contains(prism) && a.Refresh.Length <= 26, "次数相同时优先更大收益");
            f.CanReroll[2] = false;
            Check(run().Tips[1].Label == "可刷新", "有次数的锁定槽也不能换");
            f.CanReroll[2] = true;
            f.SlotRemaining[2] = 0;
            Check(run().Tips[1].Label == "可刷新", "已用完的槽不能借用别栏次数");
            f.Golden[1] = false;
            Check(run().Refresh == "", "普通刷新不能升阶");
            f.Golden[1] = true;
            pools[1] = new[] { prism };
            Check(run().Refresh == "", "银不能直升棱彩");
            f.Names[1] = GameData.Augments.Keys.First(k => k != prism && GameData.Augments[k].Tier == "棱彩");
            Func<Snapshot,string,Rating> weakPrism = (state, name) => name == f.Names[1] ? Score(60, 40) : rate(state, name);
            Check(OfferPlan.BySlot(s, pools, weakPrism).Refresh == "", "棱彩不推断继续升阶");
            f.Golden[1] = false;
            Check(OfferPlan.BySlot(s, pools, weakPrism).Tips[1].Label == "可刷新", "棱彩普通刷新仍可换同品质目标");
            pools[1] = new[] { n[3] };
            f.Names[1] = n[1];
            goldValue = 87;
            Func<Snapshot,string,Rating> sameTier = (state, name) => name == n[1] ? Score(60, 40) : rate(state, name);
            run = () => OfferPlan.BySlot(s, pools, sameTier);
            f.Tier = "金色";
            f.Golden = null;
            f.SlotRemaining[2] = 2;
            pools[2] = null;
            Check(run().Tips[1].Label == "可刷新", "右槽更弱也不能借中槽的池");
            pools[2] = pools[1];
            Check(run().Tips[2].Label == "可刷新", "同一目标可在两个合法槽独立比较");
            f.SlotRemaining[1] = 1;
            pools[2] = null;
            Check(run().Refresh == "", "部分缺池不下负面结论");
            f.SlotRemaining = new[] { 0, 0, 0 };
            Check(run().Refresh == "刷新已用完", "各槽机会为零");
            f.SlotRemaining = new[] { 0, -1, 2 };
            Check(run().Refresh == "", "非法次数不找卡");
            f.SlotRemaining = new[] { 2 };
            Check(run().Refresh == "", "残缺次数不找卡");
            f.SlotRemaining = new[] { 0, 2, 0 };
            f.Golden = new[] { true };
            Check(run().Refresh == "", "残缺升阶证据不找卡");
            f.Golden = null;
            f.Remaining = 2;
            Check(run().Refresh == "", "两种计数不推断共享关系");
            f.SlotRemaining = null;
            Check(run().Refresh == "", "没有逐槽证据不激活逐槽池");
            Check(OfferPlan.Cards(s, pools[1], sameTier).Tips[2].Label == "可刷新", "同品质共享池仍可用");
            f.Golden = new[] { false, false, true };
            Check(OfferPlan.Cards(s, pools[1], sameTier).Refresh == "", "旧入口不沿用共享池");
            a = OfferPlan.BySlot(s, null, sameTier);
            Check(a.Tips.Length == 3 && a.Refresh == "", "无池保留三条基础提示");
            pools[2] = new[] { prism };
            Check(run().Tips[1].Label == "可刷新", "共享余量只放宽普通目标的门槛");
            f.CanReroll[1] = false;
            Check(run().Tips[2].Label == "可刷新", "普通栏锁定后仍可用共享次数升阶");
            f.Remaining = -1;
            Check(run().Refresh == "", "升阶标记不能代替次数");
            Four(n, silver);
        }

        // 音乐大师会让候选变成四张。四槽沿用逐槽判断，位置改用栏号。
        static void Four(string[] n, string silver) {
            string prism = GameData.Augments.Keys.First(k => GameData.Augments[k].Tier == "棱彩");
            var f = new Frame { Phase = Phase.Cards, Names = new[] { n[0], n[1], n[2], n[3] }, Tier = "金色",
                Remaining = 2, Seen = new string[0], CanReroll = new[] { true, true, true, true } };
            var s = new Snapshot { Phase = Phase.Cards, Ready = true, Current = f, Chosen = new[] { n[5] },
                Player = new Player { Champion = "芮尔", ExpectedPicks = 1 } };
            var ratings = new[] { Score(75, 51), Score(62, 55), Score(52, 45), Score(45, 40), Score(90, 50) };
            Func<Snapshot, string, Rating> rate = (state, name) => {
                int i = Array.IndexOf(n, name);
                Check(state == s && i >= 0 && i < ratings.Length, "四槽排除项不应参与评分");
                return ratings[i];
            };
            var a = OfferPlan.Cards(s, new[] { n[4], n[0] }, rate);
            Check(a.Tips.Length == 4 && a.Tips[3].Label == "可刷新" && a.Refresh == "第4栏刷新找" + n[4] + "，余2次" &&
                a.Tips.Count(t => t.Highlight) == 1 && a.Tips[0].Highlight, "四槽共享池按第四栏提示");
            f.CanReroll = new[] { true, true, true };
            Check(a.Tips.Length == 4 && OfferPlan.Cards(s, new[] { n[4], n[0] }, rate).Refresh == "", "四槽却只有三条可刷证据不找卡");
            f.CanReroll = new[] { true, true, true, true, true };
            Check(OfferPlan.Cards(s, new[] { n[4], n[0] }, rate).Refresh == "", "五条位置证据不按四槽处理");
            f.CanReroll = new[] { true, true, true, true };
            f.Names = new[] { n[0], n[1], n[2], n[3], n[4] };
            Check(OfferPlan.Cards(s, new[] { n[4], n[0] }, rate).Tips.Length == 0, "五张候选不套用三槽或四槽");
            Check(OfferPlan.Cards(s, new[] { n[4], n[0] }, rate).Refresh == "", "五张候选不给刷新建议");
            f.Names = new[] { n[0], n[1], n[2], n[3], n[4] }.Take(2).ToArray();
            Check(OfferPlan.Cards(s, new[] { n[4], n[0] }, rate).Tips.Length == 0, "两张候选也不套用");
            f.Names = new[] { n[0], n[1], n[2], n[3] };

            var g = new Frame { Phase = Phase.Cards, Names = new[] { n[0], silver, n[2], n[3] },
                CanReroll = new[] { true, true, true, true }, Seen = new[] { n[4] },
                SlotRemaining = new[] { 0, 2, 1, 1 }, Golden = new[] { false, true, true, true } };
            var f4 = new Snapshot { Phase = Phase.Cards, Ready = true, Current = g, Chosen = new[] { n[5] },
                Player = new Player { Champion = "芮尔", ExpectedPicks = 1 } };
            var pools = new[] { (string[])null, new[] { n[4], n[5], n[0], n[3], n[3] }, new[] { prism }, new[] { prism } };
            Func<Snapshot, string, Rating> slotRate = (state, name) => {
                if (name == n[0]) return Score(75, 55);
                if (name == silver) return Score(60, 40);
                if (name == n[2]) return Score(45, 40);
                if (name == n[3]) return Score(45, 40);
                if (name == prism) return Score(91, 52);
                throw new Exception("四槽逐槽不应评分 " + name);
            };
            a = OfferPlan.BySlot(f4, pools, slotRate);
            Check(a.Tips.Length == 4 && a.Tips[2].Label == "可刷新" && a.Refresh == "第3栏升阶找" + prism + "，余1次",
                "四槽逐槽按第三栏升阶提示");
            Check(OfferPlan.BySlot(f4, new[] { pools[0], pools[1], pools[2] }, slotRate).Refresh == "", "四槽不接受三条逐槽池");
            g.Golden = new[] { false, true, true };
            Check(OfferPlan.BySlot(f4, pools, slotRate).Refresh == "", "四槽却只有三条升阶证据不找卡");
            g.Golden = new[] { false, true, true, true };
            g.SlotRemaining = new[] { 0, 2, 1 };
            Check(OfferPlan.BySlot(f4, pools, slotRate).Refresh == "", "四槽却只有三条次数证据不找卡");
            g.SlotRemaining = new[] { 0, 0, 0, 0 };
            Check(OfferPlan.BySlot(f4, pools, slotRate).Refresh == "刷新已用完", "四槽次数都为零");
            g.SlotRemaining = new[] { 0, 2, 1, -1 };
            Check(OfferPlan.BySlot(f4, pools, slotRate).Refresh == "", "四槽次数非法不找卡");
        }
    }
}
