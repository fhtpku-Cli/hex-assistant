using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class SessionChecks {
        static void Check(bool ok, string msg) {
            if (!ok) throw new InvalidOperationException("连续画布：" + msg);
        }

        internal static Bitmap Compose(Size client, Bitmap panel, Bitmap owned) {
            var canvas = new Bitmap(client.Width, client.Height);
            using (var g = Graphics.FromImage(canvas)) {
                g.Clear(Color.SlateGray);
                if (panel != null) g.DrawImageUnscaled(panel, (client.Width - panel.Width) / 2, 20);
                g.DrawImageUnscaled(owned, 25, client.Height - owned.Height - 8);
            }
            return canvas;
        }

        internal static void Drain(SessionHost host) {
            var timeout = Stopwatch.StartNew();
            while (host.Busy && timeout.ElapsedMilliseconds < 5000) {
                Application.DoEvents();
                host.Poll();
                if (host.Busy) System.Threading.Thread.Sleep(2);
            }
            Check(!host.Busy, "识别超时");
        }

        // 只在装备改变时把该条响应和原创商店、单项已选区组合两次，模拟保持。
        // 只能验证接口适配、切换和出装约束，不能据此断言当时开过商店。
        internal static int ReplayShop() {
            Console.InputEncoding = new System.Text.UTF8Encoding(false);
            var engine = new Analysis();
            int total = 0, groups = 0, shown = 0, full = 0, different = 0;
            string line, last = null;
            long time = 0;
            int[] previous = null;
            using (var shop = RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","吞噬灵魂"))
            using (var canvas = Compose(new Size(1440,810), shop, one)) {
                while ((line = Console.ReadLine()) != null) {
                    total++;
                    var player = PlayerParser.Parse(line,"memory",true);
                    Check(player != null, "无法读取对局响应");
                    if (previous != null && previous.SequenceEqual(player.Items)) continue;
                    groups++;
                    previous = player.Items;
                    if (previous.Length == 6) full++;
                    Placement layout;
                    var first = engine.Scan(line,"memory",canvas);
                    Check(first != null && first.Panel.Phase == Phase.Shop && first.Count == 1, "未看到完整商店或已选");
                    Check(engine.Commit(first, time += 100, 1, out layout).Tips.Length == 0, "背包变化未立即撤回");
                    var second = engine.Scan(line,"memory",canvas);
                    var advice = engine.Commit(second, time += 100, 1, out layout);
                    if (advice.Tips.Length == 0) {
                        Check(layout.Strips.Length == 0, "空建议仍有贴条");
                        continue;
                    }
                    Check(advice.Tips.Length == 1 && layout.Strips.Length == 1, "装备建议超过一个");
                    string title = advice.Tips[0].Title;
                    Check(!previous.Any(id => GameData.Items[id].Name == title), "重复推荐已购买装备");
                    if (last != null && title != last) different++;
                    last = title; shown++;
                }
            }
            Console.WriteLine("历史响应={0} 背包状态={1} 满栏={2} 单件建议={3} 静默={4} 目标变动={5}",
                total,groups,full,shown,groups-shown,different);
            return total > 0 && shown > 0 ? 0 : 1;
        }

        // 同一套新引擎从完整画布找区域；不使用旧演示宿主的布局提示或场景标签。
        // 缩小后整块位图仍可读，但原来最窄 16 组因列宽不足而没有贴条。
        internal static void NarrowPanels() {
            var elapsed=new System.Collections.Generic.List<double>();
            string json=TimedSample(400,9);
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1280,720) }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"宿主必须离屏");
                owner.Show();
                foreach (int n in new[]{3,4})
                foreach (int px in new[]{12,14,16,18,20,24,28,32})
                foreach (int q in new[]{6,4})
                foreach (bool dark in new[]{true,false}) {
                    string names="火上浇油|循环往复|坦克引擎" + (n==4 ? "|吞噬灵魂" : "");
                    string buttons="刷新2次|刷新1次|刷新0次" + (n==4 ? "|刷新1次" : "");
                    string label=string.Format("{0}栏 {1}px 缩至{2}/{3} 深底={4}",n,px,q-1,q,dark);
                    using (var raw=RegionReaderChecks.Draw(n*px*10,px*12,px,dark,"选择强化",names,buttons,""))
                    using (var panel=new Bitmap(raw,raw.Width*(q-1)/q,raw.Height*(q-1)/q))
                    using (var owned=RegionReaderChecks.Draw(360,100,24,false,"已选强化0"))
                    using (var canvas=Compose(owner.ClientSize,panel,owned))
                    using (var host=new SessionHost(owner)) {
                        var watch=Stopwatch.StartNew();
                        for (int frame=0;frame<2;frame++) {
                            long now=host.Now;
                            Check(host.SubmitTimed(json,canvas,1,now,now),label+" 帧未接收");
                            Drain(host);
                            if (frame==0) Check(!host.Visible && host.Current==null,label+" 首帧提前显示");
                        }
                        Check(host.Visible && host.Current!=null && host.Current.Tips.Select(t=>t.Title).SequenceEqual(names.Split('|')),
                            label+" 贴条缺失或错序");
                        elapsed.Add(watch.Elapsed.TotalMilliseconds);
                    }
                }
                owner.Close();
            }
            elapsed.Sort();
            Console.WriteLine("窄栏离屏贴条 {0} 组，双帧 P95={1:F1} ms",elapsed.Count,elapsed[(int)Math.Ceiling(elapsed.Count*.95)-1]);
        }

        static void ResizeMatrix() {
            var sizes = new[] { new Size(960,540), new Size(1024,576), new Size(1280,720), new Size(1366,768),
                new Size(1440,810), new Size(1600,900), new Size(1920,1080), new Size(2560,1440),
                new Size(3440,1440), new Size(3840,2160) };
            var elapsed = new System.Collections.Generic.List<double>();
            var engine = new Analysis();
            string json = AnalysisChecks.Sample("芮尔");
            long time = 0;
            foreach (Size size in sizes) {
                int px = Math.Min(64, size.Height / 30);
                float dpi = size.Width >= 3000 ? 2f : size.Width >= 1800 ? 1.5f : size.Width >= 1280 ? 1.25f : 1f;
                foreach (bool dark in new[] { true, false }) {
                    using (var cards = RegionReaderChecks.Draw(px*30,px*12,px,dark,"选择强化","火上浇油|循环往复|坦克引擎",
                        "金色刷新2次|刷新0次|刷新0次",""))
                    using (var shop = RegionReaderChecks.Draw(px*22,px*10,px,dark,"装备商店","","出售|购买"))
                    using (var owned = RegionReaderChecks.Draw(px*20,px*6,px,dark,"已选强化0"))
                    foreach (var panel in new[] { cards, shop }) using (var canvas = Compose(size,panel,owned)) {
                        var watch = Stopwatch.StartNew();
                        int expected = panel == cards ? 3 : 1;
                        var bounds = new Rectangle((size.Width-panel.Width)/2,20,panel.Width,panel.Height);
                        string label = size + " px=" + px + " dark=" + dark + " tips=" + expected;
                        Placement layout;
                        for (int i = 0; i < 2; i++) {
                            var input = engine.Scan(json,"resize",canvas);
                            Check(input != null && input.Count == 0, "自动定位或空名单 " + label);
                            var advice = engine.Commit(input,time+=100,dpi,out layout);
                            Check(advice.Tips.Length == i*expected && layout.Strips.Length == i*expected, "双帧 " + label);
                            Check(!layout.Strips.Any(r => bounds.IntersectsWith(r) || !new Rectangle(Point.Empty,size).Contains(r)),
                                "贴条碰撞 " + label);
                        }
                        elapsed.Add(watch.Elapsed.TotalMilliseconds);
                    }
                }
            }
            elapsed.Sort();
            Console.WriteLine("自动定位与布局 {0} 组，双帧 P95={1:F1} ms",elapsed.Count,elapsed[(int)Math.Ceiling(elapsed.Count*.95)-1]);
        }

        // 每行是采样毫秒、制表符和一份响应。原时间间隔只用于过期判断，不模拟真实耗时。
        // 始终使用同一张自绘商店，逐帧重走识别和异步绘制，不还原实际开店或选卡时刻。
        internal static int ReplayTimeline(bool split=false,bool raw=false) {
            Console.InputEncoding = new System.Text.UTF8Encoding(false);
            long now = 0;
            int total = 0, changed = 0, gaps = 0, shown = 0, noTarget = 0, extra = 0;
            Player previous = null;
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Bounds = new Rectangle(-24000,-23000,1440,810) })
            using (var shop = RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","吞噬灵魂"))
            using (var scene = Compose(owner.ClientSize,shop,one)) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "宿主必须离屏");
                owner.Show();
                using (var host = new SessionHost(owner,null,() => now))
                using (var input = split ? new SessionInput(host) : null) {
                    string line;
                    while ((line = Console.ReadLine()) != null) {
                        int sep = line.IndexOf((char)9);
                        long stamp;
                        if (sep < 1 || !Int64.TryParse(line.Substring(0,sep),out stamp) || stamp <= now) return 1;
                        bool gap = previous != null && stamp - now > 750;
                        if (split && previous != null) {
                            long previousStamp=now;
                            // 检查到首次超过有效期即可，长时间断流不补造整段采样。
                            for (int age=50; age<=800 && age<stamp-previousStamp; age+=50) {
                                bool visible=host.Visible;
                                now=previousStamp+age; host.Poll();
                                Check(!input.Frame(scene,1,now),"一份响应重复使用");
                                Check(host.Visible==(age<=750 && visible),"中间帧改变了贴条寿命");
                                extra++;
                            }
                        }
                        if (gap) gaps++;
                        now = stamp;
                        string json = line.Substring(sep+1);
                        if (raw) {
                            // 仅为标准输入保留原始换行与编码，交替模拟已知长度和未知长度。
                            byte[] bytes=Convert.FromBase64String(json);
                            json=ResponseBody.Read(new System.IO.MemoryStream(bytes,false),200,
                                total%2==0 ? bytes.Length : -1,System.Threading.CancellationToken.None);
                            Check(json!=null && System.Text.Encoding.UTF8.GetBytes(json).SequenceEqual(bytes),
                                "读取前后字节不一致，序号 "+total);
                        }
                        var p = PlayerParser.Parse(json,"timeline",true);
                        Check(p != null, "历史响应解析失败");
                        bool reset = previous == null || gap || p.Champion != previous.Champion || p.Level != previous.Level ||
                            p.HasFlash != previous.HasFlash || p.HasSnowball != previous.HasSnowball ||
                            p.Resource != previous.Resource || p.HighMana != previous.HighMana ||
                            p.HighHealth != previous.HighHealth || p.HighPower != previous.HighPower || p.HighHaste != previous.HighHaste ||
                            !p.Items.SequenceEqual(previous.Items) ||
                            !(p.AbilityRanks ?? new int[0]).SequenceEqual(previous.AbilityRanks ?? new int[0]);
                        previous = p; total++;
                        host.Poll();
                        Check(!gap || !host.Visible, "断流未隐藏");
                        if (split) {
                            input.Response(json,now);
                            Check(!reset || !host.Visible,"只有响应时未及时撤回 "+total);
                            Check(input.Frame(scene,1,now),"未接受独立历史采样 "+total);
                        } else Check(host.SubmitTimed(json,scene,1f,now,now), "未接受历史帧");
                        Check(!reset || !host.Visible, "整帧识别结束前仍保留已失效出装，序号 " + total);
                        Drain(host);
                        p.ExpectedPicks = 1;
                        var direct = ItemPlan.Shop(new Snapshot { Ready = true, Player = p, Phase = Phase.Shop,
                            Chosen = new[] { "吞噬灵魂" }, Current = new Frame { Phase = Phase.Shop, Anchors = new[] { new Rectangle(Point.Empty,shop.Size) } } });
                        bool expect = !reset && direct.Tips.Length == 1;
                        Check(host.Visible == expect && (host.Current != null) == expect && !owner.ContainsFocus,
                            "历史帧状态与预期不符，序号 " + total);
                        if (reset) changed++;
                        else if (!expect) noTarget++;
                        else {
                            Check(host.Current.Tips.Length == 1 && host.Current.Tips[0].Title == direct.Tips[0].Title &&
                                host.Current.Tips[0].Reason == direct.Tips[0].Reason, "沿用旧建议");
                            shown++;
                        }
                    }
                    now += 751; host.Poll(); Check(!host.Visible, "尾帧未撤回");
                }
                owner.Close();
            }
            if (split) Console.WriteLine("独立画面额外检查={0}",extra);
            Console.WriteLine("逐条回放={0} 首帧或变化撤回={1} 其中超时={2} 单件建议={3} 稳定无目标={4}",total,changed,gaps,shown,noTarget);
            return shown > 0 && total == changed + shown + noTarget ? 0 : 1;
        }

        // 仅使用本机单调采样毫秒和本人接口响应，输出汇总，不输出对局或玩家标识。
        internal static int SequenceStream() {
            Console.InputEncoding = new System.Text.UTF8Encoding(false);
            var seq = new MatchSequence();
            string line, last = null;
            int total=0, held=0, sessions=0;
            while ((line=Console.ReadLine())!=null) {
                int cut=line.IndexOf((char)9);
                long t;
                if (cut<1 || !long.TryParse(line.Substring(0,cut),out t)) return 1;
                total++;
                var p=seq.Read(line.Substring(cut+1),t);
                if (p==null) { held++; continue; }
                if (last!=p.Session) { sessions++; last=p.Session; }
            }
            Console.WriteLine("时钟序列 总数={0} 局数={1} 未接收={2}",total,sessions,held);
            return sessions>0 ? 0 : 1;
        }

        internal static string TimedSample(double seconds, int level, int gold = 500) {
            return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {
                gameData = new { gameMode = "KIWI", mapNumber = 12, gameTime = seconds }, events = new { Events = new object[0] },
                activePlayer = new { riotId = "测试#1", currentGold = gold },
                allPlayers = new[] { new { riotId = "测试#1", championName = "芮尔", level, items = new object[0] } }
            });
        }

        static void CheckSequence() {
            var json = AnalysisChecks.Sample("芮尔");
            string later = TimedSample(400,9), start = TimedSample(.02,1);
            foreach (var broken in new[]{json, "{}", start.Replace("Events", "other"),start.Replace("[]", "[{}]"),
                TimedSample(-1,1),start.Replace(":0.02", ":true"),TimedSample(.02,3)}) {
                var s = new MatchSequence();
                string old = s.Read(later,10).Session;
                Check(s.Read(broken,4000)==null && s.Read(broken,4200)==null, "残缺数据或非加载不切局");
                Check(s.Read(later,4300).Session==old, "恢复原局");
            }
            var torn=new MatchSequence();
            string initial=torn.Read(later,10).Session;
            for (int i=1;i<=9;i++) Check(torn.Read("{}",i*300)==null,"无效响应不参与加载");
            Check(torn.Read(start,3000)==null,"空响应间隔后的新局第一帧");
            var verified=torn.Read(start,3300);
            Check(verified!=null && verified.Session!=initial,"连续空响应不应遮蔽实际断流");
            var near=new MatchSequence();
            string first=near.Read(TimedSample(1.5,2),0).Session;
            Check(near.Read(start,3000)==null,"近开局切换第一份不确认");
            var next=near.Read(start,3200);
            Check(next!=null && next.Session!=first,"近开局切换确认");
            Check(near.Read(TimedSample(1.8,2),4000)==null,"迟来的早期进度不能覆盖加载");
            var fresh=near.Read(TimedSample(1.0,3),4200);
            Check(fresh!=null && fresh.Session==next.Session,"有效首轮进度仍能被接受");
            var retry=new MatchSequence();
            string before=retry.Read(later,10).Session;
            Check(retry.Read(start,4000)==null && retry.Read(start,4809)==null,"间隔 809 毫秒不得提前确认");
            var resumed=retry.Read(start,5149);
            Check(resumed!=null && resumed.Session!=before,"间隔超限后需用后续两份连续读数重建");
            var seq=new MatchSequence();
            string previous=seq.Read(later,10).Session;
            Check(seq.Read(start,100)==null && seq.Read(start,250)==null, "未中断不换局");
            Check(seq.Read(later,4000).Session==previous, "短时断线不换局");
            Check(seq.Read(start,8000)==null && seq.Read(start,8000)==null, "重复响应不可确认");
            Check(seq.Read(later,8400).Session==previous, "单次时钟回退");
            Check(seq.Read(start,12000)==null && seq.Read(start,12900)==null, "不拼接相距过远的两次读数");
            Check(seq.Read(start,17000)==null && seq.Read(start.Replace("芮尔","卡莎"),17200)==null, "不拼接不同英雄");
            Check(seq.Read(start,21000)==null, "第一帧保持静默");
            var current=seq.Read(start,21200);
            Check(current!=null && current.Session!=previous && seq.Read(later,21300)==null, "同英雄新局与迟到旧局");
            Check(seq.Read(start,21400).Session==current.Session, "加载时钟停留");
        }

        internal static void Run() {
            CheckSequence();
            ResizeMatrix();
            long now = 0;
            var json = AnalysisChecks.Sample("芮尔");
            var session = "first";
            bool pool = true;
            string slotTarget = "巨像的勇气";
            int sharedCalls = 0;
            var watch = Stopwatch.StartNew();
            using (var owner = new TestOwner { FormBorderStyle = FormBorderStyle.None, Opacity = 0,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Bounds = new Rectangle(-24000,-23000,1440,810) })
            using (var cards = RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎",
                "金色刷新2次|刷新0次|刷新0次",""))
            using (var shop = RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
            using (var sharedCards = RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎",
                "可刷新|已刷新|可刷新","剩余刷新2次"))
            using (var zero = RegionReaderChecks.Draw(640,120,32,false,"已选强化0"))
            using (var one = RegionReaderChecks.Draw(640,210,32,false,"已选强化1","火上浇油"))
            using (var badge = RegionReaderChecks.Draw(640,120,32,false,"已选数量1"))
            using (var broken = RegionReaderChecks.Draw(640,120,32,false,"已选强化1"))
            using (var blank = new Bitmap(720,300)) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds), "宿主必须离屏");
                owner.Show();
                using (var host = new SessionHost(owner, s => pool ? new[] { new[] { slotTarget }, null, null } : null, () => now,
                    state => { sharedCalls++; return new[] { "吞噬灵魂" }; })) {
                    Action<Bitmap,Bitmap> submit = (panel, history) => {
                        now += 100;
                        using (var scene = Compose(owner.ClientSize, panel, history)) {
                            Check(host.Submit(json, session, scene, 1f, now-20, now), "未接收画布");
                            Check(!host.Submit(json, session, scene, 1f, now-20, now), "忙时积压画面");
                        }
                    };
                    int frames = 0;
                    Action<Bitmap,Bitmap,int> step = (panel, history, count) => {
                        submit(panel, history);
                        Drain(host);
                        int actual = host.Current == null ? 0 : host.Current.Tips.Length;
                        Check(actual == count && host.Visible == (count > 0) && !owner.ContainsFocus,
                            "第" + (++frames) + "帧预期" + count + "条，实际" + actual);
                    };
                    step(cards,zero,0); step(cards,zero,3);
                    Check(host.Current.Refresh.Contains("巨像的勇气"), "升阶目标");
                    pool = false; step(cards,zero,3);
                    Check(host.Current.Refresh == "", "池撤回");
                    pool = true;
                    // 同一个棱彩目标提升 12 分。升阶只认眼前一次，下一刷按新卡的品质和剩余次数重算。
                    slotTarget = "热舞怪兽";
                    using (var first = RegionReaderChecks.Draw(960,380,32,false,"选择强化","火上浇油|循环往复|坦克引擎",
                        "金色刷新3次|刷新0次|刷新0次",""))
                    using (var next = RegionReaderChecks.Draw(960,380,32,false,"选择强化","科学狂人|循环往复|坦克引擎",
                        "刷新2次|刷新0次|刷新0次",""))
                    using (var last = RegionReaderChecks.Draw(960,380,32,false,"选择强化","战争交响乐|循环往复|坦克引擎",
                        "刷新1次|刷新0次|刷新0次","")) {
                        step(first,zero,0); step(first,zero,3);
                        Check(host.Current.Refresh == "暂不刷新", "刷新余量不能充当升阶次数");
                        step(next,zero,0); step(next,zero,3);
                        Check(host.Current.Refresh == "左栏刷新找热舞怪兽，余2次", "升阶后普通刷新可追同品质目标");
                        step(last,zero,0); step(last,zero,3);
                        Check(host.Current.Refresh == "暂不刷新", "只剩一次普通刷新时重新比较");
                    }
                    pool = false;
                    Check(sharedCalls == 0, "独立槽不能借用共享池");
                    step(sharedCards,zero,0); step(sharedCards,zero,3);
                    Check(sharedCalls == 1, "共享次数稳定后才读取合法池");
                    using (var scene = Compose(owner.ClientSize, cards, zero)) {
                        now += 300;
                        Check(!host.Submit(json,session,scene,1f,now-270,now) && !host.Visible, "不同步的背包");
                        Check(!host.Submit(json,session,scene,1f,now-800,now-800), "过期采样");
                        Check(!host.Submit(json,session,scene,1f,now,now+1), "未来采样");
                    }
                    step(shop,one,0); step(shop,one,1);
                    step(shop,badge,1);
                    step(shop,broken,0); step(shop,badge,0); step(shop,badge,0);
                    step(shop,one,0); step(shop,one,1);
                    step(blank,one,0); step(shop,badge,0); step(shop,badge,1);
                    step(blank,broken,0); step(shop,badge,0); step(shop,badge,0);
                    step(null,one,0); step(null,one,0);
                    step(shop,badge,0); step(shop,badge,1);
                    step(null,badge,0);
                    host.Interrupt();
                    step(shop,one,0); step(shop,one,1);
                    now += 725; host.Poll();
                    Check(host.Visible, "有效时间内不能提前消失");
                    now += 10; host.Poll(); Check(!host.Visible, "响应先过期");
                    using (var scene = Compose(owner.ClientSize,shop,badge)) {
                        Check(host.Submit(json,session,scene,1f,now,now), "旧响应到期后可接收新画面");
                        Drain(host); Check(!host.Visible, "已过期名单不能由数量单独复活");
                    }
                    step(shop,one,0); step(shop,one,1);
                    now += 751; host.Poll(); Check(!host.Visible, "输入停更");
                    step(shop,badge,0); step(shop,badge,0);
                    step(shop,one,0); step(shop,one,1);
                    using (var old = Compose(owner.ClientSize,cards,zero)) {
                        Check(!host.Submit(json,"retired",old,1f,now-150,now-130), "旧局采样倒序");
                    }
                    step(cards,zero,0); step(cards,zero,0);
                    step(shop,one,0); step(shop,one,1);
                    submit(shop,one);
                    using (var scene = Compose(owner.ClientSize,shop,one)) {
                        now += 40;
                        string otherMap = json.Replace(@"""mapNumber"":12", @"""mapNumber"":11");
                        Check(otherMap != json && !host.Submit(otherMap,session,scene,1f,now,now) && !host.Visible,
                            "地图变化时立即撤回商店建议");
                    }
                    Drain(host); Check(!host.Visible, "上一张地图的迟到识别重新绘制");
                    step(shop,badge,0); step(shop,badge,0);
                    step(shop,one,0); step(shop,one,1);
                    submit(shop,one); owner.ClientSize = new Size(1500,850);
                    Check(!host.Visible, "缩放未立即隐藏"); Drain(host); Check(!host.Visible, "迟到任务重新绘制");
                    step(shop,zero,0); step(shop,zero,0);
                    session = "second";
                    step(cards,zero,0); step(cards,zero,3);
                    submit(shop,one); now += 900; Drain(host); Check(!host.Visible, "过期帧未失效");
                    step(cards,zero,0); step(cards,zero,3);
                    using (var invalid = Compose(owner.ClientSize,cards,zero)) {
                        now += 100;
                        Check(!host.Submit("{}",session,invalid,1f,now,now) && !host.Visible, "响应无效时立即撤回");
                    }
                    frames++;
                    json = AnalysisChecks.Sample("卡莎"); step(cards,zero,0); step(cards,zero,3);
                    using (var four = RegionReaderChecks.Draw(1280,380,32,false,"选择强化",
                        "火上浇油|循环往复|坦克引擎|吞噬灵魂", "刷新0次|刷新0次|刷新0次|刷新0次", "")) {
                        step(four,zero,0); step(four,zero,4);
                        Check(host.Current.Tips[3].Title=="吞噬灵魂" && host.Current.Refresh=="刷新已用完", "第四栏或零次刷新未绘制");
                        step(cards,zero,0); step(cards,zero,3);
                    }
                    submit(cards,zero); session = "third";
                    using (var scene = Compose(owner.ClientSize,cards,zero))
                        Check(!host.Submit(json,session,scene,1f,now,now) && !host.Visible, "换局必须先撤销");
                    Drain(host); Check(!host.Visible, "跨局串帧");
                    string playing = TimedSample(400,9), starting = TimedSample(.02,1);
                    Action<string,Bitmap,int,bool,int> timed = (response,history,delay,accept,tips) => {
                        now += delay;
                        using (var scene=Compose(owner.ClientSize,shop,history)) {
                            Check(host.SubmitTimed(response,scene,1f,now,now)==accept, "自动切局接收状态 " + now);
                            Drain(host);
                            Check((host.Current==null ? 0 : host.Current.Tips.Length)==tips && host.Visible==(tips>0),
                                "自动切局的展示状态 " + now);
                        }
                    };
                    timed(playing,one,100,true,0); timed(playing,one,100,true,1);
                    timed(playing,zero,3000,true,0); timed(playing,zero,100,true,0);
                    timed(playing,one,100,true,0); timed(playing,one,100,true,1);
                    timed(starting,zero,3000,false,0); timed(starting,zero,200,true,0);
                    timed(starting,zero,200,true,1); timed(playing,one,100,false,0);
                    Console.WriteLine("自动切局 10 帧，断线保留已选下限，新局清空，迟到旧帧撤下");
                    Console.WriteLine("连续画布 {0} 帧，异步处理、缩放撤回、原生贴条验证通过，{1} ms", frames, watch.ElapsedMilliseconds);
                }
                owner.Close();
            }
        }
    }
}
