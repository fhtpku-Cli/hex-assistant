using System;
using System.Collections.Generic;
using System.Drawing;

namespace HexAssistant {
    // Evidence 自测：只依赖原创合成输入，不接触游戏 / 桌面 / 网络。
    // 入口：HexAssistant.EvidenceChecks.Run()，返回实际执行样例数；失败抛异常。
    public static class EvidenceChecks {
        private static int _samples;
        private static string _tag = "";

        private static void Check(bool ok, string message) {
            if (!ok) throw new Exception("EvidenceChecks[" + _tag + "] 失败: " + message);
        }

        private static Frame Cards(string[] names, int remaining) {
            Frame f = new Frame();
            f.Phase = Phase.Cards;
            f.Names = (string[])names.Clone();
            f.Remaining = remaining;
            f.Tier = "金色";
            f.Anchors = new Rectangle[names.Length];
            for (int i = 0; i < names.Length; i++) f.Anchors[i] = new Rectangle(100 + i * 210, 100, 190, 260);
            return f;
        }

        private static Frame Chosen(string[] names) {
            Frame f = new Frame();
            f.Phase = Phase.Chosen;
            f.Names = (string[])names.Clone();
            f.Remaining = -1;
            f.Tier = "金色";
            return f;
        }

        private static Frame Shop() {
            Frame f = new Frame();
            f.Phase = Phase.Shop;
            f.Names = new string[0];
            f.Remaining = -1;
            f.Anchors = new Rectangle[] { new Rectangle(100, 100, 520, 600) };
            return f;
        }

        private static Frame Quiet() {
            Frame f = new Frame();
            f.Phase = Phase.Quiet;
            f.Names = new string[0];
            f.Remaining = -1;
            return f;
        }

        private static Player P(string session, string champion, int expected) {
            Player p = new Player();
            p.Session = session;
            p.Champion = champion;
            p.ExpectedPicks = expected;
            p.Level = 3;
            p.Gold = 400;
            p.Items = new int[0];
            return p;
        }

        private static readonly string[] Round1 = { "吞噬灵魂", "火上浇油", "循环往复" };
        private static readonly string[] Round1Refresh = { "吞噬灵魂", "火上浇油", "星界躯体" };
        private static readonly string[] Round2 = { "黎明使者的坚决", "不动如山", "面包和黄油" };

        public static int Run() {
            _samples = 0;
            FirstRoundNeedsTwoFrames();
            ChangeHidesFirstFrame();
            RefreshSingleSlotHidesThenConfirms();
            ChosenRecordNeedsPositiveEvidence();
            ChosenPersistsThroughQuiet();
            ChosenMismatchBlocksReady();
            ChosenConflictPauses();
            ChosenPositionChanges();
            DisconnectClearsAndNoBackfill();
            ReconnectChosenRecovery();
            ShopReadyOnlyWhenStable();
            DuplicateFramesStayConfirmed();
            MissingDataIsSilent();
            SessionSwitchClears();
            InputsNotMutated();
            GoldChangeDoesNotHide();
            LevelChangeHides();
            OnlyCardsOrShopReady();
            return _samples;
        }

        private static void FirstRoundNeedsTwoFrames() {
            _tag = "首轮两帧确认";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 0);
            Check(!e.Step(Cards(Round1, 2), p).Ready, "首帧必须隐藏");
            _samples++;
            Snapshot b = e.Step(Cards(Round1, 2), p);
            Check(b.Ready, "两帧一致后应 Ready");
            Check(b.Chosen.Length == 0, "首轮无已选");
            Check(b.Current.Names.Length == 3, "Current 保留候选");
            _samples++;
        }

