using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

namespace HexAssistant {
    internal static class DigitInkChecks {
        const string Names="火上浇油|循环往复|坦克引擎";

        static void Check(bool ok,string message) {
            if (!ok) throw new InvalidOperationException("次数笔画："+message);
        }

        static Bitmap Draw(int px,bool dark,bool shared,int num,string prefix="剩余刷新",string suffix="次") {
            string buttons=shared ? (num==0 ? "已刷新" : "可刷新")+"|已刷新|不可刷新" : "刷新"+num+"次|刷新1次|刷新0次";
            return OfflinePanel.Draw(px*30,px*12,px,dark,"选择强化",Names,buttons,shared ? prefix+num+suffix : "");
        }

        // 用同一位置的另一数字找到字框，分左、中、右和上、中、下六种遮挡。
        internal static void Cover(Bitmap b,Bitmap other,int px,bool dark,bool shared,int cut) {
            int cx=shared ? b.Width/2 : px*5,cy=shared ? px*10 : px*7;
            int left=b.Width,top=b.Height,right=0,bottom=0;
            for (int x=cx-px;x<cx+2*px;x++) for (int y=cy-px;y<cy+2*px;y++) {
                if (b.GetPixel(x,y)==other.GetPixel(x,y)) continue;
                left=Math.Min(left,x); right=Math.Max(right,x);
                top=Math.Min(top,y); bottom=Math.Max(bottom,y);
            }
            Check(right>left && bottom>top,"数字位置不明");
            int w=right-left+1,h=bottom-top+1;
            var paper=dark ? Brushes.MidnightBlue : Brushes.Ivory;
            using (var g=Graphics.FromImage(b)) {
                if (cut<3) g.FillRectangle(paper,left+cut*(w-w/3)/2,top,w/3,h);
                else g.FillRectangle(paper,left,top+(cut-3)*(h-h/4)/2,w,h/4);
            }
        }

        static Bitmap Gray(int px,bool dark,int diff,string word){
            var image=OfflinePanel.Draw(30*px,12*px,px,dark,"选择强化",Names,"","剩余刷新3次");
            Color paper=dark?Color.MidnightBlue:Color.Ivory; int d=dark?diff:-diff;
            using(var ink=new SolidBrush(Color.FromArgb(paper.R+d,paper.G+d,paper.B+d)))
            using(var g=Graphics.FromImage(image))
            using(var font=new Font("Microsoft YaHei",px,GraphicsUnit.Pixel))
            using(var format=new StringFormat{Alignment=StringAlignment.Center}){
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                foreach(int i in new[]{0,1,2}) g.DrawString(i==0?word:"已刷新",font,ink,px*(5+10*i),px*6.85f,format);
            }
            return image;
        }

        static void CheckGray() {
            foreach (int px in new[]{14,18,24,32,40,48}) foreach (bool dark in new[]{false,true})
            foreach (int contrast in new[]{24,30,36,42,64,90,128})
            using (var before=Gray(px,dark,contrast,"可刷新"))
            using (var after=Gray(px,dark,contrast,"不可刷新")) {
                var first=new CardChanges(before,new[]{new Rectangle(Point.Empty,before.Size)});
                var next=first.Resample(after);
                string tag=px+"/"+dark+"/"+contrast;
                Check(first.Differs(next) && next.Differs(first),tag+" 灰字切换未撤回");
                before.SetPixel(2,2,dark ? Color.White : Color.Black);
                Check(!first.Differs(first.Resample(before)),tag+" 噪点误撤");
            }
        }

        static void GrayPanels() {
            var engine=new Analysis();
            var json=SessionChecks.TimedSample(400,9);
            using (var owned=OfflinePanel.Draw(640,120,32,false,"已选强化0"))
            foreach (int px in new[]{18,24,32,40,48}) foreach (bool dark in new[]{true,false})
            foreach (int contrast in new[]{24,30,36})
            using (var panel=Gray(px,dark,contrast,"可刷新"))
            using (var image=SessionChecks.Compose(new Size(1920,1080),panel,owned)) {
                var o=engine.Scan(json,"灰字",image);
                Check(o!=null && o.Panel.Phase==Phase.Cards && String.Join("|",o.Panel.Names)==Names &&
                    o.Panel.Remaining==3 && o.Panel.CanReroll!=null && o.Panel.CanReroll.SequenceEqual(new[]{true,false,false}),
                    "整窗灰字 "+px+"/"+dark+"/"+contrast);
            }
            Console.WriteLine("灰字切换 84 组，低对比度整窗 30 组");
        }

