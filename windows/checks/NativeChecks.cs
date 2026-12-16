using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexAssistant {
    // 仅测试程序集构造：透明、非激活、完全位于所有显示器之外的自有宿主。
    internal sealed class TestOwner : Form {
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var p=base.CreateParams; p.ExStyle|=0x08000080; return p; }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Edges { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle, out Edges bounds);
        static void Require(bool x, string reason){if (!x) throw new InvalidOperationException(reason);}
        public static void Run(){
            using(var host=new TestOwner()){
                host.ShowInTaskbar=false; host.Opacity=0; host.FormBorderStyle=FormBorderStyle.None;
                host.StartPosition=FormStartPosition.Manual;
                host.Bounds=new Rectangle(-25000,-24000,1280,720);
                Require(!SystemInformation.VirtualScreen.IntersectsWith(host.Bounds),"not offscreen");
                host.Show();
                Require(!host.ContainsFocus && !host.Bounds.IntersectsWith(SystemInformation.VirtualScreen),"owner must remain off-screen");
                using(var overlay=new StripOverlay(host)){
                    for(int slot=0;slot<2;slot++){
                        var phase=slot==0?Phase.Cards:Phase.Shop;
                        var anchors=slot==0?new[]{new Rectangle(165,115,280,280),new Rectangle(500,115,280,280),new Rectangle(835,115,280,280)}:new[]{new Rectangle(160,100,700,460)};
                        var p=HexAssistant.Layout.Place(host.ClientRectangle,phase,anchors,1f);
                        var tips=Array.ConvertAll(anchors, a=>new Tip {Label="推荐",Title="千变者贾修",Reason="补双抗",Highlight=true});
                        var advice=new Advice{Tips=tips,Refresh=slot==0?"保留刷新机会":""};
                        overlay.Update(host.RectangleToScreen(host.ClientRectangle),p,advice,1f);
                        Rectangle area=p.Strips[0]; foreach(var strip in p.Strips)area=Rectangle.Union(area,strip);
                        if(!p.Summary.IsEmpty) area=Rectangle.Union(area,p.Summary);
                        for(int i=0;i<4;i++){
                            host.Location=new Point(-25000+121*i,-24000-67*i);
                            Edges r; Require(overlay.Visible && overlay.Handle!=IntPtr.Zero,"no attached overlay");
                            Require(GetWindowRect(overlay.Handle,out r),"cannot read own window");
                            var actual=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
                            Require(actual==host.RectangleToScreen(area),"move mismatch "+actual+" != "+host.RectangleToScreen(area));
                            Require(!host.ContainsFocus && !actual.IntersectsWith(SystemInformation.VirtualScreen),"unexpected focus or placement");
                        }
                        host.ClientSize=new Size(1281,721);
                        Require(!overlay.Visible,"old strips retained on resize");
                        host.ClientSize=new Size(1280,720);
                    }
                }
                host.Close();
            }
            Console.WriteLine("native: 8 offscreen positions and 2 resize hides passed");
        }
    }
}
