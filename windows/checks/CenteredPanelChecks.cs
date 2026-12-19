using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class CenteredPanelChecks {
        static void Require(bool ok,string info) {
            if (!ok) throw new InvalidOperationException("整词分栏："+info);
        }

        internal static void Run() {
            int rows=0, lists=0, rejected=0;
            var analysis=new Analysis();
            var player=PlayerParser.Parse(SessionChecks.TimedSample(400,11),"分栏",true);
            using (var canvas=new Bitmap(1440,810))
            using (var g=Graphics.FromImage(canvas))
            foreach (bool dark in new[]{false,true}) {
                foreach (string middle in new[]{"升级：耀光","钢化你心","升级：曜胱","穿针引线"}) {
                    string names="穿针引线|"+middle+"|易损";
                    using (var panel=OfflinePanel.Draw(960,380,32,dark,"选择强化",names,"刷新0次|刷新2次|刷新0次",""))
                    using (var history=OfflinePanel.Draw(640,120,32,dark,"已选强化0")) {
                        g.Clear(Color.SlateGray);
                        g.DrawImageUnscaled(panel,240,20);
                        g.DrawImageUnscaled(history,25,682);
                        var o=analysis.Scan(player,canvas);
                        if (middle=="升级：曜胱" || middle=="穿针引线") {
                            Require(o==null || o.Panel.Phase!=Phase.Cards,"错误或重复名称 "+middle);
                            rejected++;
                        } else {
                            Require(o!=null && o.Panel.Names.SequenceEqual(names.Split('|')) &&
                                o.Panel.SlotRemaining!=null && o.Panel.SlotRemaining.SequenceEqual(new[]{0,2,0}),names);
                            rows++;
                        }
                    }
                }
                for (int count=2;count<=5;count++) for (int slot=0;slot<count;slot++) {
                    var names=new[]{"钢化你心","灵巧","大力","易损","全心为你"}.Take(count).ToArray();
                    names[slot]="升级：献祭";
                    using (var history=OfflinePanel.Draw(count*260,210,32,dark,"已选强化"+count,String.Join("|",names))) {
                        g.Clear(Color.SlateGray);
                        g.DrawImageUnscaled(history,25,592);
                        var o=analysis.Scan(player,canvas);
                        string what=count+"项的第"+(slot+1)+"项，深底="+dark;
                        Require(o!=null && o.Count==count && o.History!=null && o.History.Names.SequenceEqual(names),what);
                        Require(RegionReader.ExactOwned(history,o.History),"笔画 "+what);
                        Require(!RegionReader.ExactOwned(history,new Frame {Phase=Phase.Chosen,Names=names.Reverse().ToArray()}),"逆序 "+what);
                        lists++; rejected++;
                    }
                }
            }
            Console.WriteLine("标点分栏：候选 {0} 排，已选 {1} 组，拒绝 {2} 组",rows,lists,rejected);
        }
    }
}
