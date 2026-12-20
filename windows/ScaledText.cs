using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace HexAssistant {
    public sealed partial class RegionReader {
        // 自绘的居中选卡面板。只复核完整单词，不把 OCR 错字改成近似词。
        static readonly Lazy<string[]> ButtonWords = new Lazy<string[]>(() => Vocabulary().Where(s => s.StartsWith("刷新") ||
            s.StartsWith("金色刷新") || s.StartsWith("剩余刷新") || s=="不可刷新" || s=="可刷新" || s=="已刷新").Distinct().ToArray());

        internal static void CopyPixels(Bitmap image, Rectangle area, int[] pixels) {
            var data=image.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                for (int y=0;y<area.Height;y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),pixels,y*area.Width,area.Width);
            } finally { image.UnlockBits(data); }
        }

        // 只允许裁切重绘产生的单通道取整差。缺少笔画、偏移一格或多余字符都不能匹配。
        static bool SameInk(int[] a,int[] b) {
            for (int i=0;i<a.Length;i++) {
                if (a[i]==b[i]) continue;
                for (int shift=0;shift<32;shift+=8)
                    if (Math.Abs(((a[i]>>shift)&255)-((b[i]>>shift)&255))>1) return false;
            }
            return true;
        }

        static string ReadScaledWord(Bitmap image, Rectangle box, Bitmap sheet, Graphics writer,
            Font font, StringFormat format, Color paper, Brush brush, float x, float y, IEnumerable<string> words) {
            var area=Rectangle.Inflate(box,box.Height/2+2,3);
            area.Intersect(new Rectangle(Point.Empty,image.Size));
            int[] sample=new int[area.Width*area.Height], trial=new int[sample.Length];
            CopyPixels(image,area,sample);
            var tileArea=new Rectangle(Point.Empty,area.Size);
            var source=Rectangle.FromLTRB(area.Left*sheet.Width/image.Width,area.Top*sheet.Height/image.Height,
                area.Right*sheet.Width/image.Width+1,area.Bottom*sheet.Height/image.Height+1);
            source.Inflate(4,4);
            string result=null;
            using (var tile=new Bitmap(area.Width,area.Height))
            using (var background=new SolidBrush(paper))
            using (var g=Graphics.FromImage(tile)) {
                foreach (var word in words) {
                    var width=writer.MeasureString(word,font).Width*image.Width/sheet.Width;
                    if (Math.Abs(width-box.Width)>box.Height*1.25f+2) continue;
                    writer.FillRectangle(background,source);
                    writer.DrawString(word,font,brush,x,y-font.Size*.65f,format);
                    // 先按整张原图的比例换算采样位置，再裁切。单独缩放一个词会改变边缘落点。
                    g.DrawImage(sheet,-area.X,-area.Y,image.Width,image.Height);
                    CopyPixels(tile,tileArea,trial);
                    if (!SameInk(sample,trial)) continue;
                    if (result!=null) return null;
                    result=word;
                }
            }
            return result;
        }

        // 缩小时目标尺寸向下取整，反推时同一宽高可能对应两种原尺寸。
        static IEnumerable<Size> OriginalSizes(Size size) {
            foreach (int q in new[]{6,4,5,3,8,2}) {
                int p=q-1;
                int left=(size.Width*q+p-1)/p, top=(size.Height*q+p-1)/p;
                for (int w=left;w*p/q==size.Width;w++)
                for (int h=top;h*p/q==size.Height;h++)
                    yield return new Size(w,h);
            }
        }

        static IEnumerable<string> ExpectedCounter(Frame frame,int slot) {
            if (slot<0) {
                foreach (string prefix in new[]{"剩余刷新","刷新次数"})
                foreach (string mark in new[]{"",":","："}) {
                    string label=prefix+mark+frame.Remaining;
                    yield return label;
                    yield return label+"次";
                }
            } else if (frame.SlotRemaining!=null) {
                yield return (frame.Golden[slot]?"金色":"")+"刷新"+frame.SlotRemaining[slot]+"次";
            } else if (frame.CanReroll[slot]) yield return "可刷新";
            else { yield return "已刷新"; yield return "不可刷新"; }
        }

        // 只在标题完整匹配某个缩放模板时否决次数。其他排版仍由原识别流程判断。
        static bool ScaledCounters(Bitmap image,Color paper,Rectangle[] boxes,Frame frame) {
            if (image.Width>40*MaxTitleFont || image.Height>12*MaxTitleFont) return true;
            int n=frame.Names.Length, rows=boxes[0].Top+boxes[0].Bottom>image.Height*.29 ? 3 : 4;
            var brush=paper.GetBrightness()<.5 ? Brushes.White : Brushes.Black;
            using (var format=new StringFormat { Alignment=StringAlignment.Center })
            foreach (var size in OriginalSizes(image.Size)) {
                int w=size.Width, h=size.Height;
                if (w>40*MaxTitleFont || h>12*MaxTitleFont) continue;
                int height=(int)Math.Round(boxes[0].Height*(double)h/image.Height);
                using (var sheet=new Bitmap(w,h))
                using (var writer=Graphics.FromImage(sheet)) {
                    writer.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    for (int px=Math.Max(10,height-3);px<=Math.Min(MaxTitleFont,height+4);px++)
                    using (var font=new Font("Microsoft YaHei",px,GraphicsUnit.Pixel)) {
                        if (ReadScaledWord(image,boxes[0],sheet,writer,font,format,paper,brush,
                            w*.5f,h*.5f/rows,ChoiceTitles)==null) continue;
                        int buttons=frame.CanReroll==null ? 0 : n;
                        if (boxes.Length!=1+n+buttons+(frame.Remaining>=0?1:0)) return false;
                        for (int i=0;i<buttons;i++) {
                            if (frame.SlotRemaining!=null && frame.SlotRemaining[i]<0) continue;
                            if (ReadScaledWord(image,boxes[n+1+i],sheet,writer,font,format,paper,brush,
                                w*(i+.5f)/n,h*2.5f/rows,ExpectedCounter(frame,i))==null) return false;
                        }
                        return frame.Remaining<0 || ReadScaledWord(image,boxes.Last(),sheet,writer,font,format,paper,brush,
                            w*.5f,h*(rows-.5f)/rows,ExpectedCounter(frame,-1))!=null;
                    }
                }
            }
            return true;
        }

        static List<Label> ScaledLabels(Bitmap image) {
            if (image.Width>900 || image.Height>360) return null;
            var boxes=Phrases(Ink(image)).Take(11).ToArray();
            if (boxes.Length<4 || boxes.Length>10 || boxes[0].Height<7 || boxes[0].Height>20) return null;
            int rows=boxes[0].Top+boxes[0].Bottom > image.Height*.29 ? 3 : 4;
            var bands=boxes.Select(b=>(b.Top+b.Bottom)*rows/(image.Height*2)).ToArray();
            int columns=bands.Count(b=>b==1);
            if (bands.Count(b=>b==0)!=1 || columns<3 || columns>4 || bands.Count(b=>b==3)>1) return null;
            int buttons=bands.Count(b=>b==2);
            if (buttons!=0 && buttons!=columns) return null;
            var paper=image.GetPixel(0,0);
            var brush=paper.GetBrightness()<.5 ? Brushes.White : Brushes.Black;
            // 常见等比缩小。先用标题确认原尺寸和字号，再在同一坐标系验证全部名称和按钮。
            using (var format=new StringFormat { Alignment=StringAlignment.Center })
            foreach (var size in OriginalSizes(image.Size)) {
                int w=size.Width, h=size.Height;
                int height=(int)Math.Round(boxes[0].Height*(double)h/image.Height);
                using (var sheet=new Bitmap(w,h))
                using (var writer=Graphics.FromImage(sheet)) {
                    writer.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    for (int px=Math.Max(10,height-3);px<=Math.Min(MaxTitleFont,height+4);px++)
                    using (var font=new Font("Microsoft YaHei",px,GraphicsUnit.Pixel)) {
                        var labels=new List<Label>();
                        for (int i=0;i<boxes.Length;i++) {
                            int row=bands[i];
                            float x=row==0 || row==3 ? w*.5f : w*((i-1)%columns+.5f)/columns;
                            float y=h*(row+.5f)/rows;
                            IEnumerable<string> words=row==0 ? ChoiceTitles :
                                row==1 ? (IEnumerable<string>)GameData.Augments.Keys : ButtonWords.Value;
                            string word=ReadScaledWord(image,boxes[i],sheet,writer,font,format,paper,brush,x,y,words);
                            if (word==null) break;
                            labels.Add(new Label{Text=word,Box=boxes[i]});
                        }
                        if (labels.Count==boxes.Length) return labels;
                    }
                }
            }
            return null;
        }
    }
}