        static void GrayWindow(TestOwner owner) {
            long now=0;
            string json=SessionChecks.TimedSample(400,9);
            using (var owned=OfflinePanel.Draw(640,120,32,false,"已选强化0"))
            using (var a=Gray(32,false,30,"可刷新"))
            using (var b=Gray(32,false,30,"不可刷新"))
            using (var before=SessionChecks.Compose(owner.ClientSize,a,owned))
            using (var after=SessionChecks.Compose(owner.ClientSize,b,owned))
            foreach (bool busy in new[]{false,true})
            using (var host=new SessionHost(owner,null,()=>now,s=>new[]{"不动如山"}))
            using (var input=new SessionInput(host)) {
                for (int i=0;i<2;i++) {
                    now+=100;
                    Check(host.SubmitTimed(json,before,1,now,now),"灰字未接收");
                    SessionChecks.Drain(host);
                }
                Check(host.Visible && host.Current.Refresh.Contains("不动如山"),"灰字完整画面未产生刷新建议");
                if (busy) {
                    now+=80;
                    Check(host.SubmitTimed(json,before,1,now,now) && host.Busy,"未启动忙时重读");
                }
                now+=30;
                Check(!input.Frame(before,1,now) && host.Visible,"重复画面误撤");
                now+=30;
                Check(!input.Frame(after,1,now) && !host.Visible,"按钮禁用后仍显示");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current==null,"旧回调重显");
            }
        }

        internal static int Run() {
            CounterTitleChecks.Run();
            CheckGray();
            GrayPanels();
            int clear=0, hidden=0, quiet=0, verified=0, count;
            var reader=new RegionReader();
            foreach (bool dark in new[]{false,true}) foreach (int px in new[]{14,18,24,32,40})
            foreach (bool shared in new[]{true,false}) foreach (int num in new[]{0,1,2,3,6,8,9})
            using (var original=Draw(px,dark,shared,num))
            using (var other=Draw(px,dark,shared,num==8 ? 2 : 8))
            for (int cut=-1;cut<6;cut++) using (var image=(Bitmap)original.Clone()) {
                if (cut>=0) Cover(image,other,px,dark,shared,cut);
                string tag=px+"/"+dark+"/"+shared+"/"+num+"/"+cut;
                var f=reader.Read(image,out count);
                if (cut>=0 && f.Phase==Phase.Quiet) { quiet++; continue; }
                Check(f.Phase==Phase.Cards && String.Join("|",f.Names)==Names && count==-1,tag);
                if (cut>=0 && f.Remaining==-1 && f.SlotRemaining==null && f.CanReroll==null && f.Golden==null) { hidden++; continue; }
                Check(shared || f.SlotRemaining!=null,tag+" 缺少独立次数");
                int left=shared ? f.Remaining : f.SlotRemaining[0];
                Check(left==num || (cut>=0 && !shared && left==-1),tag+" 误读为 "+left);
                Check(f.CanReroll!=null && f.CanReroll.SequenceEqual(new[]{left>0,!shared,false}),tag+" 按钮错位");
                Check(shared ? f.SlotRemaining==null && f.Golden==null : f.Remaining==-1 &&
                    f.SlotRemaining.SequenceEqual(new[]{left,1,0}) && !f.Golden.Any(v=>v),tag+" 其余栏读数错误");
                if (cut<0) clear++; else verified++;
            }
            foreach (string prefix in new[]{"剩余刷新","刷新次数"}) foreach (string mark in new[]{"",":","："})
            foreach (string suffix in new[]{"","次"}) using (var b=Draw(32,false,true,2,prefix+mark,suffix)) {
                var f=reader.Read(b,out count);
                Check(f.Remaining==2 && f.CanReroll!=null && f.CanReroll.SequenceEqual(new[]{true,false,false}),prefix+mark+"2"+suffix);
            }
            Console.WriteLine("完整 {0}，另 12 种总数写法。遮挡后保留读数 {1}，仅候选 {2}，静默 {3}",clear,verified,hidden,quiet);
            return 0;
        }

        internal static void Window(TestOwner owner) {
            GrayWindow(owner);
            foreach (int q in new[]{1,6,4}) CheckWindow(owner,q);
        }

        static void CheckWindow(TestOwner owner,int q) {
            long now=0;
            var json=SessionChecks.TimedSample(400,9);
            using (var panel=Draw(24,false,true,3))
            using (var other=Draw(24,false,true,8))
            using (var owned=OfflinePanel.Draw(640,120,32,false,"已选强化0"))
            using (var scaled=q==1 ? null : new Bitmap(panel,panel.Width*(q-1)/q,panel.Height*(q-1)/q))
            using (var full=SessionChecks.Compose(owner.ClientSize,scaled ?? panel,owned))
            using (var host=new SessionHost(owner,null,()=>now,s=>new[]{"不动如山"})) {
                Cover(panel,other,24,false,true,4);
                using (var small=q==1 ? null : new Bitmap(panel,scaled.Size))
                using (var cut=SessionChecks.Compose(owner.ClientSize,small ?? panel,owned))
                foreach (var scene in new[]{full,cut,full}) for (int frame=0;frame<2;frame++) {
                    now+=100;
                    Check(host.SubmitTimed(json,scene,1,now,now),"未接收");
                    if (frame==0) Check(!host.Visible && host.Current==null,"旧建议未撤回");
                    SessionChecks.Drain(host);
                    if (frame==0) Check(!host.Visible,"单帧提前显示");
                    else {
                        Check(host.Visible && host.Current.Tips.Length==3,"卡名比较丢失 q="+q);
                        Check(scene==cut ? host.Current.Refresh=="" && host.Current.Tips.All(t=>t.Label!="可刷新") :
                            host.Current.Refresh.Contains("不动如山") && host.Current.Refresh.Contains("3次"),"恢复错误 "+host.Current.Refresh);
                    }
                }
            }
        }
    }
}
