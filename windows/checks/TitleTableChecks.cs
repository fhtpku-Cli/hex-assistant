using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace HexAssistant {
    internal static class TitleTableChecks {
        // 当前目录没有大字歧义，人工构造两个组，验证整表回退和缓存隔离。
        static void CheckAmbiguity() {
            string left="abCDefghijkl", right="abCDEfghijkl", name;
            var index=new Dictionary<string,string> { { TitleLookup.Bucket(left),"甲" }, { TitleLookup.Bucket(right),null } };
            int calls=0;
            var lookup=new TitleLookup(index,selected=> {
                calls++;
                return new Dictionary<string,string> { { left,"甲" }, { right,selected==null ? null : "甲" } };
            });
            if (!lookup.TryGetValue(left,out name) || name!="甲" || !lookup.TryGetValue(right,out name) || name!=null ||
                !lookup.TryGetValue(left,out name) || name!="甲" || calls!=2) throw new Exception("跨组误认或歧义丢失");
        }

        // 大字全量对照原词表；每张表另选碰撞最多的一组，真实重绘并改动未参与分组的笔画。
        internal static int Large() {
            RuntimeHelpers.RunClassConstructor(typeof(RegionReader).TypeHandle);
            CheckAmbiguity();
            int total=0, hits=0, mutants=0, ties=0;
            foreach (var entry in TitleTables.Indexed) {
                var index=TitleTables.Load(entry.Key);
                var all=entry.Value(null);
                var groups=all.GroupBy(p=>TitleLookup.Bucket(p.Key)).ToArray();
                if (groups.Length!=index.Count) throw new Exception("分组数改变 "+entry.Key);
                foreach (var group in groups) {
                    string names=index[group.Key];
                    if (group.Any(p=>p.Value==null)) {
                        if (names!=null) throw new Exception("歧义被覆盖 "+entry.Key);
                    } else if (names==null || !new HashSet<string>(names.Split('\0')).SetEquals(group.Select(p=>p.Value)))
                        throw new Exception("索引遗漏或多出候选 "+entry.Key);
                    total+=group.Count();
                }
                var lookup=new TitleLookup(index,entry.Value);
                var largest=groups.OrderByDescending(g=>g.Select(p=>p.Value).Distinct().Count()).First();
                foreach (var item in largest.Concat(all.Where(p=>p.Value==null)).Concat(all.Take(2)).Distinct()) {
                    string result;
                    if (!lookup.TryGetValue(item.Key,out result) || result!=item.Value) throw new Exception("重绘不一致 "+entry.Key);
                    if (item.Value==null) ties++;
                    hits++;
                    var altered=item.Key.ToCharArray();
                    altered[2]^=(char)1;
                    string wrong=new string(altered);
                    if (TitleLookup.Bucket(wrong)!=TitleLookup.Bucket(item.Key) || all.ContainsKey(wrong)) throw new Exception("反例失效 "+entry.Key);
                    if (lookup.TryGetValue(wrong,out result) || result!=null) throw new Exception("局部相同即误认 "+entry.Key);
                    mutants++;
                }
            }
            Console.WriteLine("大字索引核对={0} 全部键={1} 重绘={2} 歧义={3} 改动笔画拒绝={4}",TitleTables.Indexed.Count,total,hits,ties,mutants);
            return total>0 && hits==mutants ? 0 : 1;
        }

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
