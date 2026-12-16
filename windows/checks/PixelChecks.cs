using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class PixelChecks {
        static int total;
        static void Check(bool ok,string tag) {
            if (!ok) throw new InvalidOperationException("pixel test: "+tag);
            total++;
        }
        public static int Run(){
            total=0;
            Scene[] seq = Simulator.Scenes();
            var reader=new TitleReader();
            Check(reader.Available,"Windows zh-Hans-CN OCR required");
            using(var frame=Simulator.Draw(seq[0],new Size(1440,810),1f)){
                Frame a=Detector.Detect(frame,reader);
                Check(a.Phase==Phase.Cards && a.Anchors.Length==3,"initial");
                using(var moved=new Bitmap(1680,990)){
                    using(var g=Graphics.FromImage(moved)) g.DrawImageUnscaled(frame,59,73);
                    var b=Detector.Detect(moved,reader);
                    Check(a.Names.SequenceEqual(b.Names),"translation");
                    for(int j=0;j<3;j++){
                        var r=a.Anchors[j]; r.Offset(59,73);
                        Check(r==b.Anchors[j],"anchor drift");
                    }
                }
                Rectangle mid=a.Anchors[1];
                using(var masked=(Bitmap)frame.Clone()){
                    using(var g=Graphics.FromImage(masked)) g.FillRectangle(Brushes.Black,mid.Left+mid.Width/3,mid.Top+mid.Height*84/100,mid.Width/2,mid.Height/10);
                    var b=Detector.Detect(masked,reader);
                    Check(b.Remaining<0,"occluded counter");
                    var e=new Evidence();e.Step(b,seq[0].Player);
                    Check(!e.Step(b,seq[0].Player).Ready,"do not guess refresh");
                }
                using(var g=Graphics.FromImage(frame)) g.FillRectangle(Brushes.Black,mid.Left+mid.Width/20,mid.Top+mid.Height*48/100,mid.Width*9/10,mid.Height/4);
                Check(Detector.Detect(frame,reader).Phase==Phase.Quiet,"erased title");
                using(var g=Graphics.FromImage(frame)) g.FillRectangle(Brushes.Black,mid);
                Check(Detector.Detect(frame,reader).Phase==Phase.Quiet,"partial board");
            }
            using(var shop=Simulator.Draw(seq[7],new Size(1440,810),1f)){
                var f=Detector.Detect(shop,reader);
                Check(f.Phase==Phase.Shop,"positive grid");
                Rectangle inner=f.Anchors[0]; inner.Inflate(-25,-25);
                using(var g=Graphics.FromImage(shop))g.FillRectangle(Brushes.Black,inner);
                Check(Detector.Detect(shop,reader).Phase==Phase.Quiet,"empty grid");
            }
            using(var blank=new Bitmap(1280,720))Check(Detector.Detect(blank,reader).Phase==Phase.Quiet,"blank");
            return total;
        }
    }
}
