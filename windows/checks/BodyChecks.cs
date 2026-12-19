using System;
using System.IO;
using System.Text;
using System.Threading;

namespace HexAssistant {
    // ResponseBody.Read 的离线边界。只用自建短读流，不访问网络、文件、游戏或计时。
    internal static class BodyChecks {
        const int Limit = PlayerParser.Limit;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        static int checks;

        sealed class ProbeStream : Stream {
            readonly byte[] data;
            readonly int chunk;
            readonly int failAfter;
            int position;
            int reads;
            internal bool Disposed;
            internal Action<ProbeStream> AfterRead;

            internal ProbeStream(byte[] data, int chunk) : this(data, chunk, -1) { }

            internal ProbeStream(byte[] data, int chunk, int failAfter) {
                this.data = data;
                this.chunk = chunk;
                this.failAfter = failAfter;
            }

            public override bool CanRead { get { return !Disposed; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException("模拟响应流不可寻址"); } }
            public override long Position {
                get { throw new NotSupportedException("模拟响应流不可寻址"); }
                set { throw new NotSupportedException("模拟响应流不可寻址"); }
            }
            public override void Flush() { }

            public override int Read(byte[] buffer, int offset, int count) {
                if (Disposed) throw new ObjectDisposedException("ProbeStream");
                if (buffer == null) throw new ArgumentNullException("buffer");
                if (offset < 0 || count < 0 || offset > buffer.Length - count) throw new ArgumentOutOfRangeException();
                if (failAfter >= 0 && reads >= failAfter) throw new IOException("模拟响应流读取故障");
                if (count == 0 || position >= data.Length) return 0;
                int take = Math.Min(count, Math.Min(chunk, data.Length - position));
                Buffer.BlockCopy(data, position, buffer, offset, take);
                position += take;
                reads++;
                var after = AfterRead;
                if (after != null) after(this);
                return take;
            }

            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException("模拟响应流不可寻址"); }
            public override void SetLength(long value) { throw new NotSupportedException("模拟响应流不可写"); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException("模拟响应流不可写"); }

            protected override void Dispose(bool disposing) {
                Disposed = true;
                base.Dispose(disposing);
            }
        }

        static string Call(ProbeStream body, int status, long length, CancellationToken token, string label) {
            string got = null;
            Exception error = null;
            try { got = ResponseBody.Read(body, status, length, token); }
            catch (Exception ex) { error = ex; }
            bool disposed = body.Disposed;
            body.Dispose();
            if (error != null)
                throw new InvalidOperationException("响应体边界：" + label + " 抛出了 " + error.GetType().Name + "：" + error.Message);
            if (!disposed) throw new InvalidOperationException("响应体边界：" + label + " 返回后未释放输入流");
            return got;
        }

        static void Same(string expected, string actual, string label) {
            checks++;
            if (Object.Equals(expected, actual)) return;
            string want = expected == null ? "null" : expected.Length + " 个字符";
            string got = actual == null ? "null" : actual.Length + " 个字符";
            throw new InvalidOperationException("响应体边界：" + label + " 期望 " + want + "，实际 " + got);
        }

        static byte[] Bytes(string text) { return Utf8.GetBytes(text); }

        static byte[] WithBom(byte[] data) {
            byte[] result = new byte[data.Length + 3];
            result[0] = 0xEF; result[1] = 0xBB; result[2] = 0xBF;
            Buffer.BlockCopy(data, 0, result, 3, data.Length);
            return result;
        }

        static string Accept(string label, byte[] data, long length, int chunk, string expected) {
            string got = Call(new ProbeStream(data, chunk), 200, length, CancellationToken.None, label);
            Same(expected, got, label);
            return got;
        }

        static void Reject(string label, byte[] data, long length, int chunk) {
            string got = Call(new ProbeStream(data, chunk), 200, length, CancellationToken.None, label);
            Same(null, got, label);
        }

