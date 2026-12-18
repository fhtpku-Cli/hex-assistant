using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class TitleBandChecks {
        static readonly string[] Names = { "火上浇油", "循环往复", "坦克引擎", "吞噬灵魂" };

        // 16:9 标题搜索框中心和间距以窗口高度换算。将文字放在搜索框中央只是偏移试验。
        static Bitmap Draw(Size size, int n, string fault, bool button = false) {
            int h = size.Height, w = size.Width;
            Func<double,int> px = d => (int)Math.Round(d*h/1200);
            int x0 = w/2, y = px(237);
            var canvas = new Bitmap(w,h);
            using (var g = Graphics.FromImage(canvas))
            using (var title = new Font("Microsoft YaHei",px(24),FontStyle.Regular,GraphicsUnit.Pixel))
            using (var fmt = new StringFormat { Alignment = StringAlignment.Center })
            using (var history = GridChecks.Panel(60,OpeningStream.AvailableTile)) {
                g.Clear(Color.SlateGray);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawImageUnscaled(history,8,h-history.Height);
                for (int i=0;i<n;i++) {
                    if (fault=="缺栏" && i==0) continue;
                    int center = x0+(int)Math.Round((i-(n-1)*.5)*.3416*h);
                    int x = center-px(182);
                    g.FillRectangle(Brushes.MidnightBlue,x,y,px(364),px(586));
                    g.DrawString("命中时生效",title,Brushes.White,center,px(625),fmt);
                    g.FillRectangle(Brushes.DarkSlateGray,x+px(147),y+px(611),px(78),px(48));
                    int tx = center+(int)Math.Round(.00675*h);
                    int ty = (int)Math.Round(.4102*h-.65*title.Size);
                    string name = Names[i];
                    if (i==1) {
                        if (fault=="换名") name="急救用具";
                        if (fault=="残缺") name="吞噬灵";
                        if (fault=="近似") name="循环往复？";
                        if (fault=="标签") ty=px(539);
                        if (fault=="过高") ty=px(439);
                        if (fault=="双行") g.DrawString("大力",title,Brushes.White,center,y+px(264),fmt);
                    }
                    g.DrawString(name,title,Brushes.White,tx,ty,fmt);
                }
                if (button) {
                    g.FillRectangle(Brushes.DarkSlateBlue,x0-px(122),px(911),px(247),px(89));
                    g.FillEllipse(Brushes.Ivory,x0-px(13),px(939),px(28),px(28));
                }
            }
            return canvas;
        }

        static void Busy() {
            var json=SessionChecks.TimedSample(400,9);
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1920,1080) }) {
                if (SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds)) throw new Exception("标题测试必须离屏");
                owner.Show();
                foreach (int n in new[]{3,4}) {
                    long now=0;
                    using (var old=Draw(owner.ClientSize,n,"",true))
                    using (var next=Draw(owner.ClientSize,n,"换名",true))
                    using (var host=new SessionHost(owner,null,()=>now,null,OpeningStream.References())) {
                        Func<Bitmap,bool> submit = image => {
                            now+=80;
                            return host.SubmitTimed(json,image,1,now,now);
                        };
                        for (int i=0;i<2;i++) {
                            if (!submit(old)) throw new Exception("上移标题未接收");
                            SessionChecks.Drain(host);
                            if (host.Visible!=(i==1)) throw new Exception("上移标题确认时序");
                        }
                        if (!submit(old) || !host.Visible || submit(next) || host.Visible) throw new Exception("忙时仍显示旧卡名");
                        SessionChecks.Drain(host);
                        if (host.Visible) throw new Exception("旧识别结果未丢弃");
                        for (int i=0;i<2;i++) {
                            if (!submit(next)) throw new Exception("换名未接收");
                            SessionChecks.Drain(host);
                            if (host.Visible!=(i==1)) throw new Exception("换名未重新确认");
                        }
                        if (host.Current.Tips[1].Title!="急救用具") throw new Exception("换名后仍用旧建议");
                    }
                }
                owner.Close();
            }
        }

        internal static void Run() {
            Busy();
            int full=0, missed=0, wrong=0, bad=0, blocked=0;
            string json=AnalysisChecks.Sample("芮尔");
            var app=new Analysis(OpeningStream.References());
            foreach (var size in new[]{new Size(1280,720),new Size(1920,1080),new Size(1920,1200),new Size(3440,1440),new Size(3840,2160)})
            foreach (int n in new[]{3,4}) foreach (string fault in new[]{"","按钮","双行","标签","过高","缺栏","近似","残缺"}) {
                bool valid=fault=="" || fault=="按钮";
                if (!valid && size.Width>1920) continue;
                app.Reset();
                using (var frame=Draw(size,n,fault,fault=="按钮")) {
                    Placement layout;
                    var input=app.Scan(json,"band",frame);
                    app.Commit(input,100,1,out layout);
                    var tips=app.Commit(app.Scan(json,"band",frame),200,1,out layout);
                    if (!valid) {
                        bad++;
                        if (tips.Tips.Length!=0 || (input!=null && input.Panel.Phase==Phase.Cards)) { wrong++; Console.WriteLine("反例放行 "+size+"/"+n+fault); }
                        continue;
                    }
                    if (input==null || !input.Panel.Names.SequenceEqual(Names.Take(n)) || tips.Tips.Length!=n) {
                        missed++; Console.WriteLine("偏移缺失 "+size+"/"+n+fault+" 识别="+(input==null ? "无" : string.Join("/",input.Panel.Names))); continue;
                    }
                    double s=size.Height/1200.0;
                    var toggle=new Rectangle(size.Width/2-(int)Math.Round(122*s),(int)Math.Round(911*s),(int)Math.Round(247*s),(int)Math.Round(89*s));
                    if (layout.Strips.Any(r=>r.IntersectsWith(toggle) || r.IntersectsWith(input.Owned) || input.Panel.Anchors.Any(r.IntersectsWith))) blocked++;
                    full++;
                }
            }
            Console.WriteLine("标题偏移 正确={0} 漏读={1} 遮挡={2} 反例={3} 误判={4}",full,missed,blocked,bad,wrong);
            if (missed+blocked+wrong!=0 || full!=20 || bad!=36) throw new Exception("标题偏移");
        }
    }
}