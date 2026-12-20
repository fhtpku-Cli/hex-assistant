using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace HexAssistant {
    public sealed partial class RegionReader {
        // 只为纯底、小字号的离线面板补读。按空白带切行、分词，整词笔画必须逐像素一致。
        static bool[,] Ink(Bitmap image, int? background=null) {
            var ink = new bool[image.Width, image.Height];
            var data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                var row = new int[data.Width];
                int paper = background ?? Marshal.ReadInt32(data.Scan0);
                for (int y = 0; y < data.Height; y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    for (int x = 0; x < row.Length; x++) ink[x,y] = row[x] != paper;
                }
            } finally { image.UnlockBits(data); }
            return ink;
        }

        static IEnumerable<Rectangle> Phrases(bool[,] ink, bool whole=false) {
            int w = ink.GetLength(0), h = ink.GetLength(1);
            var columns = new bool[w];
            int top = -1;
            for (int y = 0; y <= h; y++) {
                bool any = false;
                if (y < h) for (int x = 0; x < w; x++) if (ink[x,y]) any = columns[x] = true;
                if (any) { if (top < 0) top = y; continue; }
                if (top < 0) continue;
                int left = -1, right = 0;
                for (int x = 0; x <= w; x++) {
                    if (x < w && columns[x]) {
                        if (left < 0) left = x;
                        right = x + 1;
                    } else if (left >= 0 && (x == w || x - right >= (whole ? y - top : (y - top) / 2))) {
                        int first = y, last = top;
                        for (int i = left; i < right; i++) for (int j = top; j < y; j++) if (ink[i,j]) {
                            first = Math.Min(first, j);
                            last = Math.Max(last, j);
                        }
                        yield return Rectangle.FromLTRB(left, first, right, last + 1);
                        left = -1;
                    }
                }
                Array.Clear(columns, 0, w);
                top = -1;
            }
        }

        static string Shape(bool[,] ink, Rectangle r) {
            var bits = new char[2 + (r.Width * r.Height + 15) / 16];
            bits[0] = (char)r.Width;
            bits[1] = (char)r.Height;
            int n = 0;
            for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++, n++)
                if (ink[x,y]) bits[2 + n / 16] |= (char)(1 << (n % 16));
            return new string(bits);
        }

        static readonly string[] ChoiceTitles={
            "选择强化", "选择海克斯", "选择一个强化", "选择一个海克斯",
            "选择强化符文", "选择海克斯符文", "选择一个强化符文", "选择一个海克斯符文"
        };

        static IEnumerable<string> Vocabulary() {
            foreach (string title in ChoiceTitles) yield return title;
            foreach (string name in GameData.Augments.Keys) yield return name;
            foreach (string label in ShopLabels) yield return label;
            foreach (string text in new[] { "装备商店",
                "可刷新", "不可刷新", "已刷新", "刷新次", "金色刷新次" }) yield return text;
            for (int i = 0; i <= 9; i++) {
                foreach (string prefix in new[] { "已选强化", "已选海克斯", "已获得强化", "已获得海克斯" }) yield return prefix + i;
                foreach (string prefix in new[] { "刷新", "金色刷新", "剩余刷新", "刷新次数" }) yield return prefix + i + "次";
            }
        }

        // 共用次数也可能带冒号，或省略末尾的“次”。
        static IEnumerable<string> CounterVariants() {
            foreach (string prefix in new[]{"剩余刷新","刷新次数"})
            foreach (string separator in new[]{"",":","："})
            for (int i=0;i<=9;i++) {
                yield return prefix+separator+i;
                if (separator.Length!=0) yield return prefix+separator+i+"次";
            }
        }

        static Dictionary<string,string> RenderWords(int px, bool centered = false, ISet<string> selected = null) {
            var map = new Dictionary<string,string>();
            var words = (centered ? Vocabulary().Concat(CounterVariants()) : Vocabulary().Concat(new[]{"刷新","金色刷新","次"})).Distinct().ToArray();
            using (var font = new Font("Microsoft YaHei", px, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var sheet = new Bitmap((words.Max(t => t.Length) + 2) * px, 2 * px))
            using (var format = new StringFormat { Alignment=StringAlignment.Center })
            using (var g = Graphics.FromImage(sheet)) {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                // 先按完整词表确定画布，再过滤以免居中位置发生变化。
                foreach (string word in words) {
                    if (selected!=null && !selected.Contains(word)) continue;
                    g.Clear(Color.Black);
                    if (centered) g.DrawString(word,font,Brushes.White,sheet.Width/2,0,format);
                    else g.DrawString(word, font, Brushes.White, 0, 0);
                    var ink = Ink(sheet);
                    var parts = Phrases(ink).ToArray();
                    if (parts.Length == 0) continue;
                    string key = Shape(ink, parts.Aggregate(Rectangle.Union));
                    // 同形异词不能根据顺序选一个。
                    map[key] = map.ContainsKey(key) ? null : word;
                }
            }
            return map;
        }

        const int MinFont = 10, MaxFont = 30;
        static readonly Lazy<Dictionary<string,string>>[] Fonts = Enumerable.Range(MinFont, MaxFont - MinFont + 1)
            .Select(px => new Lazy<Dictionary<string,string>>(() => RenderWords(px))).ToArray();

        // 同图异名时，只凭一个合法的 OCR 名称仍有组内误读风险。另从原像素匹配完整笔画。
        internal static bool ExactOwned(Bitmap image, Frame text) {
            if (image==null || text==null || text.Phase!=Phase.Chosen || text.Names==null ||
                image.Width>1800 || image.Height>240) return false;
            var labels=RecoverLabels(image) ?? CenteredLabels(image);
            if (labels==null || labels.Count!=text.Names.Length+1) return false;
            string n=text.Names.Length.ToString();
            if (!new[]{"已选强化","已选海克斯","已获得强化","已获得海克斯"}.Any(s=>labels[0].Text==s+n)) return false;
            return labels.Skip(1).All(x=>x.Box.Top>=labels[0].Box.Bottom) &&
                labels.Skip(1).OrderBy(x=>x.X).Select(x=>x.Text).SequenceEqual(text.Names);
        }

        static bool MatchShared(bool[,] ink,Rectangle[] boxes,TitleLookup font,Frame frame) {
            int n=frame.Names.Length;
            string word;
            if (!font.TryGetValue(Shape(ink,boxes.Last()),out word) || word==null ||
                Count(word,SharedCounter)!=frame.Remaining) return false;
            if (frame.CanReroll==null) return boxes.Length==n+2;
            if (boxes.Length!=2*n+2) return false;
            for (int i=0;i<n;i++) {
                if (!font.TryGetValue(Shape(ink,boxes[n+1+i]),out word)) return false;
                if (frame.CanReroll[i] ? word!="可刷新" : word!="不可刷新" && word!="已刷新") return false;
            }
            return true;
        }

        // 仅复核读数时使用。左上角受干扰须其余三个角一致才更换底色。
        static Color CounterPaper(Bitmap image) {
            int x=image.Width-1, y=image.Height-1;
            var other=image.GetPixel(x,y);
            return other==image.GetPixel(0,y) && other==image.GetPixel(x,0) ? other : image.GetPixel(0,0);
        }

        // 仅去掉一个处在留白的独立噪点。词内像素和其它碎片全部保留。
        static Rectangle[] CounterWords(Rectangle[] boxes) {
            var single=boxes.Where(r=>r.Width==1 && r.Height==1).ToArray();
            return single.Length==1 ? boxes.Except(single).ToArray() : boxes;
        }

        static Frame NoCounter(Frame frame) {
            frame.Remaining=-1;
            frame.CanReroll=null;
            frame.SlotRemaining=null;
            frame.Golden=null;
            return frame;
        }

        // 原图标题能确定为居中整词时，用同一字号复核次数，防止重复两帧都把残缺数字读成另一个数。
        static Frame CheckDigits(Bitmap image, Frame frame) {
            if (frame.Phase!=Phase.Cards || (frame.Remaining<0 && frame.SlotRemaining==null)) return frame;
            var paper=CounterPaper(image);
            var ink=Ink(image,paper.ToArgb());
            var boxes=CounterWords(Phrases(ink,true).Take(13).ToArray());
            if (boxes.Length==0) return frame;
            var title=boxes[0];
            if (title.Height<MinFont-2 || title.Height>MaxTitleFont+2) return frame;
            string key=Shape(ink,title);
            int n=frame.Names.Length;
            for (int px=Math.Max(MinFont,title.Height-2);px<=Math.Min(MaxTitleFont,title.Height+2);px++) {
                var font=CenteredFonts[px-MinFont].Value;
                string word;
                if (!font.TryGetValue(key,out word) || !ChoiceTitles.Contains(word)) continue;
                // 只复核已有读数，不从断开的碎片恢复数字，也不猜缺字栏。
                if (frame.SlotRemaining==null) {
                    if (MatchShared(ink,boxes,font,frame)) return frame;
                } else {
                    var controls=boxes.Skip(1+n).ToArray();
                    bool ok=true;
                    for (int i=0;i<n;i++) {
                        if (frame.SlotRemaining[i]<0) continue;
                        var parts=controls.Where(r=>(r.X+r.Width/2)*n/image.Width==i).ToArray();
                        string label=(frame.Golden[i]?"金色":"")+"刷新"+frame.SlotRemaining[i]+"次";
                        if (parts.Length!=1 || !font.TryGetValue(Shape(ink,parts[0]),out word) || word!=label) {
                            ok=false; break;
                        }
                    }
                    if (ok) return frame;
                }
                return NoCounter(frame);
            }
            return ScaledCounters(image,paper,boxes,frame) ? frame : NoCounter(frame);
        }

        // 全角标点可能把词分段。放宽分词间隙后仍要用同一字号核对整张图的所有字形。
        static List<Label> CenteredLabels(Bitmap image,bool retryCounter=false) {
            var ink=Ink(image);
            var boxes=Phrases(ink,true).Take(13).ToArray();
            var labels=MatchCentered(ink,boxes);
            if (labels!=null || !retryCounter) return labels;
            // 只补读整词相符的选择面板，不放宽已选列表的判定。
            var paper=CounterPaper(image);
            if (paper!=image.GetPixel(0,0)) {
                ink=Ink(image,paper.ToArgb());
                boxes=Phrases(ink,true).Take(13).ToArray();
            } else if (!boxes.Any(r=>r.Width==1 && r.Height==1)) return null;
            labels=MatchCentered(ink,CounterWords(boxes));
            return labels!=null && ChoiceTitles.Contains(labels[0].Text) ? labels : null;
        }

        static List<Label> MatchCentered(bool[,] ink,Rectangle[] boxes) {
            if (boxes.Length<2 || boxes.Length>10) return null;
            int height=boxes.Max(b=>b.Height);
            if (height<MinFont-2 || height>MaxTitleFont+2) return null;
            var keys=boxes.Select(r=>Shape(ink,r)).ToArray();
            List<Label> found=null;
            for (int px=Math.Max(MinFont,height-2);px<=Math.Min(MaxTitleFont,height+2);px++) {
                var map=CenteredFonts[px-MinFont].Value;
                var labels=new List<Label>();
                for (int i=0;i<keys.Length;i++) {
                    string word;
                    if (!map.TryGetValue(keys[i],out word) || word==null) break;
                    labels.Add(new Label {Text=word,Box=boxes[i]});
                }
                if (labels.Count!=keys.Length) continue;
                if (found!=null && !found.Select(l=>l.Text).SequenceEqual(labels.Select(l=>l.Text))) return null;
                found=labels;
            }
            return found;
        }

        static List<Label> RecoverLabels(Bitmap image) {
            var ink = Ink(image);
            var boxes = Phrases(ink).Take(11).ToArray();
            if (boxes.Length == 0 || boxes.Length > 10) return null;
            int height = boxes.Max(r => r.Height);
            if (height < MinFont - 2 || height > MaxFont + 2) return null;
            // 对齐自绘的上下两行。仅在第一行精确匹配单项已选时才允许整行补读，
            // 避免把多项名单、候选标题或数量标签当作一个完整名字。
            if (boxes.Length >= 2 && boxes.Skip(1).All(r => r.Top >= boxes[0].Bottom)) {
                var body = boxes.Skip(1).Aggregate(Rectangle.Union);
                if (body.Height <= height+2 && Math.Abs(body.Left+body.Right-image.Width)<=height) {
                    var titleKey=Shape(ink,boxes[0]);
                    var bodyKey=Shape(ink,body);
                    for (int px=Math.Max(MinFont,height-2); px<=Math.Min(MaxFont,height+2); ++px) {
                        var map=CenteredFonts[px-MinFont].Value;
                        string title, word;
                        if (map.TryGetValue(titleKey,out title) && (title=="已选强化1" || title=="已选海克斯1") &&
                            map.TryGetValue(bodyKey,out word) && word!=null && GameData.Augments.ContainsKey(word))
                            return new List<Label> { new Label { Text=title, Box=boxes[0] }, new Label { Text=word, Box=body } };
                    }
                }
            }
            var keys = boxes.Select(r => Shape(ink,r)).ToArray();
            List<Label> found = null;
            for (int px = Math.Max(MinFont, height - 2); px <= Math.Min(MaxFont, height + 2); px++) {
                var map = Fonts[px - MinFont].Value;
                var labels = new List<Label>();
                bool paired = false;
                for (int i = 0; i < keys.Length; i++) {
                    string word;
                    if (!map.TryGetValue(keys[i], out word)) break;
                    if (word == null) return null;
                    var box = boxes[i];
                    if (word == "次") break;
                    if (word == "刷新" || word == "金色刷新") {
                        // 只接纳同一行、中间恰有一位数字空隙的两个完整词块，始终记为缺数。
                        string end;
                        if (paired || i+1 >= keys.Length || !map.TryGetValue(keys[i+1],out end) || end != "次") break;
                        var next = boxes[++i];
                        int gap = next.Left - box.Right;
                        if (gap < px*.45 || gap > px*.9 || Math.Abs(next.Bottom-box.Bottom)>2) break;
                        paired = true;
                        word += end;
                        box = Rectangle.Union(box,next);
                    }
                    labels.Add(new Label { Text = word, Box = box });
                }
                if (labels.Count != boxes.Length - (paired ? 1 : 0)) continue;
                if (found != null && !labels.Select(l => l.Text).SequenceEqual(found.Select(l => l.Text))) return null;
                found = labels;
            }
            return found;
        }
    }
}