        internal static void Run() {
            checks = 0;
            string sample = "中文：\U00010000\U0001F600\U0010FFFF，é";
            byte[] sampleBytes = Bytes(sample);
            Accept("UTF-8 单字节短分片", sampleBytes, sampleBytes.Length, 1, sample);
            Accept("UTF-8 两字节短分片未知长度", sampleBytes, -1, 2, sample);
            Accept("UTF-8 三字节短分片", sampleBytes, sampleBytes.Length, 3, sample);
            Accept("UTF-8 五字节短分片未知长度", sampleBytes, -1, 5, sample);

            // 依次跨过二、三、四字节 UTF-8 边界，并覆盖 UTF-16 代理对的最小和最大标量值。
            string edges = "\u0080\u07FF\u0800\uD7FF\uE000\U00010000\U0001F600\U0010FFFF";
            byte[] edgeBytes = Bytes(edges);
            for (int chunk = 1; chunk <= 7; chunk++)
                Accept("UTF-8 边界短分片 " + chunk, edgeBytes, edgeBytes.Length, chunk, edges);

            string brokenJson = "  {\"未闭合\": [中文,\U0001F600,]  ";
            Accept("不做 JSON 解析且不修剪空白", Bytes(brokenJson), -1, 3, brokenJson);

            Reject("空响应定长", new byte[0], 0, 4);
            Reject("空响应未知长度", new byte[0], -1, 4);
            string[] spaces = new string[] { " ", "\t\r\n", "\u3000", "\u00A0" };
            for (int i = 0; i < spaces.Length; i++)
                Reject("纯空白 " + (i + 1), Bytes(spaces[i]), Bytes(spaces[i]).Length, 1);

            byte[] bomOnly = new byte[] { 0xEF, 0xBB, 0xBF };
            Reject("只有 BOM", bomOnly, 3, 1);
            byte[] bomSpaces = WithBom(Bytes(" \t"));
            Reject("BOM 后只有空白", bomSpaces, bomSpaces.Length, 1);

            string bomText = "甲\U0001F600乙";
            byte[] bomData = WithBom(Bytes(bomText));
            Accept("开头 BOM 单字节短分片", bomData, bomData.Length, 1, bomText);
            Accept("开头 BOM 未知长度", bomData, -1, 2, bomText);
            Accept("非开头 BOM 字符保留", Bytes("甲\uFEFF乙"), Bytes("甲\uFEFF乙").Length, 1, "甲\uFEFF乙");
            Reject("BOM 后坏码", new byte[] { 0xEF, 0xBB, 0xBF, 0xFF }, 4, 2);
            Reject("BOM 响应声明长度少一", bomData, bomData.Length - 1, 2);
            Reject("BOM 响应声明长度多一", bomData, bomData.Length + 1, 2);

            byte[][] invalid = new byte[][] {
                new byte[] { 0x80 },
                new byte[] { 0xFF },
                new byte[] { 0xC0, 0xAF },
                new byte[] { 0xE0, 0x80, 0x80 },
                new byte[] { 0xF0, 0x80, 0x80, 0xAF },
                new byte[] { 0xC2 },
                new byte[] { 0xE4, 0xB8 },
                new byte[] { 0xF0, 0x9F, 0x98 },
                new byte[] { 0xE4, 0xB8, 0x2D },
                new byte[] { 0xF0, 0x9F, 0x98, 0x41 },
                new byte[] { 0xED, 0xA0, 0x80 },
                new byte[] { 0xED, 0xBF, 0xBF },
                new byte[] { 0xF4, 0x90, 0x80, 0x80 },
                new byte[] { 0xF5, 0x80, 0x80, 0x80 },
                new byte[] { 0x61, 0x80 },
                new byte[] { 0xEF, 0xBB },
                new byte[] { 0xEF, 0xBB, 0x41 },
                new byte[] { 0xE0, 0x9F, 0xBF },
                new byte[] { 0xF0, 0x8F, 0xBF, 0xBF }
            };
            string[] invalidNames = new string[] {
                "孤立续字节", "非法首字节 FF", "过长二字节", "过长三字节", "过长四字节",
                "二字节截断", "三字节截断", "四字节截断", "三字节坏续字节", "四字节坏续字节",
                "UTF-8 编码的 D800", "UTF-8 编码的 DFFF", "超过 U+10FFFF", "非法 F5 首字节",
                "有效字符后的孤立续字节", "截断 BOM", "损坏 BOM 前缀", "三字节过长边界", "四字节过长边界"
            };
            for (int i = 0; i < invalid.Length; i++) {
                Reject("坏码 " + invalidNames[i] + " 定长", invalid[i], invalid[i].Length, 1);
                Reject("坏码 " + invalidNames[i] + " 未知长度", invalid[i], -1, 2);
            }

            byte[] partial = new byte[] { 0x61, 0xE4, 0xB8 };
            Reject("末字截断定长", partial, partial.Length, 1);
            Reject("末字截断未知长度", partial, -1, 1);
            byte[] six = Bytes("abcXYZ");
            Reject("声明长度短于实际但前缀合法", six, 3, 2);
            Reject("声明长度长于实际", six, 7, 2);
            Reject("声明长度为零但实际非空", six, 0, 2);
            Reject("非法负声明长度", six, -2, 2);
            Reject("极大声明长度", six, long.MaxValue, 2);

            int[] badStatuses = new int[] { 0, 199, 201, 204, 301, 404, 500 };
            byte[] ok = Bytes("ok");
            for (int i = 0; i < badStatuses.Length; i++) {
                string label = "非 200 状态 " + badStatuses[i];
                string got = Call(new ProbeStream(ok, 1), badStatuses[i], ok.Length, CancellationToken.None, label);
                Same(null, got, label);
            }

            using (var canceled = new CancellationTokenSource()) {
                canceled.Cancel();
                string got = Call(new ProbeStream(sampleBytes, 1), 200, -1, canceled.Token, "调用前已取消");
                Same(null, got, "调用前已取消");
            }
            using (var canceled = new CancellationTokenSource()) {
                var body = new ProbeStream(Bytes("中文\U0001F600"), 1);
                body.AfterRead = delegate(ProbeStream stream) { canceled.Cancel(); };
                string got = Call(body, 200, -1, canceled.Token, "读取途中取消");
                Same(null, got, "读取途中取消");
            }

            byte[] failing = Bytes("0123456789");
            string gotBefore = Call(new ProbeStream(failing, 2, 0), 200, failing.Length, CancellationToken.None, "首次读取异常");
            Same(null, gotBefore, "首次读取异常");
            string gotMiddle = Call(new ProbeStream(failing, 2, 1), 200, -1, CancellationToken.None, "读取途中异常");
            Same(null, gotMiddle, "读取途中异常");
            byte[] failingBom = WithBom(failing);
            string gotBom = Call(new ProbeStream(failingBom, 1, 1), 200, failingBom.Length, CancellationToken.None, "BOM 后读取异常");
            Same(null, gotBom, "BOM 后读取异常");

            // 与 PlayerParser.Parse 的 string.Length 同口径：代理对在 .NET 字符串中占两个 char。
            string atLimit = new string('a', Limit);
            byte[] atLimitBytes = Bytes(atLimit);
            Accept("ASCII 恰好达到字符上限", atLimitBytes, -1, 65536, atLimit);
            string overLimit = new string('a', Limit + 1);
            Reject("ASCII 超过字符上限一个", Bytes(overLimit), -1, 65536);
            byte[] withBomAtLimit = WithBom(atLimitBytes);
            Accept("BOM 不计入字符上限", withBomAtLimit, -1, 65536, atLimit);
            Reject("BOM 加超限正文", WithBom(Bytes(overLimit)), -1, 65536);

            string chineseAt = new string('中', Limit);
            byte[] chineseAtBytes = Bytes(chineseAt);
            Accept("中文恰好达到字符上限", chineseAtBytes, -1, 65536, chineseAt);
            byte[] chineseBomAt = WithBom(chineseAtBytes);
            Accept("BOM 加中文达到字节与字符双重边界", chineseBomAt, chineseBomAt.Length, 65536, chineseAt);
            Reject("中文超过字符上限一个", Bytes(new string('中', Limit + 1)), -1, 65536);
            string chineseOverBytes = new string('中', Limit / 2 + 1);
            byte[] chineseOverBytesData = Bytes(chineseOverBytes);
            if (chineseOverBytesData.Length <= Limit) throw new InvalidOperationException("测试准备错误：多字节样例不足 1 MiB");
            Accept("字节数超过 1 MiB 但字符数未超限", chineseOverBytesData, -1, 16384, chineseOverBytes);

            string pairAt = new string('a', Limit - 2) + "\U0001F600";
            string pairOver = new string('a', Limit - 1) + "\U0001F600";
            Accept("代理对恰好落在字符上限", Bytes(pairAt), -1, 65536, pairAt);
            Reject("代理对令字符上限超过一个", Bytes(pairOver), -1, 65536);

            using (var memory = new MemoryStream(Bytes(sample))) {
                string memGot = null;
                Exception memError = null;
                try { memGot = ResponseBody.Read(memory, 200, memory.Length, CancellationToken.None); }
                catch (Exception ex) { memError = ex; }
                bool open = memory.CanRead;
                if (memError != null) throw new InvalidOperationException("响应体边界：MemoryStream 抛出了 " + memError.GetType().Name + "：" + memError.Message);
                Same(sample, memGot, "MemoryStream 正常读取");
                checks++;
                if (open) throw new InvalidOperationException("响应体边界：MemoryStream 返回后未释放输入流");
            }

            Console.WriteLine("响应体边界：" + checks + " 项通过（含短分片、严格 UTF-8、字符上限、长度与取消、流释放）");
        }
    }
}
