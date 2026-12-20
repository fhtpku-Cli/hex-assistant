using System;
using System.Drawing;
using System.Linq;
using System.Drawing.Drawing2D;

namespace HexAssistant {
    internal static class ToneSequenceChecks {
        static void Check(bool ok, string name) {
            if (!ok) throw new Exception("分栏颜色：" + name);
        }

        internal static void Paint(Bitmap image, int n, int index, RerollTone tone, double scale) {
            Func<int,int> px = x => (int)Math.Round(x*scale);
            int x0 = image.Width/2 + px((2*index-n+1)*198-182) + px(147);
            int y0 = image.Height/10 + px(611);
            bool warm = tone==RerollTone.Warm;
            var box = new Rectangle(x0,y0,px(78),px(48));
            using (var g = Graphics.FromImage(image))
            using (var brush = new LinearGradientBrush(box,
                warm ? Color.FromArgb(148,112,103) : Color.FromArgb(106,112,114),
                warm ? Color.FromArgb(108,82,63) : Color.FromArgb(78,85,86),90f)) {
                if (tone==RerollTone.Unknown) g.FillRectangle(Brushes.White,box);
                else g.FillRectangle(brush,box);
                g.DrawArc(Pens.White,x0+px(31),y0+px(16),px(16),px(16),0,255);
            }
        }

        internal static void Edges() {
            var app = new Analysis();
            string json = AnalysisChecks.Sample("芮尔");
            int rows=0, faults=0;
            foreach (int h in new[]{720,1080,1440,2160}) foreach (int n in new[]{3,4})
            foreach (var tone in new[]{RerollTone.Unknown,RerollTone.Warm,RerollTone.Cool})
            using (var image=SeparateChecks.Draw(h*16/9,h,n,h/1080.0,"")) {
                if (tone!=RerollTone.Unknown) for (int i=0;i<n;i++) Paint(image,n,i,tone,h/1080.0);
                var input=app.Scan(json,"分栏",image);
                string label=h+"p/"+n+"栏/"+tone;
                Check(input!=null && input.Buttons!=null && input.Buttons.Length==n &&
                    !PanelPresence.Missing(image,input.Buttons,true),label+" 完整按钮丢失");
                rows++;
                foreach (var r in input.Buttons) {
                    var area=Rectangle.Inflate(r,4,4);
                    using (var original=image.Clone(area,image.PixelFormat))
                    for (int fault=0;fault<4;fault++) {
                        using (var g=Graphics.FromImage(image)) {
                            if (fault==0) g.FillRectangle(Brushes.SlateGray,r.X+r.Width/3,r.Y,r.Width/3,5);
                            if (fault==1) g.FillRectangle(Brushes.SlateGray,r.X,r.Y+r.Height/3,5,r.Height/3);
                            if (fault==2) g.FillRectangle(Brushes.White,r.X,r.Y-3,r.Width,1);
                            if (fault==3) g.FillRectangle(Brushes.SlateGray,r.X+r.Width/3,r.Bottom-4,r.Width/3,4);
                        }
                        Check(PanelPresence.Missing(image,input.Buttons,true),label+" 未撤回 "+r+"/"+fault);
                        using (var g=Graphics.FromImage(image)) g.DrawImageUnscaled(original,area.Location);
                        Check(!PanelPresence.Missing(image,input.Buttons,true),label+" 还原后误撤");
                        faults++;
                    }
                }
            }
            Console.WriteLine("独立按钮逐栏检查：正常 {0}，边框破损及还原 {1}",rows,faults);
        }

