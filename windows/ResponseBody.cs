using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace HexAssistant {
    // 由后台读取者传入单次响应的正文流，调用后由这里关闭。长度是解码前的正文
    // 字节数，未知为 -1。提供方负责传输分帧和超时，关闭流应能打断挂起的读取。
    internal static class ResponseBody {
        const int ByteLimit = 3 * PlayerParser.Limit + 3;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);

        // 由调用者建立连接并负责请求超时。这里只接收已经返回的响应，不发起请求。
        internal static string Read(HttpWebResponse response,CancellationToken token) {
            if (response==null) return null;
            using (response) {
                if (response.StatusCode!=HttpStatusCode.OK || token.IsCancellationRequested ||
                    !String.IsNullOrEmpty(response.ContentEncoding)) return null;
                string transfer=response.Headers[HttpResponseHeader.TransferEncoding];
                bool chunks=String.Equals(transfer,"chunked",StringComparison.OrdinalIgnoreCase);
                // 不能用断开连接代替完整性证明，即便已读内容恰好能解析。
                if (chunks ? response.Headers[HttpResponseHeader.ContentLength]!=null :
                    transfer!=null || response.ContentLength<0) return null;
                return Read(response.GetResponseStream(),(int)response.StatusCode,
                    chunks ? -1 : response.ContentLength,token);
            }
        }

        internal static string Read(Stream body,int status,long length,CancellationToken token) {
            if (body==null) return null;
            try {
                using (body) {
                    if (status!=200 || length < -1 || length==0 || length>ByteLimit || token.IsCancellationRequested)
                        return null;
                    using (token.Register(() => {
                        try { body.Dispose(); }
                        catch (IOException) { }
                        catch (WebException) { }
                        catch (ObjectDisposedException) { }
                    })) {
                        var decoder=Utf8.GetDecoder();
                        var bytes=new byte[8192];
                        var chars=new char[Utf8.GetMaxCharCount(bytes.Length)];
                        var text=new StringBuilder(length<0 ? 4096 : (int)Math.Min(65536,length));
                        int total=0;
                        bool first=true;
                        while (!token.IsCancellationRequested) {
                            int remaining=(length<0 ? ByteLimit : (int)length)-total;
                            int count=body.Read(bytes,0,Math.Min(bytes.Length,remaining+1));
                            if (token.IsCancellationRequested || count>remaining || count<0) return null;
                            total+=count;
                            int n=decoder.GetChars(bytes,0,count,chars,0,count==0);
                            int skip=first && n>0 && chars[0]==(char)0xfeff ? 1 : 0;
                            if (n>0) first=false;
                            if (text.Length+n-skip>PlayerParser.Limit) return null;
                            text.Append(chars,skip,n-skip);
                            if (count==0) {
                                if (length>=0 && length!=total) return null;
                                string value=text.ToString();
                                return token.IsCancellationRequested || String.IsNullOrWhiteSpace(value) ? null : value;
                            }
                        }
                    }
                }
            } catch (DecoderFallbackException) { }
              catch (ObjectDisposedException) { }
              catch (IOException) { }
              catch (OperationCanceledException) { }
              catch (WebException) { }
            return null;
        }
    }
}
