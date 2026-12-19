using System;
using System.Linq;
using System.Runtime.CompilerServices;

namespace HexAssistant {
    internal static class TitleTableChecks {
        // 单独运行，不让现场生成和加载影响首次展示的计时。
        internal static int Run() {
            RuntimeHelpers.RunClassConstructor(typeof(RegionReader).TypeHandle);
            int keys=0, ambiguous=0, binary=0;
            foreach (var entry in TitleTables.Sources) {
                var saved=TitleTables.Load(entry.Key);
                var original=entry.Value();
                if (saved.Count!=original.Count) throw new Exception("字形表条数改变 "+entry.Key);
                foreach (var item in original) {
                    string name;
                    if (!saved.TryGetValue(item.Key,out name) || name!=item.Value)
                        throw new Exception("整词或笔画发生变化 "+entry.Key);
                    if (name==null) ambiguous++;
                    if (item.Key.Any(Char.IsSurrogate)) binary++;
                    keys++;
                }
            }
            Console.WriteLine("字形表核对={0} 键={1} 歧义={2} 含代理码元={3}",TitleTables.Sources.Count,keys,ambiguous,binary);
            return keys>0 && ambiguous>0 && binary>0 ? 0 : 1;
        }
    }
}
