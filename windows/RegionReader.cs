using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace HexAssistant {
    // 仅接受调用方传入的局部位图。锚点在图内，调用方负责加回裁剪偏移。
    // 以下简中标签、相对位置均为离线输入假设，不能据此推断实局存在相同文本或按钮。
    public sealed partial class RegionReader {
        // 系统内置 csc 无法将分散的 WinMetadata 与 GAC 引用的 Windows.winmd 统一。
        // 只在初始化时解析 WinRT 接口；语言包缺失时保持静默。
        private readonly object engine, bgra, ignore;
        private readonly MethodInfo asBuffer, createBitmap, recognize, asTask;
        private readonly PropertyInfo lines, words, text, bounds, result;

        private static Type Win(string name) {
            return Type.GetType(name + ", Windows.Foundation, ContentType=WindowsRuntime", true);
        }

        public RegionReader() {
            try {
                var rt = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                var language = Activator.CreateInstance(Win("Windows.Globalization.Language"), "zh-Hans-CN");
                var ocr = Win("Windows.Media.Ocr.OcrEngine");
                var output = Win("Windows.Media.Ocr.OcrResult");
                recognize = ocr.GetMethod("RecognizeAsync");
                lines = output.GetProperty("Lines");
                words = Win("Windows.Media.Ocr.OcrLine").GetProperty("Words");
                var word = Win("Windows.Media.Ocr.OcrWord");
                text = word.GetProperty("Text");
                bounds = word.GetProperty("BoundingRect");
                bgra = Enum.Parse(Win("Windows.Graphics.Imaging.BitmapPixelFormat"), "Bgra8");
                ignore = Enum.Parse(Win("Windows.Graphics.Imaging.BitmapAlphaMode"), "Ignore");
                createBitmap = Win("Windows.Graphics.Imaging.SoftwareBitmap").GetMethods()
                    .Single(m => m.Name == "CreateCopyFromBuffer" && m.GetParameters().Length == 5);
                asBuffer = rt.GetType("System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions")
                    .GetMethod("AsBuffer", new[] { typeof(byte[]) });
                asTask = rt.GetType("System.WindowsRuntimeSystemExtensions").GetMethods()
                    .Single(m => m.Name == "AsTask" && m.GetGenericArguments().Length == 1 &&
                        m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1")
                    .MakeGenericMethod(output);
                result = asTask.ReturnType.GetProperty("Result");
                engine = ocr.GetMethod("TryCreateFromLanguage").Invoke(null, new[] { language });
            } catch (Exception) { engine = null; }
        }


        sealed class Label {
            public string Text;
            public Rectangle Box;
            public int X { get { return Box.Left + Box.Width / 2; } }
            public int Y { get { return Box.Top + Box.Height / 2; } }
        }

        static double Coordinate(object rect, string name) {
            return Convert.ToDouble(rect.GetType().GetProperty(name).GetValue(rect));
        }

        // Windows OCR 会拆开汉字并丢失词内空格，只有归一化后唯一时才还原标题。
        static readonly Dictionary<string,string> Canonical = GameData.Augments.Keys
            .GroupBy(n => String.Concat(n.Where(c => !Char.IsWhiteSpace(c))))
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());

        List<Label> Recognize(Bitmap image) {
            int w = image.Width, h = image.Height;
            var bytes = new byte[w * h * 4];
            var bits = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), bytes, y * w * 4, w * 4);
            } finally { image.UnlockBits(bits); }

            var buffer = asBuffer.Invoke(null, new object[] { bytes });
            using (var bitmap = (IDisposable)createBitmap.Invoke(null, new[] { buffer, bgra, w, h, ignore })) {
                var operation = recognize.Invoke(engine, new object[] { bitmap });
                var task = (Task)asTask.Invoke(null, new[] { operation });
                task.GetAwaiter().GetResult();
                var labels = new List<Label>();
                foreach (object line in (IEnumerable)lines.GetValue(result.GetValue(task))) {
                    Label current = null;
                    foreach (object word in (IEnumerable)words.GetValue(line)) {
                        var value = new string(((string)text.GetValue(word)).Where(c => !char.IsWhiteSpace(c)).ToArray());
                        if (value.Length == 0) continue;
                        var rect = bounds.GetValue(word);
                        var box = new Rectangle((int)Coordinate(rect, "X"), (int)Coordinate(rect, "Y"),
                            (int)Coordinate(rect, "Width"), (int)Coordinate(rect, "Height"));
                        // 合并同一短语的分词，但保留被 OCR 排成同一行的独立列。
                        if (current == null || box.Left - current.Box.Right > Math.Max(current.Box.Height, box.Height)) {
                            current = new Label { Text = value, Box = box };
                            labels.Add(current);
                        } else {
                            current.Text += value;
                            current.Box = Rectangle.Union(current.Box, box);
                        }
                    }
                }
                foreach (var label in labels) {
                    string original;
                    if (Canonical.TryGetValue(label.Text, out original)) label.Text = original;
                }
                return labels;
            }
        }

        static bool NeedsControls(Frame f) {
            return f.Phase == Phase.Cards && (f.CanReroll == null ||
                (f.SlotRemaining != null && f.SlotRemaining.Contains(-1)));
        }

        // 重读只能用同一张图中完整、相符的一排替换缺项，不把两排缺项拼成完整证据。
        internal static bool BetterControls(Frame current, Frame next) {
            if (next.CanReroll == null || (current.Remaining >= 0 && next.Remaining != current.Remaining)) return false;
            if (current.SlotRemaining == null) return true;
            if (next.SlotRemaining == null || next.SlotRemaining.Length != current.SlotRemaining.Length ||
                next.Golden == null || !next.Golden.SequenceEqual(current.Golden)) return false;
            for (int i=0; i<next.SlotRemaining.Length; i++) {
                int value = next.SlotRemaining[i];
                if (value < 0 || (current.SlotRemaining[i] >= 0 && current.SlotRemaining[i] != value)) return false;
            }
            return true;
        }

        public Frame Read(Bitmap image, out int visibleOwnedCount) {
            try {
                return CheckDigits(image,ReadPanel(image,out visibleOwnedCount));
            } catch (Exception) {
                // 无语言包、图像无效或系统 OCR 不可用时，不保留上次结果。
                visibleOwnedCount = -1;
                return new Frame();
            }
        }

        Frame ReadPanel(Bitmap image, out int visibleOwnedCount) {
            visibleOwnedCount = -1;
            if (engine == null || image == null || image.Width > 4096 || image.Height > 4096) return new Frame();
            int width = image.Width, height = image.Height;
            // 宽高比只能用于初筛。同样外形的已选或候选面板仍要按原规则阅读。
            if (PanelLocator.ShopShape(image.Size)) {
                var shop = ReadShop(image);
                if (shop.Phase == Phase.Shop) return shop;
            }
            // 同一帧最多重采样两次。大图先缩到系统识别器常见的字号范围。
            var raw = Parse(image, out visibleOwnedCount);
            if (width < 100 || height < 26) return raw;
            bool large = width > 900 || height > 480;
            for (int pass = 0; pass < 2; pass++) {
                if (raw.Phase != Phase.Quiet && !NeedsControls(raw)) break;
                double scale = large ? (pass == 0 ? .75 : .5)
                    : pass == 0 ? 2.0 : Math.Min(4.0, Math.Min(1080.0/width,540.0/height));
                int w = (int)Math.Round(width*scale), h = (int)Math.Round(height*scale);
                using (var copy = new Bitmap(w,h)) {
                    using (var g = Graphics.FromImage(copy)) {
                        g.InterpolationMode = pass == 0 ? System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic
                            : System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        g.DrawImage(image,new Rectangle(0,0,w,h),0,0,width,height,GraphicsUnit.Pixel);
                    }
                    int count;
                    var next = Parse(copy, out count);
                    if (next.Phase == Phase.Quiet) continue;
                    if (raw.Phase == Phase.Cards) {
                        if (next.Phase != Phase.Cards || !next.Names.SequenceEqual(raw.Names)) return new Frame();
                        if (!BetterControls(raw,next)) continue;
                        next.Anchors = raw.Anchors;
                    } else for (int i=0; i<next.Anchors.Length; i++) {
                        var a = next.Anchors[i];
                        // 使用一致的水平取整，防止相邻两列还原后产生 1px 交叠。
                        next.Anchors[i] = Rectangle.FromLTRB((a.Left*width+w/2)/w, a.Top*height/h,
                            (a.Right*width+w/2)/w, (a.Bottom*height+h-1)/h);
                    }
                    visibleOwnedCount = count;
                    raw = next;
                }
            }
            // 横向四、五项已选区可能较宽，字高仍符合整词补读范围。
            bool compact = !large || (width<=1800 && height<=240) || (width<=1200 && height<=360 && NeedsControls(raw));
            // 四栏每栏最多十个字宽，四行最多十二个字高。
            bool centered = width<=40*MaxTitleFont && height<=12*MaxTitleFont;
            if ((compact || centered) && (raw.Phase == Phase.Quiet || NeedsControls(raw))) {
                var labels = compact ? RecoverLabels(image) : null;
                if (labels==null && centered) labels=CenteredLabels(image);
                if (labels==null && compact) labels=ScaledLabels(image);
                if (labels != null) {
                    int count;
                    var recovered = Parse(image, labels, out count);
                    if (raw.Phase == Phase.Quiet) { visibleOwnedCount = count; return recovered; }
                    if (recovered.Phase != Phase.Quiet && (recovered.Phase != Phase.Cards ||
                        !recovered.Names.SequenceEqual(raw.Names))) return new Frame();
                    if (BetterControls(raw,recovered))
                        return recovered;
                }
            }
            return raw;
        }

        Frame Parse(Bitmap image, out int visibleOwnedCount) {
            return Parse(image, Recognize(image), out visibleOwnedCount);
        }

        Frame Parse(Bitmap image, List<Label> labels, out int visibleOwnedCount) {
            visibleOwnedCount = -1;
            var names = labels.Where(l => GameData.Augments.ContainsKey(l.Text)).ToArray();
            var owned = labels.Where(l => l.Text.StartsWith("已选") || l.Text.StartsWith("已获得")).ToArray();
            var choice = labels.Where(l => Regex.IsMatch(l.Text, "^选择(一个)?(海克斯|强化)(符文)?$")).ToArray();
            var shops = labels.Where(l => l.Text == "装备商店" || l.Text == "所有物品").ToArray();
            // 冲突时不在多个面板中任选一个。已选列表必须独占这块区域。
            if (owned.Length != 0) {
                if (owned.Length != 1 || choice.Length + shops.Length != 0) return new Frame();
                int count = Count(owned[0].Text, "^(?:已选|已获得的?)(?:强化|海克斯)(?:符文)?[:：]?([0-9])(?:个)?$");
                if (count < 0 || names.Length != count || labels.Count != count + 1 ||
                    names.Select(n => n.Text).Distinct().Count() != count || names.Any(n => n.Box.Top < owned[0].Box.Bottom))
                    return new Frame();
                visibleOwnedCount = count;
                // 同一行的字形上下边界可能相差数个像素，不能据此交换槽位。
                bool singleRow = count<2 || names.Max(n=>n.Box.Top)<names.Min(n=>n.Box.Bottom);
                var ordered = singleRow ? names.OrderBy(n=>n.X) : names.OrderBy(n=>n.Y).ThenBy(n=>n.X);
                return new Frame { Phase = Phase.Chosen, Names = ordered.Select(n=>n.Text).ToArray() };
            }
            if (shops.Length != 0) {
                // 旧版同排按钮只为原有自绘输入保留，不用于替代分区控件验证。
                if (PanelLocator.ShopShape(image.Size) || labels.Count != 3 || shops.Length != 1) return new Frame();
                if (choice.Length != 0 || names.Length != 0) return new Frame();
                var buttons = labels.Where(l => l.Text == "购买" || l.Text == "出售" || l.Text == "撤销").ToArray();
                if (buttons.Length < 2 || buttons.Select(b => b.Text).Distinct().Count() < 2 ||
                    buttons.Min(b => b.Box.Top) < shops.Max(s => s.Box.Bottom) + shops[0].Box.Height ||
                    buttons.Max(b => b.Y) - buttons.Min(b => b.Y) > buttons.Max(b => b.Box.Height)) return new Frame();
                return new Frame { Phase = Phase.Shop, Anchors = new[] { Extent(shops.Concat(buttons), image.Size) } };
            }
            // 仅一处字形拆分或误读时，按同排坐标重读该短语一次，仍要求整词精确命中。
            if (choice.Length == 1 && (names.Length == 2 || names.Length == 3)) {
                int lineHeight = names.Max(n => n.Box.Height);
                var missing = labels.Where(l => !names.Contains(l) && l != choice[0] &&
                    Math.Abs(l.Y - names[0].Y) <= lineHeight / 2).ToArray();
                if (missing.Length == 1) {
                    var area = Extent(missing, image.Size);
                    if (area.Width <= 1024 && area.Height <= 256) {
                        using (var enlarged = new Bitmap(area.Width * 2, area.Height * 2)) {
                            using (var g = Graphics.FromImage(enlarged))
                                g.DrawImage(image, new Rectangle(Point.Empty, enlarged.Size), area, GraphicsUnit.Pixel);
                            var retry = Recognize(enlarged);
                            if (retry.Count == 1 && GameData.Augments.ContainsKey(retry[0].Text)) {
                                missing[0].Text = retry[0].Text;
                                names = names.Concat(missing).ToArray();
                            }
                        }
                    }
                }
            }
            if (choice.Length != 1 || (names.Length != 3 && names.Length != 4) || names.Select(n => n.Text).Distinct().Count() != names.Length) return new Frame();
            return Cards(labels, names.OrderBy(n => n.X).ToArray(), choice[0], image.Size);
        }

        const string SharedCounter = "^(?:剩余刷新|刷新次数)[:：]?([0-9])次?$";

        static int Count(string value, string pattern) {
            Match m = Regex.Match(value, pattern);
            return m.Success ? m.Groups[1].Value[0] - '0' : -1;
        }

        // 可见文本外接矩形加半行留白，非面板像素级边界。
        static Rectangle Extent(IEnumerable<Label> group, Size size) {
            var box = group.Select(l => l.Box).Aggregate(Rectangle.Union);
            int pad = group.Max(l => l.Box.Height) / 2;
            box.Inflate(pad, pad);
            return Rectangle.Intersect(new Rectangle(Point.Empty, size), box);
        }

        static Frame Cards(List<Label> labels, Label[] row, Label title, Size size) {
            int height = row.Max(n => n.Box.Height);
            int ncols = row.Length;
            int center = (row[0].X + row[ncols - 1].X) / 2;
            int gap = Enumerable.Range(1, ncols - 1).Min(i => row[i].X - row[i-1].X);
            // 缺边列时剩余三列仍等距，须同时校验整张面板的中心和各栏占位。
            if (Math.Abs(center - size.Width / 2) > gap * .18 ||
                labels.Any(l => l != title && !row.Contains(l) && Math.Abs(l.Y - row[0].Y) <= height / 2)) return new Frame();
            if (row.Min(n => n.Box.Top) < title.Box.Bottom || Math.Abs(title.X - center) > gap / 2 ||
                row.Max(n => n.Y) - row.Min(n => n.Y) > height / 2 || gap < 3 * height ||
                row[ncols-1].X - row[0].X > (ncols - .55) * gap || row.Any(n => n.Box.Width + height > gap)) return new Frame();
            string tier = GameData.Augments[row[0].Text].Tier;
            if (row.Any(n => GameData.Augments[n.Text].Tier != tier)) tier = "";
            var frame = new Frame { Phase = Phase.Cards, Tier = tier, Names = row.Select(n => n.Text).ToArray(),
                Anchors = new Rectangle[ncols] };
            // 离线样图只接受两套格式。标题、卡名和次数分开，避免把“终极刷新”当成按钮。
            var extras = labels.Where(l => l != title && !row.Contains(l)).ToArray();
            var counters = extras.Where(l => l.Text.StartsWith("剩余刷新") || l.Text.StartsWith("刷新次数")).ToArray();
            var controls = extras.Except(counters).ToArray();
            var buttons = new Label[ncols];
            for (int i = 0; i < row.Length; i++) {
                Label n = row[i];
                var column = controls.Where(l => l.Box.Top >= n.Box.Bottom && Math.Abs(l.X - n.X) < gap * .45).ToArray();
                // 整块面板的文字按钮与卡名同轴。前缀被遮住时，剩下的短词也可能合法。
                if (column.Length == 1 && Math.Abs(column[0].X-n.X) <= Math.Max(2,height*.30))
                    buttons[i] = column[0];
                var extent = Extent(column.Concat(new[] { n }), size);
                int half = Math.Min(Math.Min(n.X, size.Width - n.X), gap / 2);
                frame.Anchors[i] = new Rectangle(n.X - half, extent.Top, half * 2, extent.Height);
            }
            int shared = -1;
            if (counters.Length != 0) {
                // 共用计数必须居中且位于整排卡名和所有按钮下方，避免把别处的次数归到这一排。
                if (counters.Length != 1 || Math.Abs(counters[0].X - center) > Math.Max(2,height*.5) ||
                    counters[0].Box.Top < row.Concat(controls).Max(l => l.Box.Bottom)) return frame;
                shared = Count(counters[0].Text, SharedCounter);
                if (shared < 0) return frame;
            }
            if (controls.Length == 0) {
                frame.Remaining = shared;
                return frame;
            }
            // 额外碎片可能是拆开的升阶前缀或数字，不能只取能匹配的一段。
            if (controls.Length != ncols || buttons.Any(b => b == null) ||
                buttons.Max(b => b.Y) - buttons.Min(b => b.Y) > height / 2) return frame;
            if (buttons.All(b => b.Text == "可刷新" || b.Text == "已刷新" || b.Text == "不可刷新")) {
                var enabled = buttons.Select(b => b.Text == "可刷新").ToArray();
                if (shared == 0 && enabled.Any(x => x)) return frame;
                frame.Remaining = shared;
                frame.CanReroll = enabled;
                return frame;
            }
            if (counters.Length != 0) return frame;
            var slots = new int[ncols];
            var golden = new bool[ncols];
            bool missingNumber = false;
            for (int i = 0; i < buttons.Length; i++) {
                slots[i] = Count(buttons[i].Text, "^(?:金色)?刷新([0-9])次$");
                if (slots[i] < 0) {
                    // 所有列均已对齐，且仅一处明确缺数字。缺前缀、整栏或混用格式仍拒绝。
                    if (missingNumber || (buttons[i].Text != "刷新次" && buttons[i].Text != "金色刷新次"))
                        return frame;
                    missingNumber = true;
                }
                golden[i] = buttons[i].Text.StartsWith("金色");
                string current = GameData.Augments[row[i].Text].Tier;
                if (golden[i] && (slots[i] == 0 || (current != "银色" && current != "金色"))) return frame;
            }
            frame.SlotRemaining = slots;
            frame.Golden = golden;
            frame.CanReroll = slots.Select(x => x > 0).ToArray();
            return frame;
        }
    }
}
