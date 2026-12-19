using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Resources;

namespace HexAssistant {
    // 构建器与识别器共用同一批整词生成函数。每张表单独压缩，识别时只解开所需字号。
    internal static class TitleTables {
        static readonly ResourceManager Embedded=typeof(TitleTables).Assembly.GetManifestResourceInfo("titles.resources")==null
            ? null : new ResourceManager("titles",typeof(TitleTables).Assembly);

#if BUILD_TITLES || CHECKS
        internal static readonly Dictionary<string,Func<Dictionary<string,string>>> Sources=
            new Dictionary<string,Func<Dictionary<string,string>>>();
#endif

        internal static Lazy<Dictionary<string,string>> Create(string kind,int px,Func<Dictionary<string,string>> render) {
            // 只预制窄卡涉及的字号。大字号或单独编译的检查程序仍可现场绘制。
            if (px>22) return new Lazy<Dictionary<string,string>>(render);
            string id=kind+"."+px.ToString(CultureInfo.InvariantCulture);
#if BUILD_TITLES || CHECKS
            Sources.Add(id,render);
#endif
            return new Lazy<Dictionary<string,string>>(()=>Embedded==null ? render() : Load(id));
        }

        internal static Dictionary<string,string> Load(string id) {
            var data=(byte[])Embedded.GetObject(id,CultureInfo.InvariantCulture);
            if (data==null) throw new InvalidDataException("未找到内嵌字形表 "+id);
            using (var bytes=new MemoryStream(data,false))
            using (var gzip=new GZipStream(bytes,CompressionMode.Decompress))
            using (var reader=new BinaryReader(gzip)) {
                int count=reader.ReadInt32();
                var map=new Dictionary<string,string>(count,StringComparer.Ordinal);
                for (int i=0;i<count;i++) {
                    // 键包含任意 16 位笔画组合，不能经过文本编码或替换孤立代理项。
                    int length=reader.ReadInt32();
                    var key=new char[length];
                    Buffer.BlockCopy(reader.ReadBytes(2*length),0,key,0,2*length);
                    map.Add(new string(key),reader.ReadBoolean() ? reader.ReadString() : null);
                }
                if (gzip.ReadByte()!=-1) throw new InvalidDataException("字形表尾部异常 "+id);
                return map;
            }
        }
    }
}
