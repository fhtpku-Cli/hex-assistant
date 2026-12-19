using System;
using System.Drawing;
using System.Linq;

namespace HexAssistant {
    internal static class AlternatingChecks {
        static void Check(bool ok, string label) {
            if (!ok) throw new Exception("交替缺字："+label);
        }

        static Frame Row(int n, int blank = -1) {
            var slots = n==3 ? new[]{2,1,0} : new[]{1,0,2,1};
            if (blank>=0) slots[blank]=-1;
            return new Frame { Phase=Phase.Cards, Tier="金色",
                Names=new[]{"甲","乙","丙","丁"}.Take(n).ToArray(),
                Anchors=Enumerable.Range(0,n).Select(i=>new Rectangle(30+i*130,40,110,160)).ToArray(),
                SlotRemaining=slots, CanReroll=slots.Select(i=>i>0).ToArray(),
                Golden=n==3 ? new[]{false,true,false} : new[]{false,false,true,false} };
        }

        sealed class Sequence {
            internal RoundTracker Tracker = new RoundTracker();
            internal Player Player = new Player {Session="对照",Champion="芮尔",Level=9,ExpectedPicks=-1};
            internal string[] Picks = new string[0];
            internal long Now;

            internal void Read(Frame row, Frame expected, string label, int gap=100) {
                var owned = Picks==null ? null : new Frame { Phase=Phase.Chosen, Names=Picks };
                var state = Tracker.Follow(row,owned,Player,Picks==null?1:Picks.Length,Now+=gap);
                if (expected==null) { Check(!state.Ready,label+" 应静默"); return; }
                var f=state.Current;
                Check(state.Ready && state.Chosen.SequenceEqual(Picks) && f.SlotRemaining.SequenceEqual(expected.SlotRemaining)
                    && f.CanReroll.SequenceEqual(expected.CanReroll) && f.Golden.SequenceEqual(expected.Golden)
                    && f.Names.SequenceEqual(expected.Names) && f.Anchors.SequenceEqual(expected.Anchors)
                    && f.Remaining==-1 && f.Tier==expected.Tier,label+" 误用次数或未恢复");
            }
        }

        static void Continuous(int n,int hole,bool startFull) {
            string label=n+"栏 缺"+hole+" 起始完整="+startFull;
            var s=new Sequence();
            var full=Row(n); var part=Row(n,hole);
            for (int i=0;i<6;i++) s.Read((i%2==0)==startFull?full:part,i<2?null:part,label+i);
            // 最新一张完整时，下一张完整立即恢复。不能把遮掉数字后的输出写回真实输入。
            s.Read(full,startFull?part:full,label+" 转完整");
            s.Read(full,full,label+" 两帧完整");
            s.Read(part,null,label+" 开始缺字");
            s.Read(part,part,label+" 两帧部分");
            s.Read(full,null,label+" 首张完整");
            s.Read(full,full,label+" 再次完整");
        }