        private static void ChangeHidesFirstFrame() {
            _tag = "变更首帧隐藏";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 0);
            e.Step(Cards(Round1, 2), p); e.Step(Cards(Round1, 2), p);
            Check(!e.Step(Cards(Round2, 2), p).Ready, "换内容首帧立即隐藏");
            Check(e.Step(Cards(Round2, 2), p).Ready, "一致第二帧恢复");
            _samples++;
        }

        private static void RefreshSingleSlotHidesThenConfirms() {
            _tag = "刷新单槽";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 0);
            e.Step(Cards(Round1, 2), p); e.Step(Cards(Round1, 2), p);
            Check(!e.Step(Cards(Round1Refresh, 1), p).Ready, "刷新后首帧隐藏");
            Snapshot r2 = e.Step(Cards(Round1Refresh, 1), p);
            Check(r2.Ready, "刷新后一致两帧确认");
            Check(r2.Current.Remaining == 1, "读数保留剩余 1 次");
            _samples++;
        }

        private static void ChosenRecordNeedsPositiveEvidence() {
            _tag = "已选正向证据";
            Evidence e = new Evidence();
            Player p0 = P("s1", "芮尔", 0);
            e.Step(Cards(Round1, 2), p0); e.Step(Cards(Round1, 2), p0);
            Snapshot q = e.Step(Quiet(), p0);
            Check(!q.Ready && q.Chosen.Length == 0, "候选消失不得猜已选");
            _samples++;
            Player p1 = P("s1", "芮尔", 1);
            Check(!e.Step(Chosen(new string[] { "吞噬灵魂" }), p1).Ready, "Chosen 帧不 Ready");
            Snapshot c2 = e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            Check(c2.Chosen.Length == 1 && c2.Chosen[0] == "吞噬灵魂", "Chosen 完整记录应被确认");
            Check(!c2.Ready, "Chosen 帧永不 Ready");
            _samples++;
        }

        private static void ChosenPersistsThroughQuiet() {
            _tag = "已选跨静默保留";
            Evidence e = new Evidence();
            Player p1 = P("s1", "芮尔", 1);
            e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            e.Step(Quiet(), p1); e.Step(Quiet(), p1);
            Snapshot r = e.Step(Cards(Round2, 2), p1);
            Check(!r.Ready, "新一轮首帧隐藏");
            Check(r.Chosen.Length == 1, "Quiet/重绘必须保留 Chosen");
            Snapshot r2 = e.Step(Cards(Round2, 2), p1);
            Check(r2.Ready && r2.Chosen.Length == 1, "第二轮两帧后 Ready 且保留 Chosen");
            _samples++;
        }

        private static void ChosenMismatchBlocksReady() {
            _tag = "已选数量冲突";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 1);
            e.Step(Cards(Round2, 2), p);
            Check(!e.Step(Cards(Round2, 2), p).Ready, "ExpectedPicks=1 但无已选 -> 不 Ready");
            _samples++;
            Evidence e2 = new Evidence();
            Player p2 = P("s1", "芮尔", 2);
            e2.Step(Chosen(new string[] { "吞噬灵魂" }), p2);
            Check(e2.Step(Chosen(new string[] { "吞噬灵魂" }), p2).Chosen.Length == 0, "数量不一致的 Chosen 记录不得采信");
            _samples++;
        }

        private static void ChosenPositionChanges() {
            _tag = "独立名单移位";
            var e = new Evidence();
            var p = P("s1", "芮尔", 1);
            var f = Chosen(new[] { "吞噬灵魂" });
            f.Anchors = new[] { new Rectangle(10, 20, 120, 150) };
            e.Step(f,p);
            f.Anchors[0].Offset(2,0);
            Check(e.Step(f,p).Chosen.Length == 0, "同一个输入对象移动后不能和旧帧拼接");
            Check(e.Step(f,p).Chosen.Length == 1, "新位置再读一次才能确认");
            var wrong = Chosen(new[] { "火上浇油" });
            wrong.Anchors = f.Anchors;
            for (int i=0; i<4; i++) Check(e.Step(wrong,p).Chosen.Length == 0, "同数异名不覆盖已选");
            e.Step(Shop(),p);
            Check(!e.Step(Shop(),p).Ready, "冲突后不沿用旧出装");
            e.Step(f,p); e.Step(f,p);
            Check(!e.Step(Shop(),p).Ready && e.Step(Shop(),p).Ready, "完整名单恢复后重新确认商店");
            _samples++;
        }

        private static void ChosenConflictPauses() {
            _tag = "已选证据冲突暂停";
            Evidence e = new Evidence();
            Player p1 = P("s1", "芮尔", 1);
            e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            // 同样数量 1，但换了名字且不含已确认的吞噬灵魂 -> 冲突暂停
            e.Step(Chosen(new string[] { "面包和黄油" }), p1);
            Snapshot c = e.Step(Chosen(new string[] { "面包和黄油" }), p1);
            Check(c.Chosen.Length == 0, "冲突后不得沿用旧证据");
            Snapshot r = e.Step(Cards(Round2, 2), p1);
            Check(!r.Ready, "冲突暂停后不 Ready");
            _samples++;
        }

        private static void DisconnectClearsAndNoBackfill() {
            _tag = "断线清空";
            Evidence e = new Evidence();
            Player p1 = P("s1", "芮尔", 1);
            e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            Snapshot d = e.Step(null, p1);
            Check(!d.Ready && d.Chosen.Length == 0, "断线清空已选");
            e.Step(Cards(Round2, 2), p1);
            Check(!e.Step(Cards(Round2, 2), p1).Ready, "断线后不得凭 ExpectedPicks 补选");
            _samples++;
        }

        private static void ReconnectChosenRecovery() {
            _tag = "重连正向恢复";
            Evidence e = new Evidence();
            Player p1 = P("s1", "芮尔", 1);
            e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            Check(e.Step(Chosen(new string[] { "吞噬灵魂" }), p1).Chosen.Length == 1, "无先前候选也能凭 Chosen 帧恢复");
            _samples++;
        }

        private static void ShopReadyOnlyWhenStable() {
            _tag = "商店";
            Evidence e = new Evidence();
            Player p2 = P("s1", "芮尔", 2);
            e.Step(Chosen(new string[] { "吞噬灵魂", "面包和黄油" }), p2);
            e.Step(Chosen(new string[] { "吞噬灵魂", "面包和黄油" }), p2);
            Check(!e.Step(Shop(), p2).Ready, "商店首帧隐藏");
            Snapshot s2 = e.Step(Shop(), p2);
            Check(s2.Ready, "商店两帧一致 Ready");
            Check(s2.Current.Phase == Phase.Shop, "Phase=Shop");
            _samples++;
            // 无锚点 / 锚点不足 -> 不是开店正证据
            Evidence e3 = new Evidence();
            Frame bad = new Frame(); bad.Phase = Phase.Shop; bad.Names = new string[0]; bad.Remaining = -1;
            e3.Step(bad, p2); e3.Step(bad, p2);
            Check(!e3.Step(bad, p2).Ready, "Shop 无锚点不得 Ready");
            _samples++;
        }

        private static void DuplicateFramesStayConfirmed() {
            _tag = "重复帧";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 0);
            e.Step(Cards(Round1, 2), p); e.Step(Cards(Round1, 2), p);
            Check(e.Step(Cards(Round1, 2), p).Ready, "重复第 3 帧仍 Ready");
            Check(e.Step(Cards(Round1, 2), p).Ready, "重复第 4 帧仍 Ready");
            _samples++;
        }

        private static void MissingDataIsSilent() {
            _tag = "缺失静默";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 0);
            e.Step(Cards(new string[] { "吞噬灵魂", "", "循环往复" }, 2), p);
            Check(!e.Step(Cards(new string[] { "吞噬灵魂", "", "循环往复" }, 2), p).Ready, "空名不 Ready");
            _samples++;
            Evidence e2 = new Evidence();
            e2.Step(Cards(new string[] { "吞噬灵魂", "火上浇油" }, 2), p);
            Check(!e2.Step(Cards(new string[] { "吞噬灵魂", "火上浇油" }, 2), p).Ready, "少一张也不 Ready");
            _samples++;
            Evidence e3 = new Evidence();
            e3.Step(Cards(Round1, -1), p);
            Check(!e3.Step(Cards(Round1, -1), p).Ready, "Remaining=-1 未知不 Ready");
            _samples++;
        }

        private static void SessionSwitchClears() {
            _tag = "换局清空";
            Evidence e = new Evidence();
            Player p1 = P("s1", "芮尔", 1);
            e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            e.Step(Chosen(new string[] { "吞噬灵魂" }), p1);
            Player p2 = P("s2", "芮尔", 1);
            Snapshot x = e.Step(Cards(Round2, 2), p2);
            Check(x.Chosen.Length == 0 && !x.Ready, "换局清空已选");
            _samples++;
        }

        private static void InputsNotMutated() {
            _tag = "不改入参";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 0);
            Frame f = Cards(Round1, 2);
            Snapshot a = e.Step(f, p);
            a.Current.Names[0] = "篡改";
            f.Names[1] = "篡改";
            Check(e.Step(Cards(Round1, 2), p).Current.Names[1] != "篡改", "返回快照隔离入参");
            _samples++;
        }

        private static void GoldChangeDoesNotHide() {
            _tag = "金币变化不算变更";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 0);
            e.Step(Cards(Round1, 2), p);
            Player p2 = P("s1", "芮尔", 0); p2.Gold = 999;
            Check(e.Step(Cards(Round1, 2), p2).Ready, "金币变化不重置确认");
            _samples++;
        }

        private static void LevelChangeHides() {
            _tag = "等级变化首帧隐藏";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 0);
            e.Step(Cards(Round1, 2), p); e.Step(Cards(Round1, 2), p);
            Player p2 = P("s1", "芮尔", 0); p2.Level = 4;
            Check(!e.Step(Cards(Round1, 2), p2).Ready, "等级变化首帧隐藏");
            Check(e.Step(Cards(Round1, 2), p2).Ready, "等级一致第二帧恢复");
            _samples++;
        }

        private static void OnlyCardsOrShopReady() {
            _tag = "只有 Cards/Shop Ready";
            Evidence e = new Evidence();
            Player p = P("s1", "芮尔", 0);
            e.Step(Quiet(), p);
            Check(!e.Step(Quiet(), p).Ready, "Quiet 永不可 Ready");
            _samples++;
        }
    }
}