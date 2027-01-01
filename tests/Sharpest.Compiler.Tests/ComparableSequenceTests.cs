using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ComparableSequenceTests
{
    private const string Row = "struct Row:IComparable<Row>{public int Key,Tag;public readonly int CompareTo(Row other)=>Key<other.Key?int.MinValue:Key>other.Key?int.MaxValue:0;}";
    private static string Source(string body, string types = Row, string members = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";
    private static readonly string MutatingSource = Source("Span<Row> data=stackalloc Row[]{new(){Key=7,Tag=77},new(){Key=1,Tag=11},new(){Key=3,Tag=33}};data.Sort();Row needle=new(){Key=3,Tag=300};if(data.BinarySearch(needle)!=1||needle.Tag!=300)return 1;return data[0].Tag==11&&data[1].Tag==33&&data[2].Tag==77?7:0;","struct Row:IComparable<Row>{public int Key,Tag;public int CompareTo(Row other){int result=Key<other.Key?-1:Key>other.Key?1:0;Tag=999;other.Tag=888;return result;}}");
    private static readonly string StatefulSource = Source("""
        Span<Key> data=stackalloc Key[7];for(int i=0;i<7;i++)data[i]=new(){Value=6-i};
        data.Sort();for(int i=0;i<7;i++)if(data[i].Value!=i||data[i].Calls!=0)return 1;
        Key needle=new(){Value=6};ReadOnlySpan<Key> read=data;
        if(read.BinarySearch(needle)!=6||needle.Calls!=0)return 2;
        List<Key> list=new(8);for(int i=0;i<7;i++)list.Add(new(){Value=i});
        if(list.BinarySearch(needle)!=6)return 3;
        for(int i=0;i<7;i++)if(data[i].Calls!=0||list[i].Calls!=0)return 4;
        return 7;
        """, "struct Key:IComparable<Key>{public int Value,Calls;public int CompareTo(Key other){Calls++;int result=Value<other.Value?-1:Value>other.Value?1:0;if(Calls==2){int[] buffer=new int[1];buffer[0]=result;return buffer[0];}return result;}}");

    public static IEnumerable<object[]> Values()
    {
        yield return ["row",Source("Span<Row> data=stackalloc Row[]{new(){Key=7,Tag=77},new(){Key=1,Tag=11},new(){Key=3,Tag=33}};data.Sort();ReadOnlySpan<Row> read=data;return data[0].Tag==11&&data[1].Tag==33&&data[2].Tag==77&&data.BinarySearch(comparable:new Row{Key=3})==1&&read.BinarySearch(new Row{Key=5})==~2?7:0;"),0];
        yield return ["descending",Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=7},new(){Key=3}};data.Sort();List<Row> list=new(8){new(){Key=1},new(){Key=7},new(){Key=3}};list.Sort();return data[0].Key==7&&data[2].Key==1&&data.BinarySearch(new Row{Key=5})==~1&&list.BinarySearch(item:new Row{Key=3})==1&&list.BinarySearch(new Row{Key=9})==~0?7:0;","struct Row:IComparable<Row>{public int Key;public readonly int CompareTo(Row other)=>Key>other.Key?int.MinValue:Key<other.Key?int.MaxValue:0;}"),1];
        yield return ["wide",Source("Span<Wide> data=stackalloc Wide[]{new(){Key=7,Tag=77},new(){Key=1,Tag=11},new(){Key=3,Tag=33}};data.Sort();return data[0].Tag==11&&data[1].Tag==33&&data[2].Tag==77&&data.BinarySearch(new Wide{Key=3})==1?7:0;","struct Wide:IComparable<Wide>{public long Key,Tag,A,B,C,D,E,F;public readonly int CompareTo(Wide other)=>Key<other.Key?-1:Key>other.Key?1:0;}"),0];
        yield return ["nullable_fields",Source("List<Row> data=new(8){new(){Key=7,Tag=77},new(){Key=null,Tag=0},new(){Key=3,Tag=33}};data.Sort();return !data[0].Key.HasValue&&data[1].Tag==33&&data[2].Tag==77&&data.BinarySearch(new Row{Key=5})==~2?7:0;","struct Row:IComparable<Row>{public int? Key;public long Tag;public readonly int CompareTo(Row other)=>!Key.HasValue?other.Key.HasValue?-1:0:!other.Key.HasValue?1:Key.Value<other.Key.Value?-1:Key.Value>other.Key.Value?1:0;}"),1];
        yield return ["record",Source("List<Row> data=new(){new(7,77),new(1,11),new(3,33)};data.Sort();return data[0].Tag==11&&data[2].Tag==77&&data.BinarySearch(new Row(3,0))==1?7:0;","readonly record struct Row(int Key,int Tag):IComparable<Row>{public int CompareTo(Row other)=>Key<other.Key?-1:Key>other.Key?1:0;}"),1];
        yield return ["generic_type",Source("Span<Key<bool>> data=stackalloc Key<bool>[]{new(){Value=7},new(){Value=1},new(){Value=3}};data.Sort();return data[0].Value==1&&data.BinarySearch(new Key<bool>{Value=3})==1?7:0;","struct Key<T>:IComparable<Key<T>>{public int Value;public readonly int CompareTo(Key<T> other)=>Value<other.Value?-1:Value>other.Value?1:0;}"),0];
        yield return ["generic_method",Source("Span<Row> data=stackalloc Row[]{new(){Key=7},new(){Key=1},new(){Key=3}};return OrderAndFind(data,new Row{Key=3})==1&&data[0].Key==1?7:0;",members:"static int OrderAndFind<T>(Span<T> data,T value)where T:unmanaged,IComparable<T>{data.Sort();return data.BinarySearch(value);}"),0];
        yield return ["inherited_interface",Source("Span<Row> data=stackalloc Row[]{new(){Key=7},new(){Key=1},new(){Key=3}};data.Sort();return data.BinarySearch(new Row{Key=3})==1?7:0;","interface IOrder<T>:IComparable<T>{}struct Row:IOrder<Row>{public int Key;public readonly int CompareTo(Row other)=>Key<other.Key?-1:Key>other.Key?1:0;}"),0];
        yield return ["overloaded_compare_to",Source("Span<Row> data=stackalloc Row[]{new(){Key=7},new(){Key=1},new(){Key=3}};data.Sort();return data[0].Key==1&&data.BinarySearch(new Row{Key=3})==1?7:0;","struct Row:IComparable<Row>{public int Key;public readonly int CompareTo(long other)=>1;public readonly int CompareTo(Row other)=>Key<other.Key?-1:Key>other.Key?1:0;}"),0];
        yield return ["custom_override",Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=7},new(){Key=3}};Reverse reverse=default;data.Sort(reverse);if(data[0].Key!=7||data.BinarySearch(new Row{Key=3},reverse)!=1)return 1;data.Sort();return data[0].Key==1&&data.BinarySearch(new Row{Key=3})==1?7:0;",Row+"struct Reverse:IComparer<Row>{public readonly int Compare(Row x,Row y)=>x.Key>y.Key?-1:x.Key<y.Key?1:0;}"),0];
        yield return ["empty_and_single_sort",Source("Span<Row>.Empty.Sort();Span<Row> single=stackalloc Row[1];single.Sort();int calls=0;int index=ReadOnlySpan<Row>.Empty.BinarySearch(Next(ref calls));return calls==1&&index==~0?7:0;","struct Row:IComparable<Row>{public int CompareTo(Row other){int zero=0;return 1/zero;}}","static Row Next(ref int calls){calls++;return default;}"),0];
        yield return ["evaluation_order",Source("Span<Row> data=stackalloc Row[]{new(){Key=1},new(){Key=3},new(){Key=7}};int trace=0;int index=Input(data,ref trace).BinarySearch(Needle(ref trace));return index==1&&trace==12?7:0;",members:"static ReadOnlySpan<Row> Input(ReadOnlySpan<Row> data,ref int trace){trace=trace*10+1;return data;}static Row Needle(ref int trace){trace=trace*10+2;return new(){Key=3};}"),0];
        yield return ["prefix_and_permissions",Source("Holder holder=new(){Values=new(9){new(){Key=7},new(){Key=1},new(){Key=3},new(){Key=99}}};holder.Values.RemoveAt(3);holder.Values.Sort();int result=Find(in holder.Values);List<Row> moved=holder.Values;return result==1&&moved.Count==3&&moved.Capacity==9&&moved.BinarySearch(new Row{Key=99})==~3?7:0;",Row+"struct Holder{public List<Row> Values;}","static int Find(in List<Row> list)=>list.BinarySearch(new Row{Key=3});"),1];
        yield return ["slice",Source("Row[] data=[new(){Key=99},new(){Key=7},new(){Key=1},new(){Key=3},new(){Key=88}];data.AsSpan(1,3).Sort();return data[0].Key==99&&data[4].Key==88&&data.AsSpan(1,3).BinarySearch(new Row{Key=3})==1?7:0;"),1];
        yield return ["zero_size",Source("Span<Unit> data=stackalloc Unit[33];data.Sort();int found=data.BinarySearch(default(Unit));return found>=0&&found<33&&ReadOnlySpan<Unit>.Empty.BinarySearch(default(Unit))==~0?7:0;","struct Unit:IComparable<Unit>{public readonly int CompareTo(Unit other)=>0;}"),0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Comparable_values_match_common_csharp_results(string name,string source,int allocations)
    {
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,$"{name}: {string.Join("\n",compilation.Diagnostics)}");
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        Assert.Equal(0,result.ReallocationCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("Span<Row> data=stackalloc Row[1];data.Sort();","struct Row{public int CompareTo(Row other)=>0;}","SHP3045")]
    [InlineData("List<Row> data=new();return data.BinarySearch(default(Row));","struct Row{public int CompareTo(Row other)=>0;}","SHP3015")]
    [InlineData("Span<Row> data=stackalloc Row[1];data.Sort();","interface IComparable<T>{int CompareTo(T other);}struct Row:IComparable<Row>{public int CompareTo(Row other)=>0;}","SHP3045")]
    [InlineData("Span<Row> data=stackalloc Row[1];data.Sort();","struct Row:IComparable<int>{public int CompareTo(int other)=>0;}","SHP3045")]
    [InlineData("List<Row> data=new();data.Sort();","struct Row:IComparable<Row>{public int[] Storage;public int CompareTo(Row other)=>0;}","SHP3057")]
    [InlineData("List<Row> data=new();return data.BinarySearch(default(Row));","struct Row:IComparable<Row>{public int[] Storage;public int CompareTo(Row other)=>0;}","SHP3057")]
    [InlineData("ReadOnlySpan<Row> data=[];data.Sort();",Row,"OWN2006")]
    [InlineData("Span<Row> data=stackalloc Row[1];Row needle;return data.BinarySearch(needle);",Row,"SHP2001")]
    [InlineData("Span<Row> data=stackalloc Row[1];return data.BinarySearch(value:new Row());",Row,"SHP3045")]
    [InlineData("Span<Row> data=stackalloc Row[1];data.Sort<int>();",Row,"SHP3045")]
    public void Invalid_contracts_shapes_and_initialization_are_rejected(string body,string types,string code)
    {
        var compilation=FrontendTests.Compile(Source(body+"return 0;",types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
    }

    [Theory]
    [InlineData("List<Row> data=new();return data.BinarySearch(Replace(ref data));")]
    [InlineData("Row[] data=[new(){Key=1}];ref Row held=ref data[0];data.AsSpan().Sort();held=new();")]
    public void Source_borrow_protection_remains_enforced(string body)
    {
        var compilation=FrontendTests.Compile(Source(body+"return 0;",members:"static Row Replace(ref List<Row> data){data=new();return default;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code.StartsWith("OWN",StringComparison.Ordinal));
    }

    [Fact]
    public void Mutable_comparable_receiver_and_argument_do_not_modify_source_values()
    {
        var compilation=FrontendTests.Compile(MutatingSource);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(0,result.AllocationCount);
        Assert.Equal(0,result.DropCount);
        compilation.EmitLlvm();
    }

    [Fact]
    public void Receiver_snapshots_and_query_direction_preserve_state_and_effects()
    {
        var compilation=FrontendTests.Compile(StatefulSource);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(2,result.AllocationCount);
        Assert.Equal(2,result.DropCount);
        var llvm=compilation.EmitLlvm();
        var headers=Regex.Matches(llvm,@"define internal [^\r\n]*@sharpest_(?:sort|binary_search)_comparable_[^\r\n]*");
        Assert.NotEmpty(headers);
        Assert.All(headers.Cast<Match>(),header=>
        {
            Assert.DoesNotContain("memory(",header.Value);
            Assert.DoesNotContain("willreturn",header.Value);
        });
        Assert.Contains("sharpest_binary_search_comparable_needle_",llvm);
        Assert.Contains("sharpest_binary_search_comparable_item_",llvm);
    }

    private static string MatrixSource()=>Source("""
        foreach(int n in new int[]{0,1,2,15,16,17,33,65,129}){
            Span<Row> data=stackalloc Row[n];for(int i=0;i<n;i++)data[i]=new(){Key=(i*37)%n,Tag=1000+(i*37)%n};
            data.Sort();
            for(int i=0;i<n;i++)if(data[i].Key!=i||data[i].Tag!=1000+i)return 1;
            for(int key=-1;key<=n;key++){
                int expected=key<0?~0:key==n?~n:key;
                if(data.BinarySearch(new Row{Key=key})!=expected)return 2;
            }
        }
        return 7;
        """);

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_release_short_comparable_cases_match(bool optimize)
    {
        var cases=Values().Select(entry=>(string)entry[1]).Append(MutatingSource).Append(StatefulSource).Append(MatrixSource()).ToArray();
        var definitions=string.Concat(cases.Select((source,index)=>"namespace Case"+index+"{"+source.Replace("static int Main()","public static int Run()")+"}"));
        var source=definitions+"static class Entry{static int Main(){"+
            string.Concat(cases.Select((_,index)=>$"if(Case{index}.Program.Run()!=7)return {index+1};"))+"return 0;}}";
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(0,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"comparable-sequences.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_forced_heap_fallback_preserves_complete_values_and_receiver_snapshots(bool optimize)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("comparable-heap.sp","""
            using System;
            struct Row:IComparable<Row>{
                public int Key,Tag;
                public int CompareTo(Row other){int result=Key<other.Key?-1:Key>other.Key?1:0;Tag=999;other.Tag=888;return result;}
            }
            static class Api{
                public static int Ping()=>0;
                public static void Sort(Span<Row> data){data.Sort();}
            }
            """));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLibraryLlvm([new("ping","Api.Ping")]);
        var match=Regex.Match(ir,@"define internal void @(?<name>sharpest_sort_comparable_\d+)\(ptr nocapture %data, i32 %length\)");
        Assert.True(match.Success);
        ir+=$$"""

            define dllexport void @forced(ptr %data, i32 %length) {
              %count = zext i32 %length to i64
              call void @{{match.Groups["name"].Value}}_intro(ptr %data, i64 %count, i32 0)
              ret void
            }
            """;
        using var directory=new TestDirectory();
        var stem=Path.Combine(directory.Path,"comparable-heap");
        NativeLlvm.EmitObject(ir,stem+".obj",optimize,compilation.Lir!.LayoutTypes);
        var toolchain=NativeToolchain.Discover();
        var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib","/out:"+stem+".dll",
            stem+".obj",toolchain.Kernel32Path,toolchain.ResolveRuntimeLibrary(),toolchain.ResolveMemoryLibrary()],TimeSpan.FromSeconds(10));
        Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
        nint module=NativeLibrary.Load(stem+".dll");
        nint storage=Marshal.AllocHGlobal(65*2*sizeof(int));
        try
        {
            var sort=Marshal.GetDelegateForFunctionPointer<SortBuffer>(NativeLibrary.GetExport(module,"forced"));
            sort(0,0);
            foreach(int length in new[]{1,2,17,33,65})
            {
                for(int index=0;index<length;index++)
                {
                    int key=length-index;
                    Marshal.WriteInt32(storage,index*2*sizeof(int),key);
                    Marshal.WriteInt32(storage,(index*2+1)*sizeof(int),1000+key);
                }
                sort(storage,length);
                for(int index=0;index<length;index++)
                {
                    Assert.Equal(index+1,Marshal.ReadInt32(storage,index*2*sizeof(int)));
                    Assert.Equal(1001+index,Marshal.ReadInt32(storage,(index*2+1)*sizeof(int)));
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(storage);
            NativeLibrary.Free(module);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SortBuffer(nint data,int length);

    [WindowsTheory]
    [InlineData("sort")]
    [InlineData("span")]
    [InlineData("list")]
    public async Task Native_unused_results_retain_comparable_panic(string operation)
    {
        var body=operation switch
        {
            "sort"=>"Span<Row> data=stackalloc Row[]{new(){Key=3,Calls=1},new(){Key=2,Calls=1},new(){Key=1,Calls=1}};data.Sort();",
            "span"=>"ReadOnlySpan<Row> data=[new(){Key=0},new(){Key=1},new(){Key=2},new(){Key=3},new(){Key=4},new(){Key=5},new(){Key=6}];data.BinarySearch(new Row{Key=6});",
            _=>"List<Row> data=new(){new(){Key=1,Calls=1}};data.BinarySearch(new Row{Key=1});"
        };
        var compilation=FrontendTests.Compile(Source(body+"return 0;","struct Row:IComparable<Row>{public int Key,Calls;public int CompareTo(Row other){Calls++;if(Calls==2){int zero=0;return 1/zero;}return Key<other.Key?-1:Key>other.Key?1:0;}}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"comparable-panic.exe"),true);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }
}