        internal static void Run() {
            var json = AnalysisChecks.Sample("芮尔");
            int rows=0, frames=0;
            foreach (int n in new[]{3,4}) foreach (int height in new[]{720,1080,1440,2160}) {
                int width=height*16/9;
                double scale=height/1080.0;
                var app = new Analysis();
                Snapshot observed=null;
                app.CardsConfirmed += s=>{observed=s;};
                var tones=Enumerable.Range(0,n).Select(i=>i%2==0 ? RerollTone.Warm : RerollTone.Cool).ToArray();
                using (var image=SeparateChecks.Draw(width,height,n,scale,"")) {
                    for (int i=0;i<n;i++) Paint(image,n,i,tones[i],scale);
                    var input=app.Scan(json,"色差",image);
                    Check(input!=null && input.Panel.Phase==Phase.Cards && input.Panel.ButtonTones!=null &&
                        tones.SequenceEqual(input.Panel.ButtonTones), height+"p / "+n+" 栏定位");
                    Check(!PanelPresence.Missing(image,input.Buttons,true),"弱边误撤");
                    rows++;
                    // 只留一条暗框、过低对比度、半条上边和两个不相邻上沿，均不能补出真按钮。
                    var button=input.Buttons[1];
                    for (int fault=0;fault<4;fault++) using (var broken=(Bitmap)image.Clone()) {
                        using (var g=Graphics.FromImage(broken)) {
                            if (fault==0) {
                                g.FillRectangle(Brushes.SlateGray,button);
                                g.DrawRectangle(Pens.Black,button.X,button.Y,button.Width-1,button.Height-1);
                            } else if (fault==1) {
                                using (var weak=new LinearGradientBrush(button,Color.FromArgb(109,125,138),Color.FromArgb(107,121,132),90f))
                                    g.FillRectangle(weak,button);
                            } else if (fault==2) g.FillRectangle(Brushes.SlateGray,button.X,button.Y,button.Width/2,6);
                            else g.FillRectangle(Brushes.White,button.X,button.Y-3,button.Width,1);
                        }
                        Check(PanelPresence.Missing(broken,input.Buttons,true),height+"p 按钮异常未立即撤回 "+fault);
                        var bad=app.Scan(json,"色差",broken);
                        Check(bad==null || bad.Panel.Phase!=Phase.Cards,height+"p 误认边缘 "+fault);
                    }
                    if (height!=1080) continue;
                    string first=null;
                    var changes=new[]{RerollTone.Cool,RerollTone.Cool,RerollTone.Unknown,RerollTone.Warm,
                        RerollTone.Warm,RerollTone.Cool,RerollTone.Warm,RerollTone.Warm,RerollTone.Warm};
                    long now=0;
                    for (int k=0;k<changes.Length;k++) {
                        Paint(image,n,1,changes[k],scale);
                        input=app.Scan(json,"色差",image);
                        Check(input!=null && input.Panel.Phase==Phase.Cards,"同框丢卡 "+k);
                        now+=k==7 ? 751 : 110;
                        observed=null;
                        Placement layout;
                        var result=app.Commit(input,now,1,out layout);
                        frames++;
                        if (k==0) { Check(observed==null && result.Tips.Length==0,"单帧"); continue; }
                        Check(observed!=null && result.Tips.Length==n && String.IsNullOrEmpty(result.Refresh),"悬停误撤或生成刷新提示 "+k);
                        var f=observed.Current;
                        Check(f.CanReroll==null && f.Golden==null && f.Remaining==-1 && f.SlotRemaining==null,"颜色冒充次数或升阶");
                        string choice=String.Join("|",result.Tips.Where(t=>t.Highlight).Select(t=>t.Title));
                        if (first==null) first=choice;
                        Check(first.Length>0 && first==choice,"颜色改变推荐");
                        if (k==7) { Check(f.ButtonTones==null,"跨时拼接"); continue; }
                        tones[1]=changes[k]==changes[k-1] ? changes[k] : RerollTone.Unknown;
                        Check(f.ButtonTones!=null && tones.SequenceEqual(f.ButtonTones),"颜色串栏 "+k);
                        f.ButtonTones[0]=RerollTone.Unknown; // 返回值不能修改下一帧的比较依据。
                    }
                }
            }
            Console.WriteLine("独立按钮整窗 {0} 组，连续 {1} 帧，颜色分栏与决策隔离通过",rows,frames);
        }
    }
}
