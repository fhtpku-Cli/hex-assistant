using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace HexAssistant {
    internal static partial class FontSceneChecks {
        // 在卡片上方或下方加入密集明暗线，不遮挡整排的标题、正文和按钮。
        static void Stripes(Bitmap canvas,int mode,int offset=0) {
            using (var g=Graphics.FromImage(canvas)) {
                int width=canvas.Width/10;
                for (int i=0;i<80;i++) {
                    int x=mode==0 ? 0 : mode==1 ? 8+i%11*5 : 8;
                    int y=offset+2*i+1;
                    g.FillRectangle(Brushes.White,x,y,mode==0 ? canvas.Width : width,1);
                }
            }
        }

        // 额外的渐变按钮与原排冲突。不能因为纹理多而仅接受纯色框。
        static void ExtraControl(Bitmap canvas) {
            var rect=new Rectangle(1325,canvas.Height-118,156,96);
            using (var g=Graphics.FromImage(canvas))
            using (var gradient=new LinearGradientBrush(rect,Color.White,Color.LightYellow,24f))
                g.FillRectangle(gradient,rect);
        }

        internal static int DenseEdges() {
            var grid=BuildGrid();
            var faces=ResolveFaces();
            string icon=GameData.Augments[ChosenName].SmallIcon, json=AnalysisChecks.Sample("芮尔");
            int ok=0, rejected=0, conflict=0, control=0;
            foreach (int h in new[]{900,1080,1440,2160})
            foreach (int n in new[]{3,4})
            foreach (var defect in new[]{Defect.None,Defect.MissingButton,Defect.FirstTitleTypo})
            using (var original=Draw(new Size(h*16/9,h),n,defect,faces,icon,true))
            for (int mode=0;mode<3;mode++)
            using (var image=(Bitmap)original.Clone()) {
                Stripes(image,mode);
                var app=new Analysis(grid);
                for (int i=1;i<=2;i++) {
                    Placement layout;
                    var advice=app.Commit(app.Scan(json,"dense",image),i*100,1f,out layout);
                    if (i==1) Expect(advice.Tips.Length==0,"密集背景单帧给出建议");
                    else if (defect==Defect.None) {
                        if (advice.Tips.Select(t=>t.Title).SequenceEqual(Titles.Take(n)) && layout.Strips.Length==n) ok++;
                        else Console.WriteLine("漏读 高={0} 栏={1} 背景={2}",h,n,mode);
                    } else if (advice.Tips.Length==0 && layout.Strips.Length==0) rejected++;
                }
            }
            foreach (int n in new[]{3,4})
            foreach (bool extra in new[]{false,true})
            for (int mode=-1;mode<3;mode++)
            using (var image=SeparateChecks.Draw(1920,1080,n,1,"")) {
                if (mode>=0) Stripes(image,mode,780);
                if (extra) ExtraControl(image);
                var obs=new Analysis().Scan(json,"solid",image);
                if (extra && obs==null) conflict++;
                if (!extra && obs!=null && obs.Panel.Names.Length==n) control++;
                if (mode<0) Expect(extra==(obs==null),"无干扰的对照样本不成立");
            }
            // 真实消息循环完成一帧后检查显隐。冲突消失后仍需两次确认。
            foreach (int mode in new[]{0,1,2}) {
                long now=0;
                var surface=new DrawingSurface(new Size(1920,1080));
                using (var host=new SessionHost(surface,now:()=>now))
                using (var normal=SeparateChecks.Draw(1920,1080,4,1,"")) {
                    Stripes(normal,mode,780);
                    using (var conflictFrame=(Bitmap)normal.Clone()) {
                        ExtraControl(conflictFrame);
                        foreach (int step in new[]{0,1,2,3,4}) {
                            now+=150;
                            Expect(host.Submit(json,"dense",step==2 ? conflictFrame : normal,1,now,now),"未接收纯色测试帧");
                            SessionChecks.Drain(host);
                            bool shown=step==1 || step==4;
                            Expect(host.Visible==shown && (host.Current!=null)==shown && !surface.Failed,
                                "多余按钮显隐错误 步骤="+step+" 背景="+mode);
                        }
                    }
                }
            }
            // 大量相同横向位置的边需要反复做纵边检查。无法检查完时，纯色卡片也必须拒绝。
            foreach (int n in new[]{3,4})
            using (var image=SeparateChecks.Draw(1920,1080,n,1,"")) {
                using (var g=Graphics.FromImage(image))
                    for (int x=5;x<1800;x+=150) for (int y=780;y<990;y+=2)
                        g.FillRectangle(Brushes.White,x,y,130,1);
                Expect(new Analysis().Scan(json,"overflow",image)==null,"超量背景仍返回了纯色结果");
            }
            Console.WriteLine("密集长边：正常={0}/24 残缺拒绝={1}/48 纯色冲突拒绝={2}/8 纯色正常={3}/8 超量拒绝=2",ok,rejected,conflict,control);
            return ok==24 && rejected==48 && conflict==8 && control==8 ? 0 : 1;
        }
    }
}
