using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

namespace HexAssistant {
    internal static class GridChecks {
        static void Check(bool pass, string message) {
            if (!pass) throw new InvalidOperationException("图标确认失败 " + message);
        }

        // 每个资源组一个原创几何图案。空槽也有独立样式，未知图案不能降级为空槽。
        static Bitmap Tile(int id, int side, bool dim) {
            var image = new Bitmap(side,side);
            using (var g = Graphics.FromImage(image)) {
                g.Clear(Color.MidnightBlue);
                var pattern = new Random(157+id*17);
                for (int i=0;i<36;i++) if (pattern.Next(2)==1) {
                    int x=i%6, y=i/6;
                    g.FillRectangle(dim ? Brushes.Gray : Brushes.White, x*side/6,y*side/6,side/6,side/6);
                }
            }
            return image;
        }

        static Bitmap Panel(int side, params int[] ids) {
            var panel = new Bitmap(228*side/60,159*side/60);
            using (var g=Graphics.FromImage(panel)) {
                g.Clear(Color.Ivory);
                for (int i=0;i<5;i++) {
                    int id = i<ids.Length ? ids[i] : 0;
                    if (id < 0) continue;
                    using (var tile=Tile(id,side,true)) g.DrawImageUnscaled(tile,
                        ((15+69*(i%3))*side+30)/60, ((12+69*(i/3))*side+30)/60);
                }
            }
            return panel;
        }

        internal static void Run() {
            var groups = GameData.Augments.Values.GroupBy(a=>a.SmallIcon).ToArray();
            var ids = groups.Select((g,i)=>new { g.Key, Id=i+1 }).ToDictionary(r=>r.Key,r=>r.Id);
            Func<string,int> code = name => ids[GameData.Augments[name].SmallIcon];
            var grid = new OwnedGrid(k=>Tile(k=="" ? 0 : ids[k],60,false));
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
