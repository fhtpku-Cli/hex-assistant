using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Resources;
using System.Linq;
using System.Runtime.CompilerServices;

namespace HexAssistant {
    // 只编入构建工具，输入为当前目录数据和 Windows 字体，不接收任何画面。
    internal static class BuildTitles {
        static byte[] Pack(Dictionary<string,string> map) {
            using (var bytes=new MemoryStream()) {
                using (var gzip=new GZipStream(bytes,CompressionMode.Compress,true))
                using (var writer=new BinaryWriter(gzip)) {
                    writer.Write(map.Count);
                    foreach (var entry in map) {
                        var raw=new byte[2*entry.Key.Length];
                        Buffer.BlockCopy(entry.Key.ToCharArray(),0,raw,0,raw.Length);
                        writer.Write(entry.Key.Length);
                        writer.Write(raw);
                        writer.Write(entry.Value!=null);
                        if (entry.Value!=null) writer.Write(entry.Value);
                    }
                }
                return bytes.ToArray();
            }
        }

        static void Main(string[] args) {
            RuntimeHelpers.RunClassConstructor(typeof(RegionReader).TypeHandle);
            if (TitleTables.Sources.Count==0) throw new InvalidOperationException("字形生成函数未注册");
            int keys=0;
            using (var output=new ResourceWriter(args[0])) {
                foreach (var table in TitleTables.Sources) {
                    var map=table.Value();
                    keys+=map.Count;
                    output.AddResource(table.Key,Pack(map));
                }
                int large=0, buckets=0;
                // 限制同时存在的完整表数。写资源时仍由单线程按注册顺序处理。
                foreach (var table in TitleTables.Indexed.AsParallel().AsOrdered().WithDegreeOfParallelism(3).Select(source=> {
                    var map=source.Value(null);
                    var index=map.GroupBy(e=>TitleLookup.Bucket(e.Key)).ToDictionary(g=>g.Key,
                        g=>g.Any(e=>e.Value==null) ? null : String.Join("\0",g.Select(e=>e.Value).Distinct()));
                    return new { source.Key, Count=map.Count, Buckets=index.Count, Data=Pack(index) };
                })) {
                    output.AddResource(table.Key,table.Data);
                    large+=table.Count; buckets+=table.Buckets;
                }
                Console.WriteLine("大字索引表={0} 键={1} 分组={2}",TitleTables.Indexed.Count,large,buckets);
            }
            Console.WriteLine("预制字形表={0} 键={1} 字节={2}",TitleTables.Sources.Count,keys,new FileInfo(args[0]).Length);
        }
    }
}