        static int Conflicts(int n) {
            int hole=n==3?1:2, zero=n==3?2:1, rejected=0;
            var full=Row(n); var part=Row(n,hole);
            Action<string,Action<Sequence,Frame,Frame>> reject=(label,mutate)=>{
                var s=new Sequence();
                var middle=Row(n,hole); var end=Row(n);
                s.Read(full,null,label);
                mutate(s,middle,end);
                s.Read(middle,null,label);
                s.Read(end,null,label);
                rejected++;
            };
            reject("中间次数",(s,b,c)=>b.SlotRemaining[0]++);
            reject("末尾次数",(s,b,c)=>c.SlotRemaining[0]++);
            reject("遮挡位置次数改变",(s,b,c)=>c.SlotRemaining[hole]++);
            reject("零变一次",(s,b,c)=>{b.SlotRemaining[zero]=1;b.CanReroll[zero]=true;});
            reject("换位",(s,b,c)=>Array.Reverse(c.Names));
            reject("交换次数",(s,b,c)=>Array.Reverse(c.SlotRemaining));
            reject("锚点移动",(s,b,c)=>c.Anchors[0].X++);
            reject("就绪标志改变",(s,b,c)=>c.HasAvailableSlot=true);
            reject("升阶",(s,b,c)=>c.Golden[0]=true);
            reject("中间升阶",(s,b,c)=>b.Golden[0]=true);
            reject("缺字位置升阶",(s,b,c)=>b.Golden[hole]=false);
            reject("缺升阶标记",(s,b,c)=>c.Golden=null);
            reject("候选品质",(s,b,c)=>c.Tier="棱彩");
            reject("多一个缺字",(s,b,c)=>{b.SlotRemaining[zero]=-1;b.CanReroll[zero]=false;});
            reject("次数冲突",(s,b,c)=>b.Remaining=2);
            reject("按钮冲突",(s,b,c)=>b.CanReroll[hole]=true);
            reject("其他栏锁定",(s,b,c)=>b.CanReroll[0]=false);
            reject("类型异常",(s,b,c)=>b.SlotRemaining[hole]=-2);
            foreach (var change in new Action<Sequence>[] {
                s=>s.Tracker.Interrupt(), s=>s.Player.Session="再来一局", s=>s.Player.Champion="卡莎",
                s=>s.Player.Level++, s=>s.Player.HighPower=true, s=>s.Player.AbilityRanks=new[]{3,2,1,1},
                s=>s.Player.Items=new[]{3070}, s=>s.Player.HasFlash=true, s=>s.Player.Resource=ResourceKind.Other,
                s=>s.Picks=new[]{"吵闹鬼"}, s=>s.Picks=new[]{"急救用具","吵闹鬼"}, s=>s.Picks=null }) {
                var s=new Sequence { Picks=new[]{"急救用具"} };
                s.Read(full,null,"变化前"); s.Read(part,null,"变化前");
                change(s);
                s.Read(full,null,"已选、构筑或会话改变 "+rejected++);
            }
            var other=Row(n,0);
            foreach (var rows in new[]{new[]{full,part,other},new[]{part,full,other},new[]{full,other,part},
                new[]{full,part,Row(7-n)},new[]{full,part,new Frame {Phase=Phase.Shop,Anchors=new[]{new Rectangle(0,0,150,150)}}}}) {
                var s=new Sequence();
                foreach(var r in rows) s.Read(r,null,"更换面板或空缺栏 "+rejected);
                rejected++;
            }
            foreach (int span in new[]{750,751,800,300,250}) {
                var s=new Sequence { Picks=new[]{"急救用具"} };
                s.Read(full,null,"时间"); s.Read(part,null,"时间",300);
                s.Read(full,span==750?part:null,"首尾间距 "+span,span-300);
                if (span!=750) rejected++;
            }
            foreach (bool gap in new[]{true,false}) {
                var s=new Sequence();
                s.Read(full,null,"打断前"); s.Read(part,null,"打断前"); s.Read(full,part,"打断前");
                if (!gap) s.Tracker.Interrupt();
                s.Read(part,null,"打断",gap?800:100); s.Read(full,null,"打断后"); s.Read(part,part,"重新确认");
                rejected++;
            }
            foreach (int slot in new[]{zero,hole}) {
                var s=new Sequence();
                var masked=Row(n,slot); var changed=Row(n);
                changed.SlotRemaining[slot]++; changed.CanReroll[slot]=true;
                s.Read(full,null,"原排"); s.Read(full,full,"稳定完整");
                s.Read(masked,null,"转为交替"); s.Read(full,masked,"交替开始");
                s.Read(masked,masked,"交替继续"); s.Read(changed,null,"缺字位置读数改变");
                s.Read(changed,changed,"新数值重新确认");
                rejected++;
            }
            return rejected;
        }

        internal static void Run() {
            int rejected=0, positive=0;
            foreach(int n in new[]{3,4}) {
                for(int i=0;i<n;i++) foreach(bool start in new[]{false,true}) { Continuous(n,i,start); positive++; }
                rejected+=Conflicts(n);
            }
            Console.WriteLine("交替缺字：连续序列={0} 冲突与中断={1}",positive,rejected);
        }
    }
}
