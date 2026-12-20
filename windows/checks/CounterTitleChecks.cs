using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    // 八种「选择[一个]强化/海克斯[符文]」标题下，刷新次数完整图必须读对；
    // 遮住数字 3 的中横带后不再采用该处读数。
    internal static class CounterTitleChecks {
        const string Names="火上浇油|循环往复|坦克引擎";
        static readonly string[] Titles={
            "选择强化","选择一个强化","选择海克斯","选择一个海克斯",
            "选择强化符文","选择一个强化符文","选择海克斯符文","选择一个海克斯符文"
        };

        static void Check(bool ok,string message) {
            if (!ok) throw new InvalidOperationException("计数器标题："+message);
        }

        static Bitmap Draw(string title,int px,bool dark,bool shared,int num) {
            string buttons=shared ? "可刷新|已刷新|不可刷新" : "刷新"+num+"次|刷新1次|刷新0次";
            return OfflinePanel.Draw(px*30,px*12,px,dark,title,Names,buttons,shared ? "剩余刷新"+num+"次" : "");
        }

        static Bitmap Variant(Bitmap image,int q,bool dark) {
            if (q>1) return new Bitmap(image,image.Width*(q-1)/q,image.Height*(q-1)/q);
            var copy=(Bitmap)image.Clone();
            if (q<=0) {
                var dot=q==0 ? Point.Empty : q==-1 ? new Point(2,2) : new Point(1,image.Height*7/12);
                copy.SetPixel(dot.X,dot.Y,dark ? Color.White : Color.Black);
            }
            return copy;
        }

        static void Pair(RegionReader reader,string title,int px,int q,bool dark,bool shared) {
            int count;
            string tag=title+"/"+px+"/"+q+"/"+dark+"/"+shared;
            using (var original=Draw(title,px,dark,shared,3))
            using (var other=Draw(title,px,dark,shared,8)) {
                using (var full=Variant(original,q,dark)) {
                    var f=reader.Read(full,out count);
                    Check(f.Phase==Phase.Cards && count==-1 && String.Join("|",f.Names)==Names,tag+" 完整图缺候选");
                    Check(f.CanReroll!=null && f.CanReroll.SequenceEqual(new[]{true,!shared,false}),tag+" 按钮错位");
                    Check(shared ? f.Remaining==3 && f.SlotRemaining==null && f.Golden==null :
                        f.Remaining==-1 && f.SlotRemaining!=null && f.SlotRemaining.SequenceEqual(new[]{3,1,0}) &&
                        f.Golden!=null && f.Golden.SequenceEqual(new bool[3]),tag+" 完整图余额不符");
                }
                DigitInkChecks.Cover(original,other,px,dark,shared,4);
                using (var covered=Variant(original,q,dark)) {
                    var f=reader.Read(covered,out count);
                    Check(count==-1 && (f.Phase==Phase.Quiet || (f.Phase==Phase.Cards &&
                        String.Join("|",f.Names)==Names)),tag+" 遮挡后卡名错误");
                    bool missing=f.Remaining==-1 && f.SlotRemaining==null && f.Golden==null && f.CanReroll==null;
                    bool partial=!shared && f.Remaining==-1 && f.SlotRemaining!=null &&
                        f.SlotRemaining.SequenceEqual(new[]{-1,1,0}) && f.Golden!=null && f.Golden.SequenceEqual(new bool[3]) &&
                        f.CanReroll!=null && f.CanReroll.SequenceEqual(new[]{false,true,false});
                    Check(missing || partial,tag+" 遮挡后仍返回未经确认的次数");
                }
            }
        }

        internal static void Run() {
            var reader=new RegionReader();
            foreach (bool dark in new[]{false,true}) foreach (bool shared in new[]{false,true}) {
                foreach (string title in Titles) Pair(reader,title,24,1,dark,shared);
                foreach (int q in new[]{0,-1,-2}) Pair(reader,Titles[0],14,q,dark,shared);
                foreach (int q in new[]{2,3,4,5,6,8}) Pair(reader,Titles[0],q==5 ? 18 : q==2 ? 32 : 24,q,dark,shared);
            }
            Console.WriteLine("刷新数字核对：8 种标题 32 组，留白单点 12 组，缩放 24 组，完整与遮挡成对检查");
        }
    }
}
