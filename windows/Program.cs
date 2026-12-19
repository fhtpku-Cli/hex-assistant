using System;
using System.Windows.Forms;
using System.Reflection;
[assembly:AssemblyTitle("Hex Assistant · 离线联调版")]
[assembly:AssemblyProduct("Hex Assistant")]
[assembly:AssemblyVersion("0.2.4.0")]
namespace HexAssistant {
    internal static class Program {
        [STAThread]
        public static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try {
#if CHECKS
                return Verify.Run(args);
#else
                if (args.Length==1 && args[0]=="--self-check") return OfflineDiagnostic.Run();
                if (args.Length!=0) return 2;
                using (Desktop host = new Desktop()) Application.Run(host);
                return 0;
#endif
            } catch (Exception ex) {
#if CHECKS
                Console.Error.WriteLine(ex);
#else
                if (args.Length==1 && args[0]=="--self-check") return 1;
                MessageBox.Show("离线演示无法启动。请确认使用 Windows 10/11 x64，并已安装简体中文光学字符识别。\n" + ex.GetBaseException().Message,
                    "Hex Assistant", MessageBoxButtons.OK, MessageBoxIcon.Warning);
#endif
                return 1;
            }
        }
    }
}
