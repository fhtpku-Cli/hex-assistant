using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace HexAssistant {
    public sealed class TitleReader {
        private static readonly string[] Names = {
            "吞噬灵魂", "火上浇油", "循环往复", "星界躯体",
            "黎明使者的坚决", "不动如山", "面包和黄油", "坦克引擎"
        };
        public static string[] Vocabulary { get { return (string[])Names.Clone(); } }

        // 系统内置 csc 无法将分散的 WinMetadata 与 GAC 引用的 Windows.winmd 统一。
        // 只在初始化时解析 WinRT 接口；语言包缺失时保持静默。
        private readonly object engine, bgra, ignore;
        private readonly MethodInfo asBuffer, createBitmap, recognize, asTask;
        private readonly PropertyInfo text, result;

        private static Type Win(string name) {
            return Type.GetType(name + ", Windows.Foundation, ContentType=WindowsRuntime", true);
        }

        public TitleReader() {
            try {
                var rt = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
                var language = Activator.CreateInstance(Win("Windows.Globalization.Language"), "zh-Hans-CN");
                var ocr = Win("Windows.Media.Ocr.OcrEngine");
                var output = Win("Windows.Media.Ocr.OcrResult");
                recognize = ocr.GetMethod("RecognizeAsync");
                text = output.GetProperty("Text");
                bgra = Enum.Parse(Win("Windows.Graphics.Imaging.BitmapPixelFormat"), "Bgra8");
                ignore = Enum.Parse(Win("Windows.Graphics.Imaging.BitmapAlphaMode"), "Ignore");
                createBitmap = Win("Windows.Graphics.Imaging.SoftwareBitmap").GetMethods()
                    .Single(m => m.Name == "CreateCopyFromBuffer" && m.GetParameters().Length == 5);
                asBuffer = rt.GetType("System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions")
                    .GetMethod("AsBuffer", new[] { typeof(byte[]) });
                asTask = rt.GetType("System.WindowsRuntimeSystemExtensions").GetMethods()
                    .Single(m => m.Name == "AsTask" && m.GetGenericArguments().Length == 1 &&
                        m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1")
                    .MakeGenericMethod(output);
                result = asTask.ReturnType.GetProperty("Result");
                engine = ocr.GetMethod("TryCreateFromLanguage").Invoke(null, new[] { language });
            } catch (Exception) { engine = null; }
        }

        public bool Available { get { return engine != null; } }

        public string Read(Bitmap title) {
            try {
                if (engine == null || title == null || title.Width > 1024 || title.Height > 256) return "";
                string hit = Match(title);
                if (hit.Length != 0) return hit;
                hit = Retry(title, title.Height * 2, false);
                if (hit.Length != 0) return hit;
                // 同一行字的笔画经重采样后有所不同，任一档精确命中便停止。
                foreach (int height in new[] { 72, 48, 55 }) {
                    hit = Retry(title, height, true);
                    if (hit.Length != 0) return hit;
                }
                return "";
            } catch (Exception) { return ""; }
        }

        private string Match(Bitmap image) {
            int w = image.Width, h = image.Height;
            var bytes = new byte[w * h * 4];
            var bits = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), bytes, y * w * 4, w * 4);
            } finally { image.UnlockBits(bits); }

            var buffer = asBuffer.Invoke(null, new object[] { bytes });
            using (var bitmap = (IDisposable)createBitmap.Invoke(null, new[] { buffer, bgra, w, h, ignore })) {
                var operation = recognize.Invoke(engine, new object[] { bitmap });
                var task = (Task)asTask.Invoke(null, new[] { operation });
                task.GetAwaiter().GetResult();
                string raw = (string)text.GetValue(result.GetValue(task));
                string name = new string(raw.Where(c => !char.IsWhiteSpace(c)).ToArray());
                return Array.IndexOf(Names, name) >= 0 ? name : "";
            }
        }

        private string Retry(Bitmap title, int height, bool normalize) {
            int width = Math.Max(1, (int)Math.Round(title.Width * (double)height / title.Height));
            int pad = normalize ? 16 : 0;
            if (width + pad * 2 > 4096) return "";
            using (var scaled = new Bitmap(width + pad * 2, height + pad * 2)) {
                using (var g = Graphics.FromImage(scaled))
                using (var attr = new ImageAttributes()) {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    if (normalize) {
                        // 深底浅字转白底深字，保留原始像素中的字形。
                        var matrix = new ColorMatrix();
                        matrix.Matrix00 = matrix.Matrix11 = matrix.Matrix22 = -1.4f;
                        matrix.Matrix40 = matrix.Matrix41 = matrix.Matrix42 = 1.2f;
                        attr.SetColorMatrix(matrix);
                        g.Clear(Color.White);
                    }
                    g.DrawImage(title, new Rectangle(pad, pad, width, height), 0, 0,
                        title.Width, title.Height, GraphicsUnit.Pixel, attr);
                }
                return Match(scaled);
            }
        }
    }
}
