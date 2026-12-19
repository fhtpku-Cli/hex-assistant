using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    // 独立自绘的整窗字体场景检查：不调用生产坐标/绘制函数，不读取真实截图或游戏数据。
    // 所有图形、图标和候选文字都由本文件按 16.24 设计坐标重画，再交给真实 Scan/Commit 链路。
    internal static partial class FontSceneChecks {
        static readonly string[] Titles = { "火上浇油", "循环往复", "坦克引擎", "吞噬灵魂" };
        static readonly string[][] Lines = {
            new[] { "午后的风很轻", "沿河走慢慢回家" },
            new[] { "清晨的街道很安静", "去花店挑一束花" },
            new[] { "周末在公园散步", "看云慢慢飘过去" },
            new[] { "厨房里飘着饭香", "窗外刚下过小雨" }
        };
        static readonly Size[] Sizes = { new Size(1440, 900), new Size(1600, 900), new Size(1920, 1080), new Size(2560, 1440) };
        static readonly int[] ColumnCounts = { 3, 4 };
        const string ChosenName = "急救用具";

        enum Defect { None, MissingBody, DuplicateTitle, TwoTitles, MissingCharacter, MissingButton, FirstTitleTypo }

        sealed class Face {
            internal readonly string Label;
            internal readonly string Installed;
            internal readonly string[] Aliases;
            internal readonly FontStyle Style;

            internal Face(string label, string installed, FontStyle style, params string[] aliases) {
                Label = label;
                Installed = installed;
                Style = style;
                Aliases = aliases;
            }
        }

        sealed class MissException : Exception {
            internal MissException(string message) : base(message) { }
        }

        static void Expect(bool ok, string message) {
            if (!ok) throw new MissException(message);
        }

        static double Scale(Size size) { return size.Height / 1200.0; }
        static int Px(double value, double scale) { return (int)Math.Round(value * scale); }

        static Rectangle Card(Size size, int n, int i) {
            double scale = Scale(size);
            int center = size.Width / 2 + (int)Math.Round((i - (n - 1) * .5) * .342 * size.Height);
            return new Rectangle(center - Px(182, scale), Px(237, scale), Px(364, scale), Px(586, scale));
        }

        static Rectangle Owned(Size size) {
            double scale = Scale(size);
            int w = Px(228, scale), h = Px(159, scale);
            return new Rectangle(Px(10, scale), size.Height - h - Px(10, scale), w, h);
        }

        static Rectangle Relative(Rectangle card, double scale, int x, int y, int w, int h) {
            return new Rectangle(card.X + Px(x, scale), card.Y + Px(y, scale), Px(w, scale), Px(h, scale));
        }

        static Rectangle TitleBox(Rectangle card, double scale) { return Relative(card, scale, 38, 261, 288, 33); }
        static Rectangle BodyBox(Rectangle card, double scale) { return Relative(card, scale, 44, 348, 276, 194); }
        static Rectangle ButtonBox(Rectangle card, double scale) { return Relative(card, scale, 147, 611, 78, 48); }

        static string Box(Rectangle r) { return r.Left + "," + r.Top + " " + r.Width + "×" + r.Height; }

        static string Find(HashSet<string> present, string label, params string[] aliases) {
            foreach (string alias in aliases) if (present.Contains(alias)) return alias;
            throw new InvalidOperationException("本机缺少字体 " + label + "，候选：" + String.Join("/", aliases));
        }

        static Face[] ResolveFaces() {
            using (var installed = new InstalledFontCollection()) {
                var present = new HashSet<string>(installed.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
                string deng = Find(present, "等线", "等线", "DengXian");
                string simhei = Find(present, "黑体", "黑体", "SimHei");
                string yahei = Find(present, "微软雅黑", "微软雅黑", "Microsoft YaHei");
                var faces = new[] {
                    new Face("等线", deng, FontStyle.Regular, "等线", "DengXian"),
                    new Face("黑体", simhei, FontStyle.Regular, "黑体", "SimHei"),
                    new Face("微软雅黑 Bold", yahei, FontStyle.Bold, "微软雅黑", "Microsoft YaHei")
                };
                foreach (Face face in faces) {
                    using (var font = new Font(face.Installed, 24, face.Style, GraphicsUnit.Pixel)) {
                        bool alias = face.Aliases.Any(a => String.Equals(a, font.FontFamily.Name, StringComparison.OrdinalIgnoreCase));
                        if (!alias) throw new InvalidOperationException("字体发生静默回退：" + face.Label + " → " + font.FontFamily.Name);
                        if (face.Style == FontStyle.Bold && !font.Bold) throw new InvalidOperationException("字体未以粗体加载：" + face.Label);
                        Console.WriteLine("字体解析：" + face.Label + " → " + font.FontFamily.Name + "，FontStyle=" + font.Style);
                    }
                }
                return faces;
            }
        }

        static Font MakeFont(Face face, int px) {
            var font = new Font(face.Installed, px, face.Style, GraphicsUnit.Pixel);
            bool alias = face.Aliases.Any(a => String.Equals(a, font.FontFamily.Name, StringComparison.OrdinalIgnoreCase));
            if (!alias || (face.Style == FontStyle.Bold && !font.Bold)) {
                string got = font.FontFamily.Name + "/" + font.Style;
                font.Dispose();
                throw new InvalidOperationException("字体解析发生回退：" + face.Label + " → " + got);
            }
            return font;
        }

        // 只用资源组的顺序区分原创几何图案，空格编号为零。
        static readonly string[] Keys=GameData.Augments.Values.Select(a=>a.SmallIcon).Distinct().OrderBy(x=>x,StringComparer.Ordinal).ToArray();

        static Bitmap Tile(string key, int side, bool dim) {
            var tile = new Bitmap(side, side, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(tile)) {
                g.Clear(Color.FromArgb(25, 33, 52));
                var random = new Random(59*(1+Array.IndexOf(Keys,key)));
                using (var ink = new SolidBrush(dim ? Color.FromArgb(111, 123, 132) : Color.FromArgb(238, 232, 208))) {
                    for (int i = 0; i < 36; ++i) if (random.Next(2)==1) {
                        int x = i % 6, y = i / 6;
                        int x0 = x * side / 6, x1 = (x + 1) * side / 6;
                        int y0 = y * side / 6, y1 = (y + 1) * side / 6;
                        g.FillRectangle(ink, x0, y0, x1 - x0, y1 - y0);
                    }
                }
            }
            return tile;
        }

        static OwnedGrid BuildGrid() {
            return new OwnedGrid(delegate(string key) { return Tile(key, 60, false); });
        }

        // 228×159 已选栏：只画前五格，第一格是亮色已选图标，其余是暗色空槽。
        // 第六格保持纯色，避免干扰真实 OwnedGrid 的空白角判定。
        static Bitmap OwnedPanel(string chosenKey) {
            var panel = new Bitmap(228, 159, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(panel)) {
                g.Clear(Color.FromArgb(17, 23, 38));
                for (int i = 0; i < 5; ++i) {
                    using (Bitmap tile = Tile(i == 0 ? chosenKey : "", 60, i != 0))
                        g.DrawImageUnscaled(tile, 15 + 69 * (i % 3), 12 + 69 * (i / 3));
                }
            }
            return panel;
        }

        static void AddRounded(GraphicsPath path, Rectangle box, float radius) {
            float d = Math.Min(radius * 2, Math.Min(box.Width, box.Height));
            path.AddArc(box.Left, box.Top, d, d, 180, 90);
            path.AddArc(box.Right - d, box.Top, d, d, 270, 90);
            path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
            path.AddArc(box.Left, box.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
        }

        static void DrawButton(Graphics g, Rectangle box, double scale) {
            using (var shape = new GraphicsPath()) {
                AddRounded(shape, box, (float)Px(9, scale));
                using (var fill = new LinearGradientBrush(box, Color.FromArgb(63, 54, 43), Color.FromArgb(36, 31, 27), 90f))
                    g.FillPath(fill, shape);
                using (var edge = new Pen(Color.FromArgb(151, 119, 72), Math.Max(1f, 1.4f * (float)scale)))
                    g.DrawPath(edge, shape);
            }
            float cx = box.Left + box.Width * .5f - (float)Px(1, scale);
            float cy = box.Top + box.Height * .5f;
            float r = (float)Px(10, scale);
            using (var arc = new Pen(Color.FromArgb(236, 208, 155), Math.Max(1.3f, 2.2f * (float)scale))) {
                arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round;
                g.DrawArc(arc, cx - r, cy - r, r * 2, r * 2, -65f, 275f);
                double theta = 210.0 * Math.PI / 180.0;
                float px = cx + r * (float)Math.Cos(theta);
                float py = cy + r * (float)Math.Sin(theta);
                float tx = -(float)Math.Sin(theta), ty = (float)Math.Cos(theta);
                float a = (float)Px(6, scale);
                var tip = new PointF(px + tx * a * 1.2f, py + ty * a * 1.2f);
                var b1 = new PointF(px - ty * a * .8f, py + tx * a * .8f);
                var b2 = new PointF(px + ty * a * .8f, py - tx * a * .8f);
                using (var arrow = new SolidBrush(Color.FromArgb(240, 216, 168)))
                    g.FillPolygon(arrow, new[] { tip, b1, b2 });
            }
        }

        static void DrawText(Graphics g, Size size, Rectangle card, int i, Defect defect, double scale, Face[] faces, bool small) {
            string title = Titles[i];
            if (defect == Defect.DuplicateTitle && i == 1) title = Titles[0];
            if (defect == Defect.TwoTitles && i >= 2) title = null;
            if (defect == Defect.MissingCharacter && i == 1) title = title.Substring(0, title.Length - 1);
            if (defect == Defect.FirstTitleTypo && i == 0) title = "火上浇由";
            Rectangle titleBox = TitleBox(card, scale);
            if (title != null) {
                using (var font = MakeFont(faces[i % faces.Length], Math.Max(1, Px(small ? 16 : 22, scale))))
                using (var ink = new SolidBrush(Color.FromArgb(241, 209, 142)))
                using (var format = new StringFormat()) {
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;
                    format.FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap;
                    g.DrawString(title, font, ink, (RectangleF)titleBox, format);
                }
            }
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            if (defect == Defect.MissingBody && i == 1) return;
            Rectangle body = BodyBox(card, scale);
            using (var font = MakeFont(faces[(i + 1) % faces.Length], Math.Max(1, Px(20, scale))))
            using (var ink = new SolidBrush(Color.FromArgb(245, 237, 216)))
            using (var format = new StringFormat()) {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                format.FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap;
                float lineHeight = Px(44, scale);
                float top = body.Top + (body.Height - 2f * lineHeight) / 2f;
                for (int k = 0; k < 2; ++k)
                    g.DrawString(Lines[i][k], font, ink, new RectangleF(body.Left, top + k * lineHeight, body.Width, lineHeight), format);
            }
        }

        static Bitmap Draw(Size size, int n, Defect defect, Face[] faces, string chosenKey, bool clearType=false, bool small=false) {
            double scale = Scale(size);
            var image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            try {
                using (Graphics g = Graphics.FromImage(image)) {
                    var whole = new Rectangle(0, 0, size.Width, size.Height);
                    g.Clear(Color.FromArgb(9, 13, 24));
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    using (var bg = new LinearGradientBrush(whole, Color.FromArgb(8, 13, 23), Color.FromArgb(22, 29, 48), 90f))
                        g.FillRectangle(bg, whole);
                    using (var grain = new HatchBrush(HatchStyle.Percent10, Color.FromArgb(4, Color.White), Color.Transparent))
                        g.FillRectangle(grain, whole);
                    for (int i = 0; i < n; ++i) {
                        Rectangle card = Card(size, n, i);
                        g.SetClip(card);
                        using (var fill = new LinearGradientBrush(card, Color.FromArgb(16, 23, 49), Color.FromArgb(39, 50, 71), 27f))
                            g.FillRectangle(fill, card);
                        using (var grainCard = new HatchBrush(HatchStyle.Percent10, Color.FromArgb(7, Color.White), Color.Transparent))
                            g.FillRectangle(grainCard, card);
                        g.ResetClip();
                        using (var edge = new Pen(Color.FromArgb(95, 80, 58), Math.Max(1f, 1.1f * (float)scale))) {
                            edge.Alignment = PenAlignment.Inset;
                            g.DrawRectangle(edge, card);
                        }
                        if (clearType) g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                        if (small) g.TextRenderingHint=TextRenderingHint.AntiAlias;
                        DrawText(g, size, card, i, defect, scale, faces, small);
                        if (defect!=Defect.MissingButton || i!=1) DrawButton(g, ButtonBox(card, scale), scale);
                    }
                    Rectangle owned = Owned(size);
                    using (Bitmap slots = OwnedPanel(chosenKey)) g.DrawImage(slots, owned);
                }
                return image;
            } catch {
                image.Dispose();
                throw;
            }
        }

        static string SceneTag(Size size, int n) { return size.Width + "×" + size.Height + " " + n + "栏"; }

        static string DefectTag(Defect defect) {
            if (defect == Defect.MissingButton) return "缺按钮";
            if (defect == Defect.MissingBody) return "正文缺失";
            if (defect == Defect.DuplicateTitle) return "同名";
            if (defect == Defect.TwoTitles) return "只有两个标题";
            if (defect == Defect.MissingCharacter) return "漏一字";
            if (defect == Defect.FirstTitleTypo) return "首张标题错字";
            return "正常";
        }

        static string Names(Analysis.Observation obs) {
            if (obs == null) return "obs=null";
            if (obs.Panel == null) return "panel=null";
            return "phase=" + obs.Panel.Phase + " names=" + (obs.Panel.Names == null ? "null" : "[" + String.Join("/", obs.Panel.Names) + "]");
        }

        static void VerifyPositive(Size size, int n, Face[] faces, OwnedGrid grid, string json, string chosenKey) {
            string tag = SceneTag(size, n);
            using (Bitmap canvas = Draw(size, n, Defect.None, faces, chosenKey)) {
                var app = new Analysis(grid);
                long time = 0;
                for (int frame = 0; frame < 2; ++frame) {
                    string at = tag + " 第" + (frame + 1) + "帧";
                    var obs = app.Scan(json, tag, canvas);
                    Expect(obs != null, at + " Scan 返回空，" + Names(obs));
                    Expect(obs.Client == size, at + " 画布尺寸=" + obs.Client);
                    Expect(obs.Panel != null && obs.Panel.Phase == Phase.Cards, at + " 不是候选状态，" + Names(obs));
                    Expect(obs.Panel.Names != null && obs.Panel.Names.Length == n, at + " 未识别到完整" + n + "条候选，" + Names(obs));
                    Expect(obs.Panel.Names.SequenceEqual(Titles.Take(n)), at + " 卡名=" + String.Join("/", obs.Panel.Names) + "，应为" + String.Join("/", Titles.Take(n)));
                    Expect(obs.Panel.Anchors != null && obs.Panel.Anchors.Length == n, at + " 候选锚点=" + (obs.Panel.Anchors == null ? "null" : obs.Panel.Anchors.Length.ToString()));
                    Expect(obs.History != null, at + " 已选区未读为 Chosen，History=null");
                    Expect(obs.History.Names != null && obs.History.Names.Length == 1 && obs.History.Names[0] == ChosenName, at + " 已选名=" + (obs.History.Names == null ? "null" : "[" + String.Join("/", obs.History.Names) + "]") + "，应为 " + ChosenName);
                    Expect(obs.IconKeys != null && obs.IconKeys.Length == 1 && obs.IconKeys[0] == chosenKey, at + " 已选图标键数或内容不符：" + (obs.IconKeys == null ? "null" : obs.IconKeys.Length.ToString()));
                    Expect(obs.Count == 1, at + " 已选数量=" + obs.Count + "，应为 1");
                    Expect(obs.Owned == Owned(size), at + " 已选栏=" + Box(obs.Owned) + "，画上的=" + Box(Owned(size)));
                    Expect(obs.Buttons != null && obs.Buttons.Length == n, at + " 识别到的刷新键数量=" + (obs.Buttons == null ? "null" : obs.Buttons.Length.ToString()) + "，应为 " + n);
                    Placement placement;
                    Advice advice = app.Commit(obs, time += 100, 1f, out placement);
                    if (frame == 0) {
                        Expect(advice.Tips.Length == 0 && placement.Strips.Length == 0, at + " 首帧不应出建议，实际 tips=" + advice.Tips.Length + " strips=" + placement.Strips.Length);
                        continue;
                    }
                    Expect(advice.Tips.Length == n && placement.Strips.Length == n, at + " 连续两帧后应为" + n + "条完整建议，实际 tips=" + advice.Tips.Length + " strips=" + placement.Strips.Length);
                    for (int i = 0; i < n; ++i)
                        Expect(advice.Tips[i].Title == Titles[i], at + " 第" + i + "条建议标题=" + advice.Tips[i].Title + "，应为" + Titles[i]);
                }
            }
        }

        // 被判为误判的情况：任一步给出了建议，或把非完整画面当作候选给出一部分名单。
        static bool NegativeAccepted(Size size, int n, Defect defect, Face[] faces, OwnedGrid grid, string json, string chosenKey, out string evidence) {
            string tag = SceneTag(size, n) + " " + DefectTag(defect);
            evidence = "";
            bool accepted = false;
            using (Bitmap canvas = Draw(size, n, defect, faces, chosenKey)) {
                var app = new Analysis(grid);
                long time = 0;
                for (int frame = 0; frame < 2; ++frame) {
                    var obs = app.Scan(json, tag, canvas);
                    Placement placement;
                    Advice advice = app.Commit(obs, time += 100, 1f, out placement);
                    bool namesAccepted = obs != null && obs.Panel != null && obs.Panel.Phase == Phase.Cards &&
                        obs.Panel.Names != null && obs.Panel.Names.Length > 0;
                    if (namesAccepted || advice.Tips.Length > 0 || placement.Strips.Length > 0) {
                        accepted = true;
                        evidence += " 第" + (frame + 1) + "帧：" + Names(obs) + "，tips=" + advice.Tips.Length + " strips=" + placement.Strips.Length + "；";
                    }
                }
            }
            return accepted;
        }

        // 完整同框不能误撤。任一按钮消失时，即使上一张仍在处理，也须当场清掉建议。
        static void Busy(Size size, int n, Face[] faces, OwnedGrid grid, string json, string chosenKey) {
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(new Point(-24000,-23000),size) }) {
                Expect(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"测试必须离屏");
                owner.Show();
                long now=0;
                using (var host=new SessionHost(owner,null,()=>now,null,grid))
                using (var canvas=Draw(size,n,Defect.None,faces,chosenKey))
                using (var lost=Draw(size,n,Defect.MissingButton,faces,chosenKey)) {
                    Func<Bitmap,bool> submit=img=> { now+=80; return host.Submit(json,"rim",img,1,now,now); };
                    for (int i=0;i<2;i++) {
                        Expect(submit(canvas),"整窗未接收");
                        SessionChecks.Drain(host);
                        Expect(host.Visible==(i==1),"整窗双帧时序不符");
                    }
                    Expect(submit(canvas) && host.Visible,"原框未变却撤回");
                    Expect(!submit(lost) && !host.Visible,"按钮缺失后未立即撤回");
                    SessionChecks.Drain(host);
                    Expect(!host.Visible,"迟到的识别结果恢复了旧建议");
                }
                owner.Close();
            }
        }

        internal static Bitmap CadenceScene(Size size, int count, out OwnedGrid grid) {
            grid=BuildGrid();
            return Draw(size,count,Defect.None,ResolveFaces(),GameData.Augments[ChosenName].SmallIcon);
        }

        // 每个高度从新进程启动。只计自动采样开始到四条贴条可见，包含首次构建参考字形。
        internal static int FirstDisplay(int height, bool clearType, bool small) {
            if (small && height>1050) return 2;
            if (!new[]{720,768,900,1050,1080,1152,1200,1296,1440}.Contains(height)) return 2;
            var size=new Size(height*16/9,height);
            var json=SessionChecks.TimedSample(400,9);
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0, ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual, Bounds=new Rectangle(new Point(-24000,-23000),size) }) {
                Expect(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"窗口必须离屏");
                owner.Show();
                Expect(owner.ClientSize==size,"宿主尺寸变化");
                var grid=BuildGrid();
                using (var canvas=Draw(size,4,Defect.None,ResolveFaces(),GameData.Augments[ChosenName].SmallIcon,clearType,small))
                using (var host=new SessionHost(owner,references:grid))
                using (var sampler=new SessionSampler(host,token=>json,()=>(Bitmap)canvas.Clone(),()=>1f)) {
                    long start=host.Now;
                    sampler.Start();
                    while (!host.Visible && host.Now-start<4000) {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(1);
                    }
                    long elapsed=host.Now-start;
                    Expect(host.Visible && host.CompletedFrames>=2 && !owner.ContainsFocus &&
                        host.Current.Tips.Select(t=>t.Title).SequenceEqual(Titles),"首次展示未通过");
                    Console.WriteLine("初次四栏 高={0} 确认={1} 耗时={2}ms ClearType={3} 小字={4}",height,host.CompletedFrames,elapsed,clearType,small);
                }
            }
            return 0;
        }

        // Windows 可能限制离屏窗口的宽度。这里直接测试大画布，不能代替真实窗口的显示验证。
        internal static void LargeCanvas() {
            var grid=BuildGrid();
            var faces=ResolveFaces();
            var json=SessionChecks.TimedSample(400,9);
            string icon=GameData.Augments[ChosenName].SmallIcon;
            foreach (int height in new[]{1800,2160}) {
                var size=new Size(height*16/9,height);
                var app=new Analysis(grid);
                var sequence=new[]{Defect.FirstTitleTypo,Defect.None,Defect.None,Defect.FirstTitleTypo};
                for (int i=0;i<sequence.Length;i++)
                using (var image=Draw(size,4,sequence[i],faces,icon,true)) {
                    var observation=app.Scan(json,"large",image);
                    Placement placement;
                    var advice=app.Commit(observation,(i+1)*100,1f,out placement);
                    int expected=i==2 ? 4 : 0;
                    Expect(observation!=null && observation.Panel!=null,"大画布未返回观测");
                    var panel=observation.Panel;
                    if (sequence[i]==Defect.None)
                        Expect(panel.Phase==Phase.Cards && panel.Names.SequenceEqual(Titles),"大画布正常标题漏读");
                    else Expect(panel.Phase==Phase.Quiet && panel.Names.Length==0,"大画布错字未拒绝");
                    Expect(advice.Tips.Length==expected && placement.Strips.Length==expected &&
                        advice.Tips.Select(t=>t.Title).SequenceEqual(Titles.Take(expected)),"大画布建议数量或顺序错误");
                }
                Console.WriteLine("整幅内存画布 {0}×{1} 错字、正常、正常、错字依次显示 0、0、4、0 条",size.Width,size.Height);
            }
        }

        // 首张只错一个标题字。分别在后台仍忙和确认错字后换成正常整窗，检查整排建议与焦点。
        // 计时从自动采样开始，首帧就是错字图，不预先跑识别；20s 留给修复前的慢路径。
        internal static int ColdRecovery(int height,bool early=false) {
            bool small=height<=1050;
            if (!new[]{720,768,900,1050,1080,1152,1200,1296,1440}.Contains(height)) return 2;
            var size=new Size(height*16/9,height);
            var json=SessionChecks.TimedSample(400,9);
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0, ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual, Bounds=new Rectangle(new Point(-24000,-23000),size) }) {
                Expect(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"窗口必须离屏");
                owner.Show();
                Expect(owner.ClientSize==size,"宿主尺寸变化");
                var grid=BuildGrid();
                var faces=ResolveFaces();
                string chosenKey=GameData.Augments[ChosenName].SmallIcon;
                using (var wrong=Draw(size,4,Defect.FirstTitleTypo,faces,chosenKey,!small,small))
                using (var normal=Draw(size,4,Defect.None,faces,chosenKey,!small,small))
                using (var host=new SessionHost(owner,references:grid)) {
                    Bitmap frame=wrong;
                    using (var sampler=new SessionSampler(host,token=>json,()=>(Bitmap)frame.Clone(),()=>1f)) {
                        long start=host.Now;
                        sampler.Start();
                        while (host.Now-start<20000) {
                            Application.DoEvents();
                            Expect(!host.Visible,"首张错字已被展示为建议");
                            if (early ? host.Busy : host.CompletedFrames>0) break;
                            System.Threading.Thread.Sleep(1);
                        }
                        if (early) Expect(host.Busy && host.CompletedFrames==0,"没有在首次后台识别结束前切换");
                        else Expect(host.CompletedFrames>0,"20秒内未确认错字帧");
                        int confirmed=host.CompletedFrames;
                        frame=normal;
                        long switched=host.Now;
                        while (!host.Visible && host.Now-start<20000) {
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(1);
                        }
                        long shown=host.Now-switched;
                        string got=host.Current==null ? "" : String.Join("/",host.Current.Tips.Select(t=>t.Title));
                        Expect(host.Visible && host.CompletedFrames-confirmed>=2 && !owner.ContainsFocus && got==String.Join("/",Titles),
                            "冷恢复未通过：确认="+(host.CompletedFrames-confirmed)+" 焦点="+owner.ContainsFocus+" 建议="+got);
                        Console.WriteLine("冷恢复四栏 高={0} {1}={2}ms 替换后到展示耗时={3}ms 后续完成帧={4}",
                            height,early ? "识别中切换" : "错字帧确认",switched-start,shown,host.CompletedFrames-confirmed);
                    }
                }
            }
            return 0;
        }

        internal static void Run() {
            Console.WriteLine("=== 独立整窗字体场景检查（16.24 设计坐标按高度缩放，全自绘） ===");
            Face[] faces = ResolveFaces();
            if (!GameData.Augments.ContainsKey(ChosenName)) throw new InvalidOperationException("缺少自绘已选图标用的强化名：" + ChosenName);
            string chosenKey = GameData.Augments[ChosenName].SmallIcon;
            if (String.IsNullOrEmpty(chosenKey)) throw new InvalidOperationException("已选图标缺少 SmallIcon：" + ChosenName);
            OwnedGrid grid = BuildGrid();
            string json = AnalysisChecks.Sample("芮尔");
            int hit = 0, missed = 0, falseAccept = 0, rejected = 0, broken = 0;
            int positiveTotal = Sizes.Length * ColumnCounts.Length;
            var defects = new[] { Defect.MissingBody, Defect.DuplicateTitle, Defect.TwoTitles, Defect.MissingCharacter, Defect.MissingButton };
            int negativeTotal = positiveTotal * defects.Length;
            foreach (Size size in Sizes) foreach (int n in ColumnCounts) {
                string tag = SceneTag(size, n);
                try {
                    VerifyPositive(size, n, faces, grid, json, chosenKey);
                    Busy(size,n,faces,grid,json,chosenKey);
                    hit++;
                    Console.WriteLine("正例命中 " + tag + "：两帧均完整读出 " + n + " 个字体场景卡名、1 个已选图标与 " + n + " 个自绘按钮，第二帧给出 " + n + " 条建议");
                } catch (MissException ex) {
                    missed++;
                    Console.WriteLine("正例漏读 " + tag + "：" + ex.Message);
                } catch (Exception ex) {
                    broken++;
                    Console.WriteLine("运行异常 正例 " + tag + "：" + ex.GetType().Name + ": " + ex.Message);
                }
            }
            foreach (Size size in Sizes) foreach (int n in ColumnCounts) foreach (Defect defect in defects) {
                string tag = SceneTag(size, n) + " " + DefectTag(defect);
                try {
                    string evidence;
                    if (NegativeAccepted(size, n, defect, faces, grid, json, chosenKey, out evidence)) {
                        falseAccept++;
                        Console.WriteLine("反例误判 " + tag + "：" + evidence);
                    } else {
                        rejected++;
                        Console.WriteLine("反例拦截 " + tag);
                    }
                } catch (Exception ex) {
                    broken++;
                    Console.WriteLine("运行异常 反例 " + tag + "：" + ex.GetType().Name + ": " + ex.Message);
                }
            }
            Console.WriteLine("字体场景检查：正例命中=" + hit + "/" + positiveTotal + " 正例漏读=" + missed + " 反例误判=" + falseAccept + "/" + negativeTotal + " 反例拦截=" + rejected + " 运行异常=" + broken);
            if (missed > 0 || falseAccept > 0 || broken > 0)
                throw new InvalidOperationException("字体场景检查未通过：命中=" + hit + " 漏读=" + missed + " 误判=" + falseAccept + " 拦截=" + rejected + " 异常=" + broken);
        }
    }
}
