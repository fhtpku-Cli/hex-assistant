using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace HexAssistant {
    public static partial class PanelLocator {
        // 16.24 公开元素的设计尺寸。以每张完整卡框换算比例，不假定固定屏宽或绝对坐标。
        static bool Collect(List<Rectangle> shapes, Rectangle r, Size canvas) {
            if (!IsCard(r, canvas) && !IsControl(r,canvas)) return false;
            if (shapes.Count < 12 && !shapes.Any(a => Math.Abs(a.Left-r.Left)<=3 && Math.Abs(a.Top-r.Top)<=3 &&
                Math.Abs(a.Right-r.Right)<=3 && Math.Abs(a.Bottom-r.Bottom)<=3)) shapes.Add(r);
            return true;
        }

        static bool IsCard(Rectangle r, Size canvas) {
            return r.Height >= canvas.Height * .30 && r.Height <= canvas.Height * .82 &&
                r.Width >= 128 && Math.Abs(r.Width - 364.0 * r.Height / 586) <= 4;
        }

        // 全图长边搜索会略过短按钮。已有完整卡框后只检查预期位置附近的四条边。
        static int? Edge(int[] p, int start, int step, int across, int length, int slack) {
            int? found = null;
            for (int d=-slack; d<=slack; d++) {
                int count=0, at=start+d*across;
                for (int j=0; j<length; j++,at+=step)
                    if (Ink(p[at],p[at-across])) count++;
                if (count < length*.86) continue;
                if (found.HasValue) return null;
                found=d;
            }
            return found;
        }

        static Rectangle ControlEdges(int[] p, Size size, Rectangle near) {
            int w=size.Width, x=near.Left, y=near.Top;
            if (x<=3 || y<=3 || near.Right+6>=w || near.Bottom+6>=size.Height || near.Height<16)
                return Rectangle.Empty;
            var l=Edge(p,(y+4)*w+x,w,1,near.Height-8,3);
            var t=Edge(p,y*w+x+4,1,w,near.Width-8,3);
            if (!l.HasValue || !t.HasValue) return Rectangle.Empty;
            x+=l.Value; y+=t.Value;
            var r=Edge(p,(y+4)*w+x+near.Width,w,1,near.Height-8,3);
            var b=Edge(p,(y+near.Height)*w+x+4,1,w,near.Width-8,3);
            if (!r.HasValue || !b.HasValue) return Rectangle.Empty;
            var box = new Rectangle(x,y,near.Width+r.Value,near.Height+b.Value);
            return IsControl(box,size) ? box : Rectangle.Empty;
        }

        static bool IsControl(Rectangle r, Size canvas) {
            return r.Height >= 16 && r.Height <= canvas.Height / 10 &&
                Math.Abs(r.Width - 78.0 * r.Height / 48) <= 3;
        }

        static bool Detached(int[] pixels, List<Rectangle> shapes, Size canvas, Rectangle history, Rectangle proof,
            out Rectangle[] slots, out Rectangle[] controls) {
            controls = null;
            slots = null;
            var cards = shapes.Where(r => IsCard(r, canvas)).OrderBy(r => r.X).ToArray();
            int n = cards.Length;
            if ((n != 3 && n != 4) || shapes.Count > n * 2) return false;
            var buttons = new Rectangle[n];
            int accounted = n;
            var a = cards[0];
            if (Math.Abs(a.Left + cards[n-1].Right - canvas.Width) > a.Width / 5) return false;
            int pitch = cards[1].Left - a.Left;
            if (pitch < a.Width || pitch > a.Width * 1.5) return false;
            for (int i = 0; i < n; i++) {
                Rectangle c = cards[i];
                if (Math.Abs(c.Top-a.Top)>3 || Math.Abs(c.Height-a.Height)>3 || Math.Abs(c.Width-a.Width)>3 ||
                    Math.Abs(c.Left-a.Left-pitch*i)>5 || (i>0 && c.Left < cards[i-1].Right)) return false;
                var control = Relative(c,147,611,78,48);
                var exact = shapes.Where(r => Math.Abs(r.Top-control.Top)<=3 && Math.Abs(r.Left-control.Left)<=3 &&
                    Math.Abs(r.Width-control.Width)<=3 && Math.Abs(r.Height-control.Height)<=3).ToArray();
                if (exact.Length > 1) return false;
                accounted += exact.Length;
                var button = exact.Length==1 ? exact[0] : ControlEdges(pixels,canvas,control);
                if (button.IsEmpty) return false;
                // 按钮两侧可以容纳上移的已选栏。卡片或按钮本体被挡住仍拒绝。
                if (c.IntersectsWith(history) || button.IntersectsWith(history) ||
                    (!proof.IsEmpty && (c.IntersectsWith(proof) || button.IntersectsWith(proof)))) return false;
                buttons[i]=button;
            }
            if (accounted!=shapes.Count) return false;
            controls = buttons;
            slots = cards;
            return true;
        }

        internal static Rectangle Relative(Rectangle c, int x, int y, int w, int h) {
            return new Rectangle(c.X+(x*c.Width+182)/364, c.Y+(y*c.Height+293)/586,
                (w*c.Width+182)/364, (h*c.Height+293)/586);
        }
    }

    public sealed partial class RegionReader {
        // 3840×2160 的自绘卡名为 48px。独立卡框按高度推算字体，只构造对应字号的整词表。
        const int MaxTitleFont = 48;
        static readonly Lazy<Dictionary<string,string>>[] CenteredFonts = Enumerable.Range(MinFont,MaxTitleFont-MinFont+1)
            .Select(px=>new Lazy<Dictionary<string,string>>(()=>RenderWords(px,true))).ToArray();

        // 单独卡名可能因全角冒号、空格或中英文混排被切成数段。
        // 对整个标题的所有笔画一次匹配，不删除标点，也不拼接已知词的子串。
        static Label WholeTitle(Bitmap area, int px) {
            if (px < MinFont || px > MaxTitleFont) return null;
            var ink = Ink(area);
            var parts = Phrases(ink).ToArray();
            if (parts.Length == 0) return null;
            Rectangle box = parts.Aggregate(Rectangle.Union);
            string word;
            if (!CenteredFonts[px-MinFont].Value.TryGetValue(Shape(ink,box),out word) ||
                word == null || !GameData.Augments.ContainsKey(word)) return null;
            return new Label { Text=word, Box=box };
        }

        internal Frame ReadSeparate(Bitmap canvas, Rectangle[] slots, Rectangle[] controls = null) {
            if (engine == null) return new Frame();
            var names = new List<string>();
            var anchors = new List<Rectangle>();
            foreach (Rectangle c in slots) {
                var title = PanelLocator.Relative(c,38,261,288,33);
                var details = PanelLocator.Relative(c,44,348,276,194);
                using (var area = canvas.Clone(details,PixelFormat.Format32bppArgb)) {
                    if (!Phrases(Ink(area)).Any(r => r.Width >= 20 && r.Height >= 7 && r.Height < area.Height/2)) return new Frame();
                }
                using (var area = canvas.Clone(title,PixelFormat.Format32bppArgb)) {
                    var words = Recognize(area);
                    if (words.Count != 1 || !GameData.Augments.ContainsKey(words[0].Text)) {
                        var titleWord = WholeTitle(area,(24*c.Height+293)/586);
                        if (titleWord == null) return new Frame();
                        words = new List<Label> { titleWord };
                    }
                    if (words == null || words.Count != 1 || !GameData.Augments.ContainsKey(words[0].Text) ||
                        Math.Abs(words[0].X - area.Width / 2) > area.Width / 8 || names.Contains(words[0].Text)) return new Frame();
                    names.Add(words[0].Text);
                }
                // KIWI 仅核对按钮区域，不套用其他模式的次数位置或升阶标记。
                anchors.Add(Rectangle.Union(c,controls==null ? PanelLocator.Relative(c,147,611,78,48) : controls[anchors.Count]));
            }
            string tier = GameData.Augments[names[0]].Tier;
            return new Frame { Phase = Phase.Cards, Names = names.ToArray(), Anchors = anchors.ToArray(),
                Tier = names.All(n => GameData.Augments[n].Tier == tier) ? tier : "" };
        }
    }
}
