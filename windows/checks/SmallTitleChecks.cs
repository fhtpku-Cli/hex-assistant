using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    // 9 到 14px 的小字白标题：以整词读出为准，歧义允许静默。
    internal static class SmallTitleChecks {
        static Bitmap Image(string name,int px,FontFamily family,TextRenderingHint hint,int height) {
            Func<int,int> u=d=>(int)Math.Round(d*height/1200.0);
            var card=new Bitmap(u(364),u(586));
            using(var g=Graphics.FromImage(card))
            using(var title=new Font(family,px,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var detail=new Font(family,u(20),FontStyle.Regular,GraphicsUnit.Pixel))
            using(var fill=new LinearGradientBrush(new Rectangle(Point.Empty,card.Size),Color.FromArgb(16,23,49),Color.FromArgb(39,50,71),28f))
            using(var fmt=new StringFormat { Alignment=StringAlignment.Center }) {
                g.FillRectangle(fill,0,0,card.Width,card.Height);
                g.TextRenderingHint=hint;
                g.DrawString(name,title,Brushes.White,u(182),u(262),fmt);
                g.DrawString("连续命中时生效",detail,Brushes.Ivory,u(182),u(386),fmt);
            }
            return card;
        }

        internal static void Run() {
            var reader=new RegionReader();
            string[] positive={"罪恶快感","罪恶快感！","火上浇油"};
            string[] negative={"火上浇油！","罪恶快感？","罪恶块感","罪恶快敢","火上浇由"};
            foreach (var hint in new[]{TextRenderingHint.SingleBitPerPixelGridFit,TextRenderingHint.AntiAlias}) {
                int hits=0, missed=0, rejected=0;
                foreach (string font in new[]{"Microsoft YaHei","SimHei","DengXian"})
                using (var family=new FontFamily(font))
                for (int px=9;px<=14;px++) foreach (string word in positive.Concat(negative)) {
                    using (var img=Image(word,px,family,hint,px*75)) {
                        var seen=reader.ReadSeparate(img,new[]{new Rectangle(Point.Empty,img.Size)}).Names.SingleOrDefault();
                        bool valid=positive.Contains(word);
                        if (seen!=null && (!valid || seen!=word))
                            throw new Exception("小字误读 "+hint+" "+font+" "+px+"px "+word+" → "+seen);
                        if (!valid) rejected++;
                        else if (seen==word) hits++;
                        else {
                            // 在黑体两种渲染和三种字体的单色模式，两个名称均有完整、独立的字形。
                            if (font=="SimHei" || hint==TextRenderingHint.SingleBitPerPixelGridFit)
                                throw new Exception("小字漏读 "+hint+" "+font+" "+px+"px "+word);
                            missed++;
                        }
                    }
                }
                Console.WriteLine("小字 {0} 读对={1} 静默={2} 拒绝={3}",hint,hits,missed,rejected);
                if (hits+missed!=54 || rejected!=90) throw new Exception("小字样本数异常");
            }
        }
    }
}
