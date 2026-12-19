using System;
using System.Net;
using System.Net.Cache;
using System.Threading;

namespace HexAssistant {
    // 只编入检验程序。端口和资源固定来自本进程的测试服务，不接受地址参数。
    internal sealed class LocalRequest {
        readonly Uri endpoint;

        internal LocalRequest(LocalReplyServer server) {
            endpoint=new UriBuilder(Uri.UriSchemeHttp,"127.0.0.1",server.Port,"/sample").Uri;
        }

        internal string Read(CancellationToken token) {
            if (token.IsCancellationRequested) return null;
            var request=WebRequest.CreateHttp(endpoint);
            request.Method="GET";
            request.Proxy=null;
            request.AllowAutoRedirect=false;
            request.UseDefaultCredentials=false;
            request.KeepAlive=false;
            request.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            request.Timeout=request.ReadWriteTimeout=250;
            request.MaximumResponseHeadersLength=16;
            try {
                using (token.Register(request.Abort))
                    return ResponseBody.Read((HttpWebResponse)request.GetResponse(),token);
            } catch (WebException ex) {
                if (ex.Response!=null) ex.Response.Dispose();
                return null;
            }
        }
    }
}
