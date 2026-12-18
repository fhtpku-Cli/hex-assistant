using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HexAssistant {
    // 标准输入仅含历史接口。上一局和首次可见的三张候选均由测试注入，时间差沿用历史采样。
    internal static class OpeningStream {
        static void Expect(bool condition, string reason) {
            if (!condition) throw new InvalidOperationException("加载回放："+reason);
        }

        internal static int Run() {
            Console.InputEncoding=new System.Text.UTF8Encoding(false);
            const string names="火上浇油|循环往复|坦克引擎";
            long now=0, origin=-1, first=-1, shown=-1;
            int loadingCount=0, frames=0, accepted=0;
            using (var owner=new TestOwner { FormBorderStyle=FormBorderStyle.None, Opacity=0,
                StartPosition=FormStartPosition.Manual, ShowInTaskbar=false, Bounds=new Rectangle(-24000,-23000,1280,720) })
            using (var cards=RegionReaderChecks.Draw(960,380,32,false,"选择强化",names,"刷新2次|刷新1次|刷新0次",""))
            using (var zero=RegionReaderChecks.Draw(360,100,24,false,"已选强化0"))
            using (var one=RegionReaderChecks.Draw(640,210,32,false,"已选强化1","吞噬灵魂"))
            using (var previous=SessionChecks.Compose(owner.ClientSize,cards,one))
            using (var opening=SessionChecks.Compose(owner.ClientSize,cards,zero)) {
                Expect(!SystemInformation.VirtualScreen.IntersectsWith(owner.Bounds),"只允许离屏验证");
                owner.Show();
                using (var host=new SessionHost(owner,null,()=>now)) {
                    for (int i=0;i<2;i++) {
                        now+=100;
                        Expect(host.SubmitTimed(SessionChecks.TimedSample(400,9),previous,1,now,now),"前局初始化");
                        SessionChecks.Drain(host);
                    }
                    Expect(host.Visible,"前局需已展示");
                    string line;
                    while ((line=Console.ReadLine())!=null) {
                        int cut=line.IndexOf((char)9);
                        long t;
                        if (cut<1 || !long.TryParse(line.Substring(0,cut),out t) || t<0) return 1;
                        if (origin<0) origin=t;
                        now=45200+(t-origin);
                        string json=line.Substring(cut+1);
                        bool loading; double seconds;
                        var p=PlayerParser.Parse(json,"history",true,out seconds,out loading);
                        Expect(p!=null && seconds>=0,"响应无效");
                        if (loading && frames==0) {
                            loadingCount++;
                            Expect(!host.SubmitTimed(json,null,0,now,-1) && !host.Visible && host.Current==null && !host.Busy,
                                "无画面时不得显示或排队");
                            continue;
                        }
                        if (first<0) first=now;
                        frames++;
                        if (host.SubmitTimed(json,opening,1,now,now)) accepted++;
                        SessionChecks.Drain(host);
                        if (host.Visible) {
                            Expect(frames>=2 && host.Current!=null && host.Current.Tips.Select(tip=>tip.Title).SequenceEqual(names.Split('|')),
                                "提前显示或候选错位");
                            if (shown<0) shown=now;
                        }
                    }
                }
                owner.Close();
            }
            Console.WriteLine("加载期无画面={0} 合成选卡帧={1} 接收={2} 首次展示的样本间隔毫秒={3}",
                loadingCount,frames,accepted,shown<0 ? -1 : shown-first);
            return loadingCount>=2 && accepted==frames && shown>=0 ? 0 : 1;
        }
    }
}