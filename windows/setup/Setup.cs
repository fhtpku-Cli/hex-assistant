using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace HexAssistant.Setup {
    // 只接受内嵌程序。安装、替换和卸载都不执行目标目录中的程序。
    internal static class Setup {
        const string App = "HexAssistant.exe", Receipt = "receipt.txt";

        static void Require(bool ok, string message) {
            if (!ok) throw new IOException(message);
        }

        static void CheckPath(string path) {
            // 包括末级和祖先。缺失路径留给后续的独占创建处理。
            for (string p=Path.GetFullPath(path); p!=null; p=Path.GetDirectoryName(p)) {
                try {
                    Require((File.GetAttributes(p) & FileAttributes.ReparsePoint)==0,"不能使用重定向路径");
                } catch (FileNotFoundException) { } catch (DirectoryNotFoundException) { }
            }
        }

        // 同一版本号和大小无法区分用户替换、损坏的文件。摘要只用于避免误覆盖，不能证明来源。
        static string Record(string path, out Version version) {
            version=AssemblyName.GetAssemblyName(path).Version;
            using (var stream=File.OpenRead(path))
            using (var digest=SHA256.Create())
                return "HexAssistant/1\n"+App+"\n"+version+"\n"+Convert.ToBase64String(digest.ComputeHash(stream))+"\n";
        }

        static void RemoveEmpty(string path) {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
        }

        // Windows 允许运行中的映像被改名，却不允许删除。先获取写访问且不写入，
        // 持有至原文件离开安装位置，避免先改名再发现程序仍在运行。
        static FileStream Reserve(string app) {
            try { return File.Open(app,FileMode.Open,FileAccess.Write,FileShare.Read | FileShare.Delete); }
            catch (IOException e) { throw new IOException("请退出海克斯助手并解除文件占用后重试。",e); }
            catch (UnauthorizedAccessException e) { throw new IOException("请退出海克斯助手并检查安装目录写入权限。",e); }
        }

        static int Apply(string root, bool remove) {
            string target=Path.Combine(root,"HexAssistant");
            string app=Path.Combine(target,App), receipt=Path.Combine(target,Receipt);
            CheckPath(app); CheckPath(receipt);
            bool exists=Directory.Exists(target);
            bool installed=File.Exists(app) || File.Exists(receipt);
            if (!installed && remove) return 0;
            Version previous=null;
            string before=null;
            if (installed) {
                Require(File.Exists(app) && File.Exists(receipt),"目录内没有完整安装记录");
                before=Record(app,out previous);
                Require(File.ReadAllBytes(receipt).SequenceEqual(Encoding.UTF8.GetBytes(before)),"原程序或记录已变化");
            }

            string stage=Path.Combine(root,"stage-"+Guid.NewGuid().ToString("N"));
            string file=Path.Combine(stage,App), note=Path.Combine(stage,Receipt);
            string backup=Path.Combine(stage,"old.exe");
            Directory.CreateDirectory(stage);
            try {
                if (remove) {
                    using (Reserve(app)) File.Move(app,backup);
                    try { File.Move(receipt,note); }
                    catch (IOException) { File.Move(backup,app); return 3; }
                    catch { File.Move(backup,app); throw; }
                    File.Delete(backup);
                    RemoveEmpty(target);
                    return 0;
                }
                using (var body=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload"))
                using (var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    body.CopyTo(output); output.Flush(true);
                }
                Version version;
                string after=Record(file,out version);
                if (before==after) return 0;
                Require(!installed || version>previous,"不允许降级或同版替换");
                File.WriteAllText(note,after,new UTF8Encoding(false));
                if (!exists) { Directory.Move(stage,target); return 0; }

                if (!installed) {
                    // 卸载后目录可能留有个人文件。只新增两个固定名称，遇到同名冲突不覆盖。
                    File.Move(file,app);
                    try { File.Move(note,receipt); }
                    catch { File.Move(app,file); throw; }
                    return 0;
                }
                using (Reserve(app)) File.Replace(file,app,backup);
                try {
                    File.Replace(note,receipt,null);
                } catch (Exception failure) {
                    // 恢复失败时留住备份，绝不在 finally 中清除它。
                    File.Replace(backup,app,null);
                    if (failure is IOException) return 3;
                    throw;
                }
                File.Delete(backup);
                return 0;
            } finally {
                if (Directory.Exists(stage)) {
                    if (!File.Exists(backup)) { File.Delete(file); File.Delete(note); }
                    RemoveEmpty(stage);
                }
            }
        }

        public static int Main(string[] args) {
            if (args.Length!=1 || (args[0]!="--install" && args[0]!="--uninstall")) return 2;
            try {
                // 验收入口只使用本次试验的空白用户目录，禁止传入安装路径。
                var lab=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                Guid run=Guid.Empty;
                Require(lab.Name.StartsWith("lab-",StringComparison.Ordinal) &&
                    Guid.TryParseExact(lab.Name.Substring(4),"N",out run),"未找到安装试验目录");
                string root=Path.Combine(lab.FullName,"LocalAppData");
                Require(Directory.Exists(root),"未找到隔离目录");
                using (var gate=new System.Threading.Mutex(false,@"Local\HexSetup-"+run.ToString("N"))) {
                    Require(gate.WaitOne(0),"安装操作尚未完成");
                    try { return Apply(root,args[0]=="--uninstall"); } finally { gate.ReleaseMutex(); }
                }
            } catch (Exception error) {
                Console.WriteLine("操作未完成："+error.Message);
                return 1;
            }
        }
    }
}
