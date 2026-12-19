using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HexAssistant {
    // 在自有窗体的 UI 线程使用。每次只接受一张已有的内存图，采样方保留原件。
    internal sealed class SessionHost : IDisposable {
        const int LifetimeMs = 750;
        readonly Form owner;
        readonly ISessionSurface overlay;
        readonly Analysis analyzer;
        readonly MatchSequence sequence = new MatchSequence();
        readonly Timer timer = new Timer { Interval = 25 };
        readonly Func<long> clock;
        readonly Func<Snapshot,string[][]> slots;
        readonly Func<Snapshot,string[]> shared;
        Task<Analysis.Observation> pending;
        long sampled, displayed, lastTime = -1, lastResponse = -1, submitted;
        Player submittedPlayer;
        Rectangle[] regions, buttons;
        CardChanges cards, records, markers, columns;
        readonly OwnedGrid grid;
        Rectangle iconPanel;
        bool compact;
        Phase locatedPhase, requiredPhase;
        Frame row;
        string session;
        float scale;
        bool discarded, disposed, committing, unlocatedGap;

        internal SessionHost(Form owner, Func<Snapshot,string[][]> pools = null, Func<long> now = null,
            Func<Snapshot,string[]> sharedPool = null, OwnedGrid references = null)
            : this(new StripOverlay(owner),pools,now,sharedPool,references) {
            this.owner = owner;
            owner.Resize += Lost;
            owner.Deactivate += Lost;
            owner.VisibleChanged += Lost;
            owner.HandleDestroyed += Lost;
            owner.Disposed += Closed;
        }

        internal SessionHost(ISessionSurface surface, Func<Snapshot,string[][]> pools = null, Func<long> now = null,
            Func<Snapshot,string[]> sharedPool = null, OwnedGrid references = null) {
            analyzer = new Analysis(references);
            grid = references;
            overlay = surface;
            slots = pools;
            shared = sharedPool;
            var watch = Stopwatch.StartNew();
            clock = now ?? (() => watch.ElapsedMilliseconds);
            timer.Tick += Tick;
            timer.Start();
        }

        internal bool Busy { get { return pending != null || committing; } }
        internal int CompletedFrames { get; private set; }
        internal bool Stopped { get { return disposed; } }
        internal bool CanSample { get { return !disposed && overlay.CanShow(); } }
        internal bool Selecting { get { return row != null && row.Phase == Phase.Cards; } }
        // 首次展示后即使选中动画暂时撤下贴条，也不能按初次定位处理。
        bool shown;
        internal bool Confirming { get { return !shown && !discarded && regions != null && cards != null; } }
        internal bool AwaitingPick { get { return shown && Selecting && analyzer.AwaitingPick; } }
        internal bool Visible { get { return overlay.Visible; } }
        internal Advice Current { get; private set; }

        internal event Action Interrupted;
        void Lost(object sender, EventArgs args) { Interrupt(); }
        void Closed(object sender, EventArgs args) { Dispose(); }
        void Tick(object sender, EventArgs args) { Poll(); }

        void Clear() {
            overlay.Hide();
            Current = null;
        }

        internal void Interrupt() {
            locatedPhase = requiredPhase = Phase.Quiet;
            shown = false;
            regions = buttons = null;
            cards = records = markers = columns = null;
            iconPanel = Rectangle.Empty;
            row = null;
            Discard();
            if (Interrupted != null) Interrupted();
        }

        // 仅在原图标区域仍可核对时保留消歧结果。独立画面不能增加确认次数。
        void WithdrawPanel(Player player, long time) {
            if (iconPanel.IsEmpty || records == null || !analyzer.PausePanel(player,time,iconPanel)) {
                Interrupt();
                return;
            }
            discarded = true;
            shown = false;
            regions = buttons = null;
            cards = markers = columns = null;
            row = null;
            Clear();
        }

        void Discard(int slot = -1, bool[] unchanged = null) {
            discarded = true;
            if (unchanged != null) analyzer.InterruptColumns(unchanged);
            else if (slot >= 0) analyzer.SkipSelection(slot);
            else analyzer.Interrupt();
            Clear();
        }

        // 两个时间戳共用宿主单调时钟，不能把旧响应当成刚采到的数据。
        internal long Now { get { return clock(); } }

        // 忙时仍检查撤回条件和加载证据，返回 false 表示未接收图像，不积压。
        internal bool Submit(string response, string key, Bitmap canvas, float dpi, long responseMs, long imageMs) {
            return SubmitCore(response,key,canvas,dpi,responseMs,imageMs,false);
        }

        internal bool SubmitTimed(string response, Bitmap canvas, float dpi, long responseMs, long imageMs) {
            // 加载时可能只有接口响应。它只能推进局次，不能充当画面、刷新展示有效期或排队。
            if (canvas==null) {
                if (disposed) return false;
                Interrupt();
                long now=clock();
                if (responseMs<0 || responseMs>now || now-responseMs>LifetimeMs || responseMs<=lastResponse) {
                    sequence.CancelPending();
                    return false;
                }
                lastResponse=responseMs;
                sequence.Read(response,responseMs);
                return false;
            }
            return SubmitCore(response,null,canvas,dpi,responseMs,imageMs,true);
        }

        bool SubmitCore(string response, string key, Bitmap canvas, float dpi, long responseMs, long imageMs, bool timed) {
            if (disposed) return false;
            long now = clock();
            if ((!timed && String.IsNullOrWhiteSpace(key)) || String.IsNullOrEmpty(response) || canvas == null ||
                canvas.Size != overlay.ClientSize || !overlay.CanShow() ||
                imageMs < 0 || responseMs < 0 || imageMs > now || responseMs > now ||
                now - Math.Min(imageMs,responseMs) > LifetimeMs || Math.Abs(imageMs - responseMs) > 250 ||
                !(dpi > 0 && dpi <= 8) || now < 0) {
                if (timed) sequence.CancelPending();
                Interrupt(); return false;
            }
            // 先检查输入顺序，再允许切局。迟到的旧局不能清空当前已选下限。
            if (imageMs < lastTime || responseMs < lastResponse || (imageMs == lastTime && !Busy)) {
                if (timed) sequence.CancelPending();
                Interrupt(); return false;
            }
            lastTime = imageMs;
            lastResponse = responseMs;
            Player parsed = timed ? sequence.Read(response,responseMs) : PlayerParser.Parse(response,key,true);
            if (parsed == null || (timed && imageMs < sequence.RestartedAt)) { Interrupt(); return false; }
            return Process(parsed,canvas,dpi,responseMs,imageMs);
        }

        // 只按已定位的面板忽略无关变化。在途图返回时必须仍是这一种面板。
        bool SameSubmittedBuild(Player player) {
            if (submittedPlayer == null) return false;
            bool same = RoundTracker.SameBuild(player,submittedPlayer);
            bool crosses = ItemPlan.EarlyTear(player) != ItemPlan.EarlyTear(submittedPlayer);
            if (same && !crosses) return true;
            if (regions == null || discarded || committing) return false;
            if (locatedPhase == Phase.Shop) {
                if (!same && !RoundTracker.SameBuild(player,submittedPlayer,true)) return false;
                if (crosses && analyzer.GoldChangesShop(player,submittedPlayer)) return false;
            } else if (locatedPhase != Phase.Cards || !same) return false;
            if (pending != null) requiredPhase = locatedPhase;
            return true;
        }

        // 只在收到新的本人响应后允许一张画面进入识别。只保存解析后的本人状态。
        internal Player Receive(string response,long stamp) {
            if (disposed) return null;
            long now = clock();
            if (stamp < 0 || stamp <= lastResponse || stamp > now || now - stamp > LifetimeMs) {
                RejectInput();
                return null;
            }
            lastResponse = stamp;
            var player = sequence.Read(response,stamp);
            if (player == null) Interrupt();
            else if (submittedPlayer != null && !SameSubmittedBuild(player))
                WithdrawPanel(player,stamp);
            return player;
        }

        internal void RejectInput() {
            if (disposed) return;
            sequence.CancelPending();
            Interrupt();
        }

        internal bool ReceiveFrame(Player player,long stamp,Bitmap canvas,float dpi,long imageMs) {
            if (disposed) return false;
            long now = clock();
            // 明确缺图只撤回显示，不抹掉连续两次合法的加载响应。
            if (canvas == null) { Interrupt(); return false; }
            if (canvas.Size != overlay.ClientSize || !overlay.CanShow() ||
                imageMs < 0 || imageMs <= lastTime || imageMs > now || now-imageMs > LifetimeMs ||
                !(dpi > 0 && dpi <= 8) || (player != null && (stamp != lastResponse ||
                imageMs < stamp || imageMs-stamp > 250 || now-stamp > LifetimeMs))) {
                RejectInput();
                return false;
            }
            lastTime = imageMs;
            if (player != null) return Process(player,canvas,dpi,stamp,imageMs);
            // 无独立响应时，新图只用于撤回，既不积累读数也不延长旧建议寿命。
            if (scale != dpi || (submittedPlayer != null && now-sampled > LifetimeMs)) Interrupt();
            else if (submittedPlayer != null) ObserveChanges(submittedPlayer,canvas,imageMs,true);
            return false;
        }

        void ObserveChanges(Player parsed,Bitmap canvas,long imageMs,bool onlyCheck) {
            // 旧框消失或本人构筑变化时，先撤掉贴条。正常切换须保留连续选卡证据。
            // 外框向外扩展时，原框内的像素可能完全不变。双列还要核对已定位的三条可见边。
            // 同色缺像素不会改变亮度边缘。独立帧和忙时也要立即撤回，不能跨缺口保留选中证据。
            if ((!iconPanel.IsEmpty && !OwnedGrid.CompletePanel(canvas,iconPanel)) ||
                (markers!=null && Array.Exists(regions,r=>!OwnedGrid.Opaque(canvas,OwnedGrid.Marker(r))))) {
                Interrupt();
                return;
            }
            bool lostIcons = !iconPanel.IsEmpty && (compact
                ? PanelPresence.Missing(canvas,new[]{iconPanel}) || !OwnedGrid.ClearMargin(canvas,iconPanel)
                : !grid.ClearCorner(canvas,iconPanel));
            bool missing = lostIcons || (regions != null && PanelPresence.Missing(canvas,regions)) ||
                (buttons != null && PanelPresence.Missing(canvas,buttons,true));
            var next = missing || cards == null ? null : cards.Resample(canvas);
            var history = records == null || (missing && iconPanel.IsEmpty) ? null : records.Resample(canvas);
            var status = missing || markers == null ? null : markers.Resample(canvas);
            bool changed = next != null && cards.Differs(next);
            bool selected = status != null && markers.Differs(status);
            bool changedRecord = history != null && records.Differs(history);
            bool sameBuild = SameSubmittedBuild(parsed);
            if (missing || changed || changedRecord || selected || !sameBuild) {
                if (Busy || onlyCheck) {
                    if (lostIcons || ((missing || !sameBuild) && (changedRecord || selected || changed))) Interrupt();
                    else if (missing || !sameBuild) WithdrawPanel(parsed,imageMs);
                    else {
                        // 只在确认原排没动且出现配套标记时保留槽位约束。
                        int slot = !changed && markers != null && (selected || changedRecord)
                            ? grid.Selection(canvas,regions,row) : -1;
                        // 忙时尚有一帧未核对，不能跨越。只有空闲时的独立换牌能逐栏保留排除依据。
                        bool[] same = null;
                        if (!Busy && changed && !selected && !changedRecord && columns != null && records != null)
                            same = columns.Unchanged(columns == cards ? next : columns.Resample(canvas));
                        Discard(slot,same);
                    }
                } else {
                    Clear();
                    if (missing) {
                        regions = buttons = null;
                        if (lostIcons || changedRecord) iconPanel = Rectangle.Empty;
                    }
                    cards = next;
                    records = history;
                    markers = status;
                }
            }
            // 还没有框时不能核对中途出现的画面。重复提交同一采样时刻不算新帧。
            if (pending != null && regions == null && imageMs > submitted) unlocatedGap = true;
        }

        bool Process(Player parsed,Bitmap canvas,float dpi,long responseMs,long imageMs) {
            long now = clock();
            string key = parsed.Session;
            if (key != session) {
                Interrupt();
                if (Busy) return false;
                analyzer.Reset();
                session = key;
            }
            if (scale != dpi || (submittedPlayer != null && now - sampled > LifetimeMs)) Interrupt();
            ObserveChanges(parsed,canvas,imageMs,false);
            if (Busy) return false;
            unlocatedGap = false;
            requiredPhase = Phase.Quiet;
            submittedPlayer = parsed;
            submitted = imageMs;
            sampled = Math.Min(responseMs, imageMs);
            scale = dpi;
            discarded = false;
            var copy = (Bitmap)canvas.Clone();
            pending = Task.Run(() => {
                using (copy) {
                    try {
                        var result = analyzer.Scan(parsed, copy);
                        if (result != null) {
                            if (!result.Owned.IsEmpty) {
                                var areas = result.Proof.IsEmpty ? new[]{result.Owned} : new[]{result.Owned,result.Proof};
                                result.Records = new CardChanges(copy,areas,true);
                            }
                            if (result.Panel.Phase == Phase.Shop) {
                                var shop = result.Panel.Anchors[0];
                                // 分区店面重找页签并核对三个按钮。旧版三词样图整块都属于控件区。
                                var controls = PanelLocator.ShopShape(shop.Size) ? PanelLocator.ShopControls(shop) : new[]{shop};
                                result.Changes = new CardChanges(copy,controls,true,shopControls:controls.Length>1);
                            } else if (result.Panel.Phase == Phase.Cards) {
                                result.Changes = new CardChanges(copy,result.Regions);
                                result.Columns = result.Regions.Length > 1 ? result.Changes
                                    : new CardChanges(copy,result.Panel.Anchors,true);
                                if (grid != null && grid.HasStates && result.IconKeys != null && result.Regions.Length > 1) {
                                    var marks = Array.ConvertAll(result.Regions,OwnedGrid.Marker);
                                    result.Markers = new CardChanges(copy,marks,true);
                                }
                            }
                        }
                        return result;
                    }
                    catch (Exception) { return null; }
                }
            });
            return true;
        }

        internal void Poll() {
            if (disposed) return;
            long now = clock();
            if (Current != null && (!Visible || !overlay.CanShow() || now < displayed)) Interrupt();
            else if (Current != null && now - displayed > LifetimeMs) {
                // 新样本已按时进入识别时只撤下旧贴条。没有新输入时，停止复用旧名单。
                if (Busy && now - sampled <= LifetimeMs) Clear();
                else Interrupt();
            }
            if (pending == null || !pending.IsCompleted) return;
            var done = pending;
            pending = null;
            if (!overlay.CanShow() || now < sampled || now - sampled > LifetimeMs) { Interrupt(); return; }
            if (discarded) {
                // 迟到的结果不能增加确认次数。若在途画面已与保留的名单冲突，仍要否决延续。
                if (!iconPanel.IsEmpty && regions == null) {
                    var old = done.Status == TaskStatus.RanToCompletion ? done.Result : null;
                    if (old == null || old.Owned != iconPanel || old.Compact != compact ||
                        !analyzer.PausePanel(old.Player,submitted,iconPanel,old)) Interrupt();
                }
                return;
            }
            try {
                committing = true;
                var input = done.GetAwaiter().GetResult();
                if (input == null || input.Client != overlay.ClientSize ||
                    (requiredPhase != Phase.Quiet && input.Panel.Phase != requiredPhase)) { Interrupt(); return; }
                locatedPhase = input.Panel.Phase;
                Placement placement;
                bool locateOnly = unlocatedGap && (input.Regions != null || records == null);
                regions = input.Regions;
                buttons = input.Buttons;
                cards = input.Changes;
                columns = input.Columns;
                records = input.Records;
                iconPanel = input.IconKeys == null ? Rectangle.Empty : input.Owned;
                compact = input.Compact;
                markers = input.Markers;
                row = markers == null ? null : input.Panel;
                if (locateOnly) {
                    // 保留定位与笔画计数，使紧随其后的高频采样能比较变化。该帧不累计为选卡或开店证据。
                    if (!analyzer.PausePanel(input.Player,submitted,iconPanel,input))
                        analyzer.Interrupt();
                    Clear();
                    return;
                }
                var advice = analyzer.Commit(input, submitted, scale, out placement, null, slots, shared);
                CompletedFrames++;
                if (advice.Tips.Length == 0) { Clear(); return; }
                if (discarded || clock() - sampled > LifetimeMs) { Interrupt(); return; }
                overlay.Present(placement, advice, scale);
                if (!overlay.Visible) { Interrupt(); return; }
                shown = true;
                Current = advice;
                displayed = sampled;
            } catch (Exception) { Interrupt(); }
            finally { committing = false; }
        }

        public void Dispose() {
            if (disposed) return;
            disposed = true;
            timer.Dispose();
            if (owner != null) {
                owner.Resize -= Lost;
                owner.Deactivate -= Lost;
                owner.VisibleChanged -= Lost;
                owner.HandleDestroyed -= Lost;
                owner.Disposed -= Closed;
            }
            Interrupt();
            overlay.Dispose();
            pending = null;
        }
    }
}
