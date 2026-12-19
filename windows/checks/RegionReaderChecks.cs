using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    public static partial class RegionReaderChecks {
        static void Check(bool success, string reason) {
            if (!success) throw new Exception("局部识别失败：" + reason);
        }

        // 按原图逐栏核对，包括缺失项的位置、原前缀、禁用状态以及所有其余数字。
        internal static bool ExactPartial(Frame f, string buttons, int covered = -1) {
            var cells = buttons.Split('|');
            int n = cells.Length;
            if (n != f.Names.Length || f.Remaining != -1 || f.SlotRemaining == null || f.Golden == null ||
                f.CanReroll == null || f.SlotRemaining.Length != n || f.Golden.Length != n || f.CanReroll.Length != n ||
                f.SlotRemaining.Count(x => x == -1) != 1) return false;
            for (int i = 0; i < n; i++) {
                var expected = i == covered ? string.Concat(cells[i].Where(c => !char.IsDigit(c))) : cells[i];
                int left = f.SlotRemaining[i];
                if (left < -1 || left > 9 || f.CanReroll[i] != (left > 0)) return false;
                string actual = (f.Golden[i] ? "金色" : "") + "刷新" + (left == -1 ? "" : left.ToString()) + "次";
                if (actual != expected) return false;
            }
            return true;
        }

        public static void Run() {
            var timer = Stopwatch.StartNew();
            var reader = new RegionReader();
            int count;
            const string options = "火上浇油|循环往复|坦克引擎";
            using (var b = Draw(960, 380, 32, false, "选择强化", options, "可刷新|已刷新|可刷新", "剩余刷新2次")) {
                var f = reader.Read(b, out count);
                Check(count == -1 && f.Phase == Phase.Cards && f.Tier == "金色" && string.Join("|", f.Names) == options, "三列名称与品质");
                Check(f.Remaining == 2 && f.CanReroll != null && f.CanReroll.SequenceEqual(new[] { true, false, true }), "总次数和各列状态");
                Check(f.Anchors.Length == 3 && f.Anchors[0].Contains(160, 142) && f.Anchors[2].Contains(800, 237), "卡片位置");
            }
            using (var b = Draw(1152, 248, 36, true, "选择强化", options, "剩余刷新")) {
                var f = reader.Read(b, out count);
                Check(f.Phase == Phase.Cards && f.Remaining == -1 && f.CanReroll == null, "深底宽图无清晰数字");
            }
            using (var b = Draw(640, 210, 32, false, "已选强化2", "火上浇油|坦克引擎")) {
                var f = reader.Read(b, out count);
                Check(count == 2 && f.Phase == Phase.Chosen && f.Names.Contains("火上浇油") && f.Names.Contains("坦克引擎"), "已选完整记录");
            }
            using (var b = Draw(640, 210, 32, false, "已选强化2", "火上浇油"))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "已选缺项");
            using (var b = Draw(720, 300, 32, true, "装备商店", "", "出售|购买")) {
                var f = reader.Read(b, out count);
                Check(f.Phase == Phase.Shop && f.Anchors.Length == 1 && f.Anchors[0].Contains(540, 250) && count == -1, "商店锚点");
            }
            using (var b = Draw(720, 300, 32, true, "装备商店", "", ""))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "商店证据消失");
            using (var b = Draw(960, 220, 32, false, "选择强化", "火上浇油|循环往复|循环往复"))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "重复候选");
            using (var b = Draw(640, 120, 32, false, "已选强化0")) {
                var f = reader.Read(b, out count);
                Check(count == 0 && f.Phase == Phase.Chosen && f.Names.Length == 0, "首轮明确零项");
            }
            using (var b = Draw(640, 210, 32, false, "已选强化1", "火上浇油")) {
                var f = reader.Read(b, out count);
                Check(count == 1 && f.Phase == Phase.Chosen && f.Names.SequenceEqual(new[] { "火上浇油" }), "完整单项");
            }
            using (var b = Draw(640, 210, 32, false, "已选强化", "火上浇油"))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "已选无数量");
            using (var b = Draw(960, 260, 32, false, "选择强化", "火上浇油|测试专用|坦克引擎"))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "未知词不能补齐");
            using (var b = Draw(960, 220, 32, false, options))
                Check(reader.Read(b, out count).Phase == Phase.Quiet && count == -1, "孤立名称不能推导面板");
            using (var b = Draw(960, 380, 32, false, "选择强化", options, "金色刷新2次|刷新0次|刷新0次")) {
                var f = reader.Read(b, out count);
                Check(f.Phase == Phase.Cards && f.Tier == "金色" && f.Remaining == -1 &&
                    f.SlotRemaining != null && f.SlotRemaining.SequenceEqual(new[] { 2, 0, 0 }) &&
                    f.Golden.SequenceEqual(new[] { true, false, false }) && f.CanReroll.SequenceEqual(f.Golden), "首栏升阶与两栏零次");
            }
            foreach (string partial in new[] { "|循环往复|坦克引擎|吞噬灵魂", options+"|",
                "火上浇油|循环往复||吞噬灵魂", "火上浇油|未知词|坦克引擎|吞噬灵魂" })
                using (var b = Draw(1280,380,32,false,"选择强化",partial,"刷新2次|刷新1次|刷新0次|刷新1次"))
                    Check(reader.Read(b,out count).Phase==Phase.Quiet,"不得从破损四栏选择三张");
            const string mixed = "急救用具|循环往复|终极刷新";
            const string buttons = "刷新2次|金色刷新1次|刷新0次";
            using (var b = Draw(960, 380, 32, false, "选择强化", mixed, buttons, "")) {
                var f = reader.Read(b, out count);
                Check(f.Phase == Phase.Cards && f.Tier == "" && string.Join("|", f.Names) == mixed && f.Remaining == -1 &&
                    f.SlotRemaining != null && f.SlotRemaining.SequenceEqual(new[] { 2, 1, 0 }) &&
                    f.Golden.SequenceEqual(new[] { false, true, false }) &&
                    f.CanReroll.SequenceEqual(new[] { true, true, false }), "混合品质按列独立计数");
            }
            using (var b = Draw(960, 380, 32, false, "选择强化", mixed, "剩余刷新2次")) {
                var f = reader.Read(b, out count);
                Check(f.Phase == Phase.Cards && f.Remaining == 2 && f.CanReroll == null &&
                    f.SlotRemaining == null && f.Golden == null, "只有共享次数，不能从卡名推断可刷新");
            }
            const string incomplete = "刷新2次|金色刷新次|刷新0次";
            using (var b = Draw(960, 380, 32, false, "选择强化", mixed, incomplete, "")) {
                var f = reader.Read(b, out count);
                Check(f.Phase == Phase.Cards && f.Tier == "" && string.Join("|", f.Names) == mixed &&
                    ExactPartial(f, incomplete), "单栏仅缺数字时禁用该栏，留住其他独立读数");
            }
            var uncertain = new[] {
                new[] { buttons, "剩余刷新2次" },
                new[] { "刷新次|金色刷新次|刷新0次", "" },
                new[] { "刷新2次|金色刷新次|刷新0次", "剩余刷新1次" },
                new[] { "刷新2次|金色刷新1次|金色刷新次", "" },
                new[] { "刷新2次|未知刷新1次|刷新0次", "" },
                new[] { "刷新2次|可刷新|刷新0次", "" },
                new[] { "刷新2次|刷新1次|", "" },
                new[] { "刷新2次|刷新1次|金色刷新1次", "" },
                new[] { "刷新2次|刷新1次|刷新0次", "|金色|" },
                new[] { "可刷新|已刷新|可刷新", "剩余刷新0次" }
            };
            foreach (var rows in uncertain) {
                using (var b = Draw(960, 380, 32, false, "选择强化", mixed, rows[0], rows[1])) {
                    var f = reader.Read(b, out count);
                    Check(f.Phase == Phase.Cards && f.Tier == "" && string.Join("|", f.Names) == mixed &&
                        f.Remaining == -1 && f.SlotRemaining == null && f.Golden == null && f.CanReroll == null,
                        "刷新证据冲突只保留基础卡片 " + string.Join(" / ", rows));
                }
            }
            // 在默认回归保留小窗实际命中用例，并确认缩放后贴条不会被一像素重叠挤掉。
            using (var b = Draw(480,192,16,true,"选择强化",options,"金色刷新2次|刷新0次|刷新0次","")) {
                var small = reader.Read(b,out count);
                Check(small.Phase == Phase.Cards && string.Join("|",small.Names) == options &&
                    small.SlotRemaining != null && small.SlotRemaining.SequenceEqual(new[]{2,0,0}), "16px 重读");
                var placed = Layout.Place(new Rectangle(0,0,960,540), Phase.Cards,small.Anchors,1f);
                Check(placed.Strips.Length == 3 && placed.Strips.All(r=>r.Top<300), "小区域回映位置");
            }
            Console.WriteLine("原创局部位图 {0} 张（含初始化）共 {1} ms", 21 + uncertain.Length, timer.ElapsedMilliseconds);
        }
    }
}
