using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 内存中的已选小图标对照。调用方提供对应版本的完整参考集和明确空槽样式。
    // 仓库只用自绘测试图案，未提供游戏图标。不能将空白、漏读或未匹配的图标记作空槽。
    internal sealed class OwnedGrid {
        sealed class Symbol {
            internal string Name, Key;
            internal double[] Samples;
        }
        readonly List<Symbol> symbols = new List<Symbol>();
        const int Side = 12;

        internal OwnedGrid(Func<string,Bitmap> reference) {
            Add(reference, "", "");
            foreach (var group in GameData.Augments.Values.GroupBy(a => a.SmallIcon)) {
                if (String.IsNullOrEmpty(group.Key)) throw new ArgumentException("缺少小图标来源");
                // 同图多名仍加入比对，防止它被当成另一个相似图标。
                Add(reference,group.Key,group.Count()==1 ? group.First().Name : null);
            }
        }

        void Add(Func<string,Bitmap> reference, string key, string name) {
            using (var image = reference(key)) {
                if (image == null || image.Width != image.Height || image.Width < 24)
                    throw new ArgumentException("缺少完整参考图");
                var pixels = Read(image,new Rectangle(Point.Empty,image.Size));
                if (pixels==null) throw new ArgumentException("参考图没有可辨识内容");
                symbols.Add(new Symbol { Name = name, Key = key, Samples = pixels });
            }
        }

        // 比较相对亮度，允许同一图案在亮暗两种状态下出现。
        static double[] Read(Bitmap image, RectangleF cell) {
            double[] values = new double[Side*Side];
            for (int j=0; j<Side; j++) for (int i=0; i<Side; i++) {
                double total=0;
                // 采样点收在小格中部，减小缩图时相邻图案的插值污染。
                for (int x=3; x<=5; x+=2) for (int y=3; y<=5; y+=2) {
                    Color c=image.GetPixel((int)(cell.Left+(8*i+x)*cell.Width/(8*Side)),(int)(cell.Top+(8*j+y)*cell.Height/(8*Side)));
                    if (c.A != 255) return null;
                    total += .299*c.R + .587*c.G + .114*c.B;
                }
                values[j*Side+i] = total/4;
            }
            double mean=values.Average();
            double norm=Math.Sqrt(values.Sum(v => (v-mean)*(v-mean)));
            if (norm < Side*12) return null;
            for (int i=0;i<values.Length;i++) values[i]=(values[i]-mean)/norm;
            return values;
        }

        Symbol Match(double[] values) {
            if (values==null) return null;
            double best=-1, next=-1;
            Symbol match=null;
            foreach (var icon in symbols) {
                double score=0;
                for (int j=0;j<values.Length;++j) score+=values[j]*icon.Samples[j];
                if (score>best) { next=best; best=score; match=icon; }
                else if (score>next) next=score;
            }
            return best >= .985 && best-next >= .05 ? match : null;
        }

        internal static bool Possible(Rectangle box) {
            return box.Width>=114 && box.Width<=684 && Math.Abs(box.Height-box.Width*159.0/228)<=2;
        }

        // 228×159 面板、60×60 图标、9 像素间隔来自 KIWI。五格起点和空槽外观仍为实验假设。
        internal Frame Decode(Bitmap panel, Frame text = null) {
            if (text != null && (text.Phase != Phase.Chosen || text.Names == null || text.Names.Length > 5)) return null;
            if (panel==null || !Possible(new Rectangle(Point.Empty,panel.Size))) return null;
            var names = new List<string>();
            bool ended = false;
            // 分别按面板宽高映射采样点，避免起点和宽度各自取整导致末格偏移。
            float sx=panel.Width/228f, sy=panel.Height/159f;
            for (int i=0; i<5; ++i) {
                var cell=new RectangleF((15+69*(i%3))*sx,(12+69*(i/3))*sy,60*sx,60*sy);
                var symbol=Match(Read(panel,cell));
                if (symbol==null) return null;
                string name=symbol.Name;
                // 图标只确定资源组。第二证据必须来自这一帧的完整已选区域，逐格一致。
                if (text!=null) {
                    if (i>=text.Names.Length) {
                        if (symbol.Key!="") return null;
                    } else {
                        name=text.Names[i];
                        AugInfo info;
                        if (String.IsNullOrEmpty(name) || !GameData.Augments.TryGetValue(name,out info) ||
                            info.SmallIcon!=symbol.Key) return null;
                    }
                }
                if (name==null || names.Contains(name)) return null;
                if (name.Length==0) ended=true;
                else if (ended) return null;
                else names.Add(name);
            }
            return new Frame { Phase=Phase.Chosen, Names=names.ToArray() };
        }
    }
}
