using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;

namespace HexAssistant {
    internal static class Verify {
        static int failures;
        static readonly List<double> latencies = new List<double>();
        static void Expect(bool ok, string label) {
            if (!ok) { failures++; Console.WriteLine("FAIL: " + label); }
        }
        static void RunSequence(int width, int height, float dpi, string dest) {
            var size = new Size(width,height);
            var bounds = new Rectangle(Point.Empty, size);
            var reader = new TitleReader();
            var evidence = new Evidence();
            var scenes = Simulator.Scenes();
            int strips = 0, names = 0, correct = 0, pass = 0;
            string receipt = "";
            for (int i=0; i<scenes.Length; i++) {
                var root = width + "x" + height + "/" + dpi + ":" + i;
                var scene = scenes[i];
                var watch = Stopwatch.StartNew();
                using (var pixels = Simulator.Draw(scene,size,dpi)) {
                    Snapshot state = null;
                    for (int j=0; j<2; j++) {
                        // 识别只收到位图；同一静态场景采两次。标签只用于后验对照。
                        Frame f = Detector.Detect(pixels,reader);
                        state = evidence.Step(f,scene.Player);
                        Expect(f.Phase == scene.Phase,root+" phase="+f.Phase+" expected="+scene.Phase);
                        if (scene.Phase == Phase.Cards || scene.Phase == Phase.Chosen) {
                            if (j==0) {
                                names+=scene.Labels.Length;
                                correct+=f.Names.Zip(scene.Labels,(a,b)=>a==b).Count(eq=>eq);
                            }
                            Expect(f.Names.SequenceEqual(scene.Labels), root+" got="+string.Join("/",f.Names)+" expected="+string.Join("/",scene.Labels));
                        }
                        if (scene.Phase == Phase.Cards) Expect(f.Remaining==scene.Remaining,root+" refresh="+f.Remaining);
                        if (j==0) Expect(!state.Ready,root+" stale");
                    }
                    if (scene.Phase==Phase.Chosen) Expect(state.Chosen.SequenceEqual(scene.Labels),root+" chosen");
                    var advice = Simulator.Recommend(state);
                    var layout = state.Ready ? Layout.Place(bounds,state.Phase,state.Current.Anchors,dpi,
                        !string.IsNullOrWhiteSpace(advice.Refresh)) : new Placement();
                    int n = scene.Phase==Phase.Cards ? 3 : scene.Phase==Phase.Shop ? 1 : 0;
                    Expect(advice.Tips.Length==n && layout.Strips.Length==n,root+" tips="+advice.Tips.Length+" strips="+layout.Strips.Length);
                    if (layout.Strips.Length==n && advice.Tips.Length==n) pass++;
                    if (n>0 && n==advice.Tips.Length && n==layout.Strips.Length) {
                        foreach(var t in layout.Strips) Expect(bounds.Contains(t) && !state.Current.Anchors.Any(a=>a.IntersectsWith(t)),root+" collision");
                        if (n==3) {
                            Expect(layout.Summary.IsEmpty == string.IsNullOrWhiteSpace(advice.Refresh),root+" refresh summary");
                            Expect(advice.Refresh == (i==0 ? "暂不刷新" : ""),root+" pool "+advice.Refresh);
                            Expect(advice.Tips.Select(t=>t.Title).SequenceEqual(scene.Labels),root+" card order");
                        } else {
                            var title = advice.Tips[0].Title;
                            Expect(!string.IsNullOrEmpty(title) && title!=receipt,root+" unchanged item "+title);
                            if (receipt=="") Expect(title=="千变者贾修",root+" shop item "+title);
                            receipt=title;
                        }
                        using(var g=Graphics.FromImage(pixels)) {
                            StripOverlay.PaintHistory(g,size,state.Chosen,dpi);
                            StripOverlay.Paint(g,layout,advice,dpi);
                        }
                        strips+=n;
                        if (scene.Phase==Phase.Cards) latencies.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    if (dest!=null && (width==1440 || width==1024 || width==1920) && (i==0 || i==4 || i==5 || i==7 || i==9))
                        pixels.Save(Path.Combine(dest,"scene-"+width+"x"+height+"-"+i+".png"),ImageFormat.Png);
                }
            }
            Console.WriteLine("{0}x{1} scale={2} cards={3}/{4} scenes={5}/{6} strips={7}",width,height,dpi,correct,names,pass,scenes.Length,strips);
        }
        public static int Run(string[] args) {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            if(args.Length==1 && args[0]=="--digit-ink") return DigitInkChecks.Run();
            if(args.Length==1 && args[0]=="--title-tables") return TitleTableChecks.Run();
            if(args.Length==1 && args[0]=="--dense-edges") return FontSceneChecks.DenseEdges();
            if(args.Length==1 && args[0]=="--large-sampler") return FontSceneChecks.LargeSampler();
            if(args.Length==1 && args[0]=="--large-cards") return LargeCardChecks.Run();
            if(args.Length==1 && args[0]=="--large-tables") return TitleTableChecks.Large();
            if(args.Length==1 && args[0]=="--rank-stream") return RankReplay.Run();
            if(args.Length==1 && args[0]=="--spell-stream") return OfferPlanChecks.ReplaySpells();
            if(args.Length==1 && args[0]=="--spawn-stream") return OpeningStream.Run(true,true,1);
            if(args.Length==1 && args[0]=="--late-stream") return OpeningStream.Run(true,true,2);
            if(args.Length==1 && args[0]=="--opening-stream") return OpeningStream.Run();
            if(args.Length==1 && args[0]=="--compact-stream") return OpeningStream.Run(true,true);
            if(args.Length==1 && args[0]=="--pending-stream") return OpeningStream.Run(true);
            if(args.Length==1 && args[0]=="--sequence-stream") return SessionChecks.SequenceStream();
            if(args.Length==1 && args[0]=="--input-opening") return OpeningStream.Run(true,true,0,true);
            if(args.Length==1 && args[0]=="--flipped-opening") return OpeningStream.Run(pending:true,compact:true,split:true,dock:OpeningStream.Dock.Flipped);
            if(args.Length==1 && args[0]=="--hud-opening") return OpeningStream.Run(pending:true,compact:true,split:true,dock:OpeningStream.Dock.Scaled);
            if(args.Length==1 && args[0]=="--input-stream") return SessionChecks.ReplayTimeline(true);
            if(args.Length==1 && args[0]=="--body-stream") return SessionChecks.ReplayTimeline(true,true);
            if(args.Length==1 && args[0]=="--body-flow") { BodyChecks.Run(); BodyFlowChecks.Run(); return 0; }
            if(args.Length==1 && args[0]=="--local-flow") return LocalRequestChecks.Run();
            if(args.Length==1 && args[0]=="--timeline-stream") return SessionChecks.ReplayTimeline();
            if(args.Length==1 && args[0]=="--shop-stream") return SessionChecks.ReplayShop();
            if(args.Length==1 && args[0]=="--stream") {
                Console.InputEncoding=new System.Text.UTF8Encoding(false);
                return PlayerChecks.CheckStream()>0 ? 0 : 1;
            }
            if(args.Length==1 && args[0]=="--input-loop") return InputLoopChecks.Run();
            if(args.Length==1 && args[0]=="--late-icon") return SharedFlowChecks.Run(false,true);
            if(args.Length==1 && args[0]=="--shared-flow") return SharedFlowChecks.Run(false);
            if(args.Length==1 && args[0]=="--shared-stream") return SharedFlowChecks.Run(true);
            if(args.Length==1 && args[0]=="--shop-timing") return ShopTimingChecks.Run();
            if(args.Length==1 && args[0]=="--wave-timing") return SamplerFlowChecks.MeasureWave();
            if(args.Length==1 && args[0]=="--sampler") {
                SamplerPauseChecks.Run();
                SamplerResumeChecks.Run();
                SamplerFlowChecks.Run();
                SamplerFaultChecks.Run();
                SamplerPickChecks.Run();
                return 0;
            }
            if(args.Length==2 && (args[0]=="--cold-recovery" || args[0]=="--cold-swap")) {
                int height;
                return Int32.TryParse(args[1],out height) ? FontSceneChecks.ColdRecovery(height,args[0]=="--cold-swap") : 2;
            }
            if(args.Length>0 && args[0]=="--first-display") {
                int height;
                bool clearType=args.Length==3 && args[2]=="--cleartype";
                bool small=args.Length==3 && args[2]=="--small-gray";
                return (args.Length==2 || clearType || small) && Int32.TryParse(args[1],out height)
                    ? FontSceneChecks.FirstDisplay(height,clearType,small) : 2;
            }
            if(args.Length==1 && args[0]=="--cadence") return CadenceChecks.Run();
            if(args.Length==1 && args[0]=="--transitions") return TransitionChecks.Run();
            if(args.Length==1 && args[0]=="--item-stress") {
                ManaChecks.Sweep();
                return ItemPlanChecks.AllFinished();
            }
            if(args.Length==1 && args[0]=="--grid-stress") {
                CompactGridChecks.Matrix();
                DockSizeChecks.Matrix();
                HudScaleChecks.Matrix();
                HistoryBusyChecks.Icons();
                return GridChecks.Scaled();
            }
            if(args.Length==1 && args[0]=="--pick-stress") return PickChecks.SharedNames();
            if(args.Length==1 && args[0]=="--catalog-stress") {
                CardChangeChecks.Run();
                RefreshTagChecks.Sweep();
                return CatalogChecks.Run();
            }
            if(args.Length==1 && args[0]=="--texture-stress") {
                if (FontSceneChecks.DenseEdges()!=0) return 1;
                ToneSequenceChecks.Edges();
                TextureChecks.Run();
                InkChecks.Run();
                InkChecks.Rounding();
                SmallTitleChecks.Run();
                FontSceneChecks.Run();
                ExtraLabelChecks.Run();
                GrayRowChecks.Run();
                RegionReader.CheckRenderedTitles(System.Drawing.Text.TextRenderingHint.AntiAlias);
                RegionReader.CheckRenderedTitles(System.Drawing.Text.TextRenderingHint.AntiAliasGridFit);
                RegionReader.CheckRenderedTitles(System.Drawing.Text.TextRenderingHint.ClearTypeGridFit);
                ClearTypeChecks.Run();
                ExtraLabelChecks.Run(true);
                return 0;
            }
            if(args.Length==1 && args[0]=="--scale-stress") {
                PartialFrameChecks.Matrix();
                ScaleChecks.Run();
                return 0;
            }
            BodyChecks.Run();
            Console.WriteLine("player={0}",PlayerChecks.Run());
            RoundTrackerChecks.Run();
            AlternatingChecks.Run();
            RegionReaderChecks.Run();
            CenteredPanelChecks.Run();
            OfferPlanChecks.Run();
            SpellPairChecks.Run();
            ShopContinuityChecks.Run();
            TearBudgetChecks.Run();
            InactiveRollChecks.Run();
            FirstRollChecks.Run();
            PoolFailureChecks.Run();
            SecondPickChecks.Run();
            SecondOfferChecks.Run();
            TitanChecks.Run();
            TitanOfferChecks.Run();
            ShortMarkChecks.Run();
            BandRollChecks.Run();
            PartialOfferChecks.Run();
            RefreshTagChecks.Run();
            ManaChecks.Run();
            ItemPlanChecks.Run();
            QuestShopChecks.Run();
            QuestSequenceChecks.Run();
            SynergyChecks.Run();
            ConversionChecks.Run();
            UltimateSourceChecks.Run();
            SkillEffectsChecks.Run();
            RankReplay.CheckPanels();
            PartialRankChecks.Run();
            TacticsChecks.Run();
            AnvilChecks.Run();
            RareEffectsChecks.Run();
            AnalysisChecks.Run();
            PanelLocatorChecks.Run();
            GridChecks.Run();
            IconLayerChecks.Run();
            PickChecks.Run();
            GrantChecks.Run();
            BoxHistoryChecks.Run();
            GrantTextChecks.Run();
            SeparateChecks.Run();
            TitleBandChecks.Run();
            ToggleChecks.Run();
            ControlChecks.Run();
            ButtonToneChecks.Run();
            ToneSequenceChecks.Run();
            ShopMotionChecks.Run();
            ShopPanelChecks.Run();
            ShopTabChecks.Run();
            SessionChecks.Run();
            PresenceChecks.Run();
            BusyChecks.Run();
            LoadingChecks.Run();
            InputChecks.Run();
            InputLoopChecks.CheckLoading();
            SpawnChecks.Run();
            RestartRetryChecks.Run();
            SpawnWaveChecks.Run();
            OpeningStream.CheckTransitions();
            PendingSlotChecks.Run();
            CornerChecks.Run();
            BottomEdgeChecks.Run();
            CompactGridChecks.Run();
            HudWindowChecks.Run();
            RefreshBusyChecks.Run();
            SlowPoolChecks.Run();
            PoolEligibilityChecks.Run();
            DetailGapChecks.Run();
            AlternatingWindowChecks.Run();
            HistoryBusyChecks.Run();
            SelectionBusyChecks.Run();
            SharedFlowChecks.Boundaries();
            SharedFlowChecks.LateIcon();
            var dir=args.Length>0?Path.GetFullPath(args[0]):null;
            if (dir!=null) Directory.CreateDirectory(dir);
            Console.WriteLine("layout={0} evidence={1} advice={2}",LayoutChecks.Run(),EvidenceChecks.Run(),AdviceChecks.Run());
            Console.WriteLine("pixels={0}",PixelChecks.Run());
            RunSequence(1440,810,1f,dir);
            RunSequence(1024,576,1f,dir);
            RunSequence(1280,720,1.25f,dir);
            RunSequence(1366,768,1f,dir);
            RunSequence(1920,1080,1.5f,dir);
            RunSequence(2560,1080,1.25f,dir);
            RunSequence(3840,2160,2f,dir);
            RunSequence(960,540,1f,dir);
            RunSequence(1080,607,1f,dir);
            RunSequence(1187,631,1f,dir);
            RunSequence(1280,633,1.25f,dir);
            RunSequence(1449,803,1.25f,dir);
            RunSequence(1600,830,1.5f,dir);
            RunSequence(1921,960,1.75f,dir);
            RunSequence(1024,768,1f,dir);
            RunSequence(3440,1440,1.5f,dir);
            latencies.Sort();
            if(latencies.Count>0) Console.WriteLine("cards_static_2passes count={0} P95={1:F1} ms",latencies.Count,latencies[(int)Math.Ceiling(0.95*latencies.Count)-1]);
            HostChecks.Run();
            TestOwner.Run();
            Console.WriteLine("failures={0}",failures);
            return failures==0?0:1;
        }
    }
}
