using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Resources;

namespace HexAssistant {
    // 大字只内嵌候选索引。即使某组只有一个名字，也必须按原排版核对完整笔画。
    internal sealed class TitleLookup {
        readonly Dictionary<string,string> entries;
        readonly Func<ISet<string>,Dictionary<string,string>> render;
        readonly HashSet<string> loaded;
        readonly Dictionary<string,string> exact;

        internal TitleLookup(Dictionary<string,string> entries, Func<ISet<string>,Dictionary<string,string>> render=null) {
            this.entries=entries;
            this.render=render;
            if (render!=null) {
                loaded=new HashSet<string>();
                exact=new Dictionary<string,string>();
            }
        }

        internal static string Bucket(string key) {
            return key.Substring(0,2)+key[key.Length/3]+key[key.Length*2/3];
        }

        internal bool TryGetValue(string key,out string name) {
            if (render==null) return entries.TryGetValue(key,out name);
            name=null;
            string bucket=Bucket(key), names;
            if (!entries.TryGetValue(bucket,out names)) return false;
            lock (loaded) {
                if (!loaded.Contains(bucket)) {
                    // 同形异名项没有唯一名字，须重绘原词表，保留歧义。
                    var words=render(names==null ? null : new HashSet<string>(names.Split('\0')));
                    // 其他字体还会画出属于别组的键。丢弃这些键，既不重复缓存也不跨组确认。
                    foreach (var word in words)
                        if (Bucket(word.Key)==bucket) exact[word.Key]=word.Value;
                    loaded.Add(bucket);
                }
                return exact.TryGetValue(key,out name);
            }
        }
    }

    // 构建器与识别器共用同一批整词生成函数。每张表单独压缩，识别时只解开所需字号。
    internal static class TitleTables {
        static readonly ResourceManager Embedded=typeof(TitleTables).Assembly.GetManifestResourceInfo("titles.resources")==null
            ? null : new ResourceManager("titles",typeof(TitleTables).Assembly);

#if BUILD_TITLES || CHECKS
        internal static readonly Dictionary<string,Func<Dictionary<string,string>>> Sources=
            new Dictionary<string,Func<Dictionary<string,string>>>();
        internal static readonly Dictionary<string,Func<ISet<string>,Dictionary<string,string>>> Indexed=
            new Dictionary<string,Func<ISet<string>,Dictionary<string,string>>>();
#endif

        internal static Lazy<TitleLookup> Match(string kind,int px,Func<ISet<string>,Dictionary<string,string>> render) {
            if (px<=22) {
                var full=Create(kind,px,()=>render(null));
                return new Lazy<TitleLookup>(()=>new TitleLookup(full.Value));
            }
            string id="index."+kind+"."+px.ToString(CultureInfo.InvariantCulture);
#if BUILD_TITLES || CHECKS
            Indexed.Add(id,render);
#endif
            return new Lazy<TitleLookup>(()=>Embedded==null ? new TitleLookup(render(null)) : new TitleLookup(Load(id),render));
        }

        internal static Lazy<Dictionary<string,string>> Create(string kind,int px,Func<Dictionary<string,string>> render) {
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
