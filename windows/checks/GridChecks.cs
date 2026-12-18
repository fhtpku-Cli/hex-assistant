using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace HexAssistant {
    internal static partial class GridChecks {
        static void Check(bool pass, string message) {
            if (!pass) throw new InvalidOperationException("图标确认失败 " + message);
        }

        static int Combined(OwnedGrid grid, Dictionary<string,int> ids) {
            var app = new Analysis(grid);
            var data = AnalysisChecks.Sample("芮尔");
            var words = new[] { "火上浇油", "循环往复", "坦克引擎", "面包和黄油" };
            int missing=0, wrong=0, count=0, blocked=0;
            long time=0;
            using (var src=Panel(60,ids[GameData.Augments["吞噬灵魂"].SmallIcon]))
            using (var shared=Panel(60,ids[GameData.Augments["吵闹鬼"].SmallIcon]))
            foreach (int width in new[] { 960,1024,1152,1280,1366,1440,1536,1600,1680,1920,2048,2240,2560,2880,3200,3440,3840 })
            foreach (int n in new[] { 3,4 }) {
                int height=width==3440 ? 1440 : width==1024 ? 768 : width==1680 ? 1050 : (int)Math.Round(width*9.0/16);
                double scale=Math.Min(width/1920.0,height/1080.0);
                var box=new Rectangle(10,height-(int)Math.Round(159*scale)-10,(int)Math.Round(228*scale),(int)Math.Round(159*scale));
                using (var canvas=SeparateChecks.Draw(width,height,n,scale,"缺名单",words)) {
                    count++;
                    app.Reset();
                    using (var g=Graphics.FromImage(canvas)) g.DrawImage(src,box);
                    for (int k=0;k<2;k++) {
                        Placement p;
                        var input=app.Scan(data,"scaled",canvas);
                        var reply=app.Commit(input,time+=100,1,out p);
                        if (input==null || input.Panel.Phase!=Phase.Cards || reply.Tips.Length!=k*n) {
                            Console.WriteLine("漏读 {0}x{1}/{2} 栏：{3}",width,height,n,input==null?"定位或图标":input.Panel.Phase.ToString());
                            missing++; break;
                        }
                        if (input.Count!=1 || input.History==null || input.History.Names.Single()!="吞噬灵魂" ||
                            !input.Panel.Names.SequenceEqual(words.Take(n)) || p.Strips.Length!=k*n ||
                            p.Strips.Any(r=>r.IntersectsWith(box) || input.Panel.Anchors.Any(r.IntersectsWith)) ||
                            !String.IsNullOrEmpty(reply.Refresh)) wrong++;
                    }
                    using (var g=Graphics.FromImage(canvas)) g.DrawImage(shared,box);
                    Placement hidden;
                    var conflict=app.Scan(data,"scaled",canvas);
                    if (app.Commit(conflict,time+=100,1,out hidden).Tips.Length!=0 || hidden.Strips.Length!=0 || conflict!=null) wrong++;
                    else blocked++;
                }
            }
            Console.WriteLine("联合缩放 {0} 组 漏读={1} 误判={2} 歧义撤下={3}",count,missing,wrong,blocked);
            return missing+wrong;
        }

        static int WithText(OwnedGrid grid, Dictionary<string,int> ids) {
            var app = new Analysis(grid);
            string data = AnalysisChecks.Sample("芮尔");
            Func<string,int> id = n=>ids[GameData.Augments[n].SmallIcon];
            var same = GameData.Augments.Values.GroupBy(x=>x.SmallIcon).Where(g=>g.Count()>1).SelectMany(g=>g).ToArray();
            int correct=0, miss=0, wrong=0;
            foreach (var a in same) {
                using (var panel=Panel(60,id(a.Name)))
                using (var canvas=new Bitmap(1200,400))
                using (var text=RegionReaderChecks.Draw(760,130,24,false,"已选强化1",a.Name)) {
                    using (var g=Graphics.FromImage(canvas)) {
                        g.Clear(Color.SlateGray);
                        g.DrawImageUnscaled(panel,15,200);
                        g.DrawImageUnscaled(text,360,200);
                    }
                    var seen=app.Scan(data,"pair",canvas);
                    if (seen==null || seen.History==null) { miss++; Console.WriteLine("联读漏识 "+a.Name); }
                    else if (seen.Count!=1 || !seen.History.Names.SequenceEqual(new[]{a.Name}) || seen.Proof.IsEmpty) wrong++;
                    else correct++;
                    using (var other=Panel(60,id("吞噬灵魂")))
                    using (var g=Graphics.FromImage(canvas)) g.DrawImageUnscaled(other,15,200);
                    var otherRead = app.Scan(data,"pair",canvas);
                    if (otherRead!=null) { wrong++; Console.WriteLine("冲突漏拒 {0} 文字={1} 面板={2}",a.Name,otherRead.Proof,otherRead.Panel.Phase); }
                }
            }
            string[] chain={"吞噬灵魂","吵闹鬼","火上浇油","防护面纱","循环往复"};
            for (int n=1;n<=5;n++) {
                var wanted=chain.Take(n).ToArray();
                using (var canvas=new Bitmap(1920,1080))
                using (var icons=Panel(60,wanted.Select(id).ToArray()))
                using (var label=RegionReaderChecks.Draw(1450,144,28,false,"已选强化"+n,String.Join("|",wanted))) {
                    using (var g=Graphics.FromImage(canvas)) {
                        g.Clear(Color.SlateGray);
                        g.DrawImageUnscaled(icons,20,880);
                        g.DrawImageUnscaled(label,320,880);
                    }
                    var found=app.Scan(data,"multi",canvas);
                    if (found==null || found.History==null || !found.History.Names.SequenceEqual(wanted) || found.Proof.IsEmpty) {
                        miss++; Console.WriteLine("多项名单漏读 "+n);
                    }
                    using (var other=Panel(60,id("吞噬灵魂")))
                    using (var g=Graphics.FromImage(canvas)) g.DrawImageUnscaled(other,20,880);
                    if (n>1 && app.Scan(data,"multi",canvas)!=null) { wrong++; Console.WriteLine("多项名单冲突漏拒 "+n); }
                }
            }
            Console.WriteLine("图文同帧 共用名称={0} 单项读对={1} 合计漏读={2} 误判或冲突放行={3}",same.Length,correct,miss,wrong);
            return miss+wrong;
        }

        static void CheckProof(OwnedGrid grid, Dictionary<string,int> ids) {
            var app = new Analysis(grid);
            var json = AnalysisChecks.Sample("芮尔");
            Func<string,int> id = name => ids[GameData.Augments[name].SmallIcon];
            int shared=id("吵闹鬼"), pick=id("吞噬灵魂");
            long time=0;
            Func<string[],Frame> text = names => new Frame { Phase = Phase.Chosen, Names = names };
            using (var area=RegionReaderChecks.Draw(640,134,24,false,"已选强化1","吵闹鬼")) {
                Check(RegionReader.ExactOwned(area,text(new[]{"吵闹鬼"})),"整词笔画验证");
                Check(!RegionReader.ExactOwned(area,text(new[]{"防护面纱"})),"同组 OCR 误读不能被图标放行");
            }
            using (var panel=Panel(60,shared,pick)) {
                Check(grid.Decode(panel,text(new[]{"吞噬灵魂","吵闹鬼"}))==null,"同数量错位");
                Check(grid.Decode(panel,text(new[]{"吵闹鬼"}))==null,"文字缺末项");
                Check(grid.Decode(panel,text(new[]{"吵闹鬼","吞噬灵魂","全能龙魂"}))==null,"文字多一项");
                Check(grid.Decode(panel,new Frame { Phase = Phase.Cards, Names=new[]{"吵闹鬼","吞噬灵魂"} })==null,"候选不可替代已选");
            }
            using (var panel=Panel(60,shared,shared)) {
                Check(grid.Decode(panel,text(new[]{"吵闹鬼","吵闹鬼"}))==null,"同图同名重复");
                Check(grid.Decode(panel,text(new[]{"吵闹鬼","防护面纱"})).Names.Length==2,"同图异名各自核验");
            }
            Action<string,int,int> step=(name,n,expected)=>{
                using (var canvas=n>1 ? SeparateChecks.Draw(1920,1080,n,1,"缺名单") : new Bitmap(1920,1080))
                using (var icons=Panel(60,shared)) {
                    using (var g=Graphics.FromImage(canvas)) {
                        if (n<=1) g.Clear(Color.SlateGray);
                        if (n==1) using (var shop=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
                            g.DrawImageUnscaled(shop,600,100);
                        g.DrawImageUnscaled(icons,30,895);
                        if (name!=null) using (var label=RegionReaderChecks.Draw(640,134,24,false,"已选强化1",name))
                            g.DrawImageUnscaled(label,1050,920);
                    }
                    var obs=app.Scan(json,"proof",canvas);
                    Placement layout;
                    var tips=app.Commit(obs,time+=100,1,out layout).Tips;
                    Check(tips.Length==expected && layout.Strips.Length==expected,"图文连续 "+time+" 预期="+expected+" 实际="+tips.Length);
                    if (expected>0) Check(obs.History.Names.Single()==name && !obs.Proof.IsEmpty &&
                        layout.Strips.All(r=>!r.IntersectsWith(obs.Proof) && !r.IntersectsWith(obs.Owned)),"文字与图标遮挡");
                }
            };
            step("吵闹鬼",1,0); step("防护面纱",1,0); step("防护面纱",1,1);
            step("吵闹鬼",1,0); step("吵闹鬼",1,0);
            step("防护面纱",1,0); step("防护面纱",1,1); step(null,1,0);
            step("防护面纱",1,0); step("防护面纱",1,1); step("防护面纱",0,0);
            step("防护面纱",3,0); step("防护面纱",3,3);
            step("防护面纱",4,0); step("防护面纱",4,4); step("吞噬灵魂",4,0);
            Console.WriteLine("图文连续 {0} 帧，验证冲突、缺证、关店和三四栏切换",time/100);
        }

        static int CornerSweep() {
            var grid=OpeningStream.References();
            int good=0, rejected=0, wrong=0;
            using (var scene=new Bitmap(1440,600))
            foreach (int id in new[]{0,1,OpeningStream.AvailableTile,999})
            using (var panel=Panel(60,OpeningStream.AvailableTile,0,0,0,0,id)) {
                for (int w=114;w<=684;w++) {
                    var rect=new Rectangle(721,83,w,(int)Math.Round(w*159.0/228));
                    using (var g=Graphics.FromImage(scene)) g.DrawImage(panel,rect);
                    bool valid = grid.ClearCorner(scene,rect);
                    using (var local=scene.Clone(rect,System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
                        string[] keys; bool pending;
                        var history=grid.Decode(local,null,out keys,out pending);
                        if (id==0 && valid && history!=null && history.Names.Length==0 && keys!=null && keys.Length==0 && pending) good++;
                        else if (id!=0 && !valid && history==null && keys==null) rejected++;
                        else wrong++;
                    }
                }
            }
            Console.WriteLine("右下留白检查：空槽={0} 冲突撤回={1} 错误={2}",good,rejected,wrong);
            return wrong;
        }

        internal static int Scaled() {
            var ids = GameData.Augments.Values.Select(v=>v.SmallIcon).Distinct().Select((k,i)=>new { k, id=i+1 }).ToDictionary(r=>r.k,r=>r.id);
            var grid = new OwnedGrid(k=>Tile(k==""?0:ids[k],60,false));
            var expected=new[] { "吞噬灵魂", "循环往复", "坦克引擎", "火上浇油" };
            int miss=0, wrong=0, invalid=0;
            using (var source=Panel(60,expected.Select(n=>ids[GameData.Augments[n].SmallIcon]).ToArray()))
            using (var shared=Panel(60,ids[GameData.Augments["吵闹鬼"].SmallIcon]))
            for (int w=114;w<=684;++w) {
                using (var scaled=new Bitmap(w,(int)Math.Round(w*159.0/228))) {
                    using (var g=Graphics.FromImage(scaled)) g.DrawImage(source,0,0,w,scaled.Height);
                    var chosen=grid.Decode(scaled);
                    if (chosen==null) miss++;
                    else if (!chosen.Names.SequenceEqual(expected)) wrong++;
                    using (var g=Graphics.FromImage(scaled)) g.DrawImage(shared,0,0,w,scaled.Height);
                    if (grid.Decode(scaled)!=null) invalid++;
                }
            }
            Console.WriteLine("图标缩放 571 档 漏读={0} 错认={1} 歧义误报={2}",miss,wrong,invalid);
            return miss+wrong+invalid+Combined(grid,ids)+WithText(grid,ids)+CornerSweep()==0?0:1;
        }

        internal static void Run() {
            var groups = GameData.Augments.Values.GroupBy(a=>a.SmallIcon).ToArray();
            var ids = groups.Select((g,i)=>new { g.Key, Id=i+1 }).ToDictionary(r=>r.Key,r=>r.Id);
            Func<string,int> code = name => ids[GameData.Augments[name].SmallIcon];
            var grid = new OwnedGrid(k=>Tile(k=="" ? 0 : ids[k],60,false));
            CheckProof(grid,ids);
            int unique=0, shared=0;
            foreach (var group in groups) {
                foreach (int side in new[] { 60,120 }) using (var panel=Panel(side,ids[group.Key])) {
                    var owned=grid.Decode(panel);
                    if (group.Count()==1) Check(owned!=null && owned.Names.SequenceEqual(new[]{group.Single().Name}),"唯一图标");
                    else Check(owned==null,"共用图标误判");
                }
                if (group.Count()==1) unique++; else shared+=group.Count();
            }
            int pick = code("吞噬灵魂");
            using (var panel=Panel(60,0,pick)) Check(grid.Decode(panel)==null,"跳过空位");
            using (var panel=Panel(60,pick,pick)) Check(grid.Decode(panel)==null,"重复");
            using (var panel=Panel(60,-1)) Check(grid.Decode(panel)==null,"无证据的空格");
            using (var panel=Panel(60,999)) Check(grid.Decode(panel)==null,"未知图形");
            using (var panel=Panel(60,groups.Where(g=>g.Count()==1).Take(5).Select(g=>ids[g.Key]).ToArray()))
                Check(grid.Decode(panel).Names.Length==5,"第五格漏读");
            var ambiguous = new OwnedGrid(k=>Tile(k=="" ? 0 : k==GameData.Augments["坦克引擎"].SmallIcon ? pick : ids[k],60,false));
            using (var panel=Panel(60,pick)) Check(ambiguous.Decode(panel)==null,"不同路径同一图案");
            // 原创图案搭配无标题卡面和独立商店。直接交给画布定位器，不传候选名称或已选数量。
            var app=new Analysis(grid);
            string json=AnalysisChecks.Sample("芮尔");
            long t=0;
            Action<bool,int,int> step=(shop,id,expected)=>{
                using (var canvas=shop ? new Bitmap(1920,1080) : SeparateChecks.Draw(1920,1080,id==0 ? 4 : 3,1,"缺名单"))
                using (var panel=Panel(60,id)) {
                    using (var g=Graphics.FromImage(canvas)) {
                        if (shop) {
                            g.Clear(Color.SlateGray);
                            using (var store=RegionReaderChecks.Draw(720,300,32,true,"装备商店","","出售|购买"))
                                g.DrawImageUnscaled(store,600,100);
                        }
                        g.DrawImageUnscaled(panel,20,900);
                    }
                    var input=app.Scan(json,"grid",canvas);
                    Placement p;
                    var result=app.Commit(input,t+=100,1,out p);
                    Check(result.Tips.Length==expected,"连续输入 "+t+" 预期="+expected+" 实际="+result.Tips.Length);
                    if (expected>0) Check(input.Count==(id==0?0:1) && (id==0 || input.History.Names.Single()=="吞噬灵魂"),"已选不符");
                }
            };
            step(false,0,0); step(false,0,4);
            step(true,pick,0); step(true,pick,1);
            step(true,code("吵闹鬼"),0); step(true,code("吵闹鬼"),0);
            step(true,pick,0); step(true,pick,1);
            step(false,pick,0); step(false,pick,3);
            step(false,0,0); step(false,0,0);
            Console.WriteLine("自绘图标：唯一名称={0} 共用名称={1} 图案组={2} 连续输入={3}",unique,shared,groups.Length,t/100);
        }
    }
}
