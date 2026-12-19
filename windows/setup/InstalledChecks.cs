using System;
using System.Reflection;
using System.Windows.Forms;

// 使用试验版本号及一份同版异内容样本。只从安装后的程序运行自绘输入和离屏窗口。
#if DIFFERENT
[assembly: AssemblyDescription("同版差异样本")]
#endif
#if OLD_BUILD
[assembly: AssemblyVersion("0.0.1.0")]
#else
[assembly: AssemblyVersion("0.0.2.0")]
#endif
namespace HexAssistant {
    static class InstalledChecks {
        [STAThread]
        static int Main() {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try {
                if (Console.IsOutputRedirected) Console.OutputEncoding = new System.Text.UTF8Encoding(false);
                if (typeof(InstalledChecks).Assembly.GetManifestResourceInfo("titles.resources")==null) return 2;
                int result = FontSceneChecks.ColdRecovery(720);
                if (result==0) result = InputLoopChecks.Run();
                return result == 0 ? SharedFlowChecks.Run(false) : result;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
