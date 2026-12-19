using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    internal static class IconLayerChecks {
        static void Check(bool ok,string label) {
            if (!ok) throw new InvalidOperationException("图案完整性："+label);
        }

        // 只给小图案参考提供带半透明笔画的原创层。空位和状态标记仍必须完整。
        static Bitmap Layer(int id) {
            var tile=GridChecks.Tile(id,60,false);
            if (id==0) return tile;
            tile.MakeTransparent(Color.MidnightBlue);
            using (var g=Graphics.FromImage(tile)) {
                g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                using (var brush=new SolidBrush(Color.FromArgb(160,Color.White)))
                    for (int y=0;y<60;y+=10) for (int x=0;x<60;x+=10)
                        if (tile.GetPixel(x,y).A!=0) g.FillRectangle(brush,x,y,10,10);
            }
            return tile;
        }

        static void Reject(Func<OwnedGrid> create, string label) {
            try { create(); } catch (ArgumentException) { return; }
            throw new InvalidOperationException("放行不完整参考："+label);
        }

        internal static void Run() {
            var groups=GameData.Augments.Values.GroupBy(a=>a.SmallIcon).ToArray();
            var ids=groups.Select((g,i)=>new { g.Key, Id=i+1 }).ToDictionary(x=>x.Key,x=>x.Id);
            Func<string,Bitmap> layer=k=>Layer(k=="" ? 0 : ids[k]);
            var bg=Color.MidnightBlue;
            var grid=new OwnedGrid(layer,(tier,picked)=>GridChecks.Tile(picked ? 601 : 602,60,false),
                ()=>GridChecks.Tile(OpeningStream.AvailableTile,60,false),bg);
            Reject(()=>new OwnedGrid(layer),"底色未知");
            Reject(()=>new OwnedGrid(layer,iconBackground:Color.FromArgb(254,bg)),"半透明底色");
            Reject(()=>new OwnedGrid(k=>k=="" ? layer(k) : new Bitmap(60,60),iconBackground:bg),"空白图案");
            Reject(()=>new OwnedGrid(k=>Layer(1),iconBackground:bg),"空位层");
            Reject(()=>new OwnedGrid(layer,(tier,picked)=>Layer(picked?601:602),iconBackground:bg),"标记层");
            Reject(()=>new OwnedGrid(layer,available:()=>Layer(778),iconBackground:bg),"就绪层");
            int read=0, shared=0, gaps=0;
            foreach (var group in groups) foreach (int side in new[]{30,60,120})
            using (var panel=GridChecks.Panel(side,ids[group.Key])) {
                var seen=grid.Decode(panel);
                if (group.Count()>1) { Check(seen==null,"共用图案"); shared++; }
                else { Check(seen!=null && seen.Names.SequenceEqual(new[]{group.Single().Name}),group.Key); read++; }
                int x=(15*side+30)/60,y=(12*side+30)/60;
                panel.SetPixel(x,y,Color.FromArgb(254,panel.GetPixel(x,y)));
                string[] keys; bool pending;
                Check(grid.Decode(panel,null,out keys,out pending)==null && keys==null && !pending,"同色缺点"); gaps++;
            }
            foreach (var name in new[]{"吞噬灵魂","火上浇油","魔法飞弹"}) for (int x=0;x<10;x++)
            using (var panel=GridChecks.Panel(60,ids[GameData.Augments[name].SmallIcon])) {
                for (int y=0;y<60;y++) panel.SetPixel(15+x,12+y,Color.Transparent);
                Check(grid.Decode(panel)==null,"透明断列"); gaps++;
            }
            Console.WriteLine("透明参考 唯一读对={0} 歧义拒绝={1} 残缺拒绝={2} 异常参考拒绝=6",read,shared,gaps);
            Sigils();
            Windows(grid,ids[GameData.Augments["魔法飞弹"].SmallIcon]);
        }

        static Bitmap Art(string key) {
            using (var stream=typeof(IconLayerChecks).Assembly.GetManifestResourceStream(key+".png"))
            using (var original=new Bitmap(stream)) return new Bitmap(original);
        }

        // 九张仓库原创矢量图只用于测量缩放误差，临时映射到九个独享路径。
        static void Sigils() {
            var art=new[]{"soul","fire","cycle","heart","armor","shield","bolt","tear","rell"};
            var groups=GameData.Augments.Values.GroupBy(a=>a.SmallIcon).ToArray();
            var unique=groups.Where(g=>g.Count()==1).Take(art.Length).Select(g=>g.First()).ToArray();
            var bg=Color.FromArgb(17,23,38);
            Func<string,Bitmap> reference=key=>{
                int index=Array.FindIndex(unique,a=>a.SmallIcon==key);
                return index<0 ? GridChecks.Tile(Array.FindIndex(groups,g=>g.Key==key)+1,60,false) : Art(art[index]);
            };
            var grid=new OwnedGrid(reference,iconBackground:bg);
            var twin=new OwnedGrid(k=>reference(k==unique[1].SmallIcon ? unique[0].SmallIcon : k),iconBackground:bg);
            Compact(grid,art,unique,bg);
            Gradients(grid,art,unique,bg);
            int[] levels={0,8,20,35,54}, hits=new int[levels.Length];
            int mirror=0, rejected=0;
            foreach (int side in new[]{30,36,42,48,54,60,72,90,120})
            for (int i=0;i<art.Length;i++) for (int test=0;test<8;test++)
            using (var panel=GridChecks.Panel(side,0)) using (var icon=Art(art[i])) {
                int plus=test<levels.Length ? levels[test] : 0;
                var box=new Rectangle((15*side+30)/60,(12*side+30)/60,side,side);
                using (var g=Graphics.FromImage(panel))
                using (var brush=new SolidBrush(Color.FromArgb(bg.R+plus,bg.G+plus,bg.B+plus))) {
                    g.FillRectangle(brush,box);
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    if (test==5) icon.RotateFlip(RotateFlipType.RotateNoneFlipX);
                    if (test==6) { g.SetClip(box); box.X+=side/5; }
                    if (test==7) icon.RotateFlip(RotateFlipType.Rotate90FlipNone);
                    g.DrawImage(icon,box);
                }
                if (test<levels.Length && i==0) Check(twin.Decode(panel)==null,"不同路径同图");
                var seen=grid.Decode(panel);
                if (seen==null) {
                    Check(test>=levels.Length,"底色变化漏读 "+art[i]+"/"+side+"/"+plus);
                    if (test>=5) rejected++;
                    continue;
                }
                Check(seen.Names.SequenceEqual(new[]{unique[i].Name}),"错认 "+art[i]);
                if (test==4 && i==0) {
                    // 右下角不再符合单色底。默认底色无法解释这张亮图，必须拒绝。
                    panel.SetPixel(box.Right-1,box.Bottom-1,Color.FromArgb(72,77,92));
                    Check(grid.Decode(panel)==null,"四角冲突仍套用底色");
                }
                if (test<levels.Length) hits[test]++;
                else { Check(test==5 && art[i]=="armor","非对称或错位图误认"); mirror++; }
            }
            Console.WriteLine("多色原创图 0/8/20/35/54 各81组读对={0} 变形拒绝={1} 对称镜像同名={2}",
                String.Join("/",hits),rejected,mirror);
        }

        static void Gradients(OwnedGrid grid,string[] art,AugInfo[] unique,Color bg) {
            int hits=0, conflict=0;
            foreach (int side in new[]{36,54,72,90,108}) foreach (int plus in new[]{0,8,20,35,54})
            for (int i=0;i<art.Length;i++)
            using (var panel=GridChecks.Panel(side,0)) using (var icon=Art(art[i])) {
                var box=new Rectangle((15*side+30)/60,(12*side+30)/60,side,side);
                var end=Color.FromArgb(bg.R+plus,bg.G+plus,bg.B+plus);
                using (var g=Graphics.FromImage(panel))
                using (var brush=new System.Drawing.Drawing2D.LinearGradientBrush(box,bg,end,90f)) {
                    g.FillRectangle(brush,box);
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(icon,box);
                }
                var seen=grid.Decode(panel);
                Check(seen!=null && seen.Names.SequenceEqual(new[]{unique[i].Name}),"渐变底 "+art[i]+"/"+side);
                hits++;
                if (plus!=54) continue;
                panel.SetPixel(box.Right-1,box.Top+3,Color.White);
                Check(grid.Decode(panel)==null,"左右边冲突仍推算渐变"); conflict++;
                panel.SetPixel(box.Left,box.Top+3,Color.White);
                Check(grid.Decode(panel)==null,"边缘突变仍推算渐变"); conflict++;
            }
            Console.WriteLine("线性渐变底读对={0} 边缘冲突和突变拒绝={1}",hits,conflict);
        }

        static void Compact(OwnedGrid grid,string[] art,AugInfo[] unique,Color bg) {
            int count=0;
            foreach (int width in new[]{1280,1440,1600,1920,2240,2560,2880,3200,3840})
            for (int i=0;i<art.Length;i++)
            using (var canvas=CompactGridChecks.Scene(width,1,"单独")) using (var tile=Art(art[i])) {
                int h=canvas.Height, side=(int)Math.Round(h*.05);
                var box=new Rectangle((int)Math.Round(.23595*width-side*.5),(int)Math.Round(.9049*h-side*.5),side,side);
                using (var g=Graphics.FromImage(canvas)) using (var brush=new SolidBrush(bg)) {
                    g.FillRectangle(brush,box);
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(tile,box);
                }
                var seen=new Analysis(grid).Scan(AnalysisChecks.Sample("芮尔"),"compact",canvas);
                Check(seen!=null && seen.Compact && seen.History!=null &&
                    seen.History.Names.SequenceEqual(new[]{unique[i].Name}),"双列 "+art[i]+"/"+width);
                count++;
            }
            Console.WriteLine("双列完整画布多色图案读对={0}",count);
        }

        static void Windows(OwnedGrid grid,int code) {
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1920,1080) }) {
                Check(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"必须离屏");
                owner.Show();
                int tested=0;
                foreach (int n in new[]{3,4})
                using (var full=SeparateChecks.Draw(1920,1080,n,1,"缺名单")) {
                    using (var g=Graphics.FromImage(full)) using (var panel=GridChecks.Panel(60,code)) g.DrawImageUnscaled(panel,20,900);
                    // 已选第一格、末尾空槽及每一栏标记内，只降低一个像素的透明度。
                    for (int i=-2;i<n;i++) using (var gap=(Bitmap)full.Clone()) {
                        int x=i==-2 ? 35 : i==-1 ? 104 : 960+(2*i-n+1)*198-182+46;
                        int y=i==-2 ? 912 : i==-1 ? 981 : 108+58;
                        gap.SetPixel(x,y,Color.FromArgb(254,gap.GetPixel(x,y)));
                        for (int mode=0;mode<3;mode++) { Exercise(owner,grid,full,gap,mode); tested++; }
                    }
                }
                owner.Close();
                Console.WriteLine("已选、空槽及标记不完整：离屏撤回、双帧恢复={0}",tested);
            }
        }

        static void Exercise(TestOwner owner,OwnedGrid grid,Bitmap full,Bitmap gap,int mode) {
            long now=0;
            var json=SessionChecks.TimedSample(400,9);
            using (var host=new SessionHost(owner,null,()=>now,references:grid)) {
                Func<Bitmap,bool> submit=b=>{ now+=70; return host.SubmitTimed(json,b,1f,now,now); };
                Action confirm=()=>{
                    for (int k=0;k<2;k++) {
                        Check(submit(full),"未接收完整图");
                        SessionChecks.Drain(host);
                        Check(host.Visible==(k==1),"应只在第二帧展示");
                    }
                };
                confirm();
                if (mode==1) Check(submit(full) && host.Busy && host.Visible,"未进入繁忙");
                if (mode==2) { now+=70; Check(!host.ReceiveFrame(null,0,gap,1f,now),"独立图参与确认"); }
                else Check(submit(gap)==(mode==0),"提交状态");
                Check(!host.Visible && host.Current==null,"未即时撤回");
                SessionChecks.Drain(host);
                Check(!host.Visible && host.Current==null,"旧结果恢复");
                confirm();
            }
        }
    }
}
