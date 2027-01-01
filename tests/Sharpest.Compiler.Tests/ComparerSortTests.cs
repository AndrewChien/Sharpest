using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ComparerSortTests
{
    private const string Descending = "struct Descending:IComparer<int>{public readonly int Compare(int x,int y)=>x>y?int.MinValue:x<y?int.MaxValue:0;}";
    private static string Source(string body, string types = Descending, string members = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";
    private static readonly string StatefulSource = Source(
        "Span<int> data=stackalloc int[65];for(int i=0;i<65;i++)data[i]=64-i;Counter c=default;data.Sort(c);for(int i=0;i<65;i++)if(data[i]!=i)return 1;return c.Calls==0?7:0;",
        "struct Counter:IComparer<int>{public int Calls;public int Compare(int x,int y){Calls++;int result=x<y?-1:x>y?1:0;if(Calls==1){int[] buffer=new int[1];buffer[0]=result;return buffer[0];}return result;}}");

    public static IEnumerable<object[]> Values()
    {
        yield return ["descending_and_search", Source("Span<int> data=stackalloc int[]{1,7,3};Descending c=default;data.Sort(comparer:c);List<int> list=new(9){1,7,3};list.Sort(c);return data[0]==7&&data[1]==3&&data[2]==1&&data.BinarySearch(3,c)==1&&list[0]==7&&list[2]==1&&list.BinarySearch(5,c)==~1&&list.Count==3&&list.Capacity==9?7:0;"), 1];
        yield return ["empty_and_single", Source("int trace=0;List<int> empty=new();empty.Sort(Make(ref trace));Span<int>.Empty.Sort(comparer:Make(ref trace));Span<int> single=stackalloc int[]{7};single.Sort(Make(ref trace));return trace==3&&single[0]==7?7:0;", "struct Failing:IComparer<int>{public int Compare(int x,int y){int zero=0;return 1/zero;}}", "static Failing Make(ref int trace){trace++;return default;}"), 0];
        yield return ["prefix_and_slice", Source("int[] storage=[99,1,7,3,88];storage.AsSpan(1,3).Sort(new Descending());List<int> list=new(8){1,7,3,99};list.RemoveAt(3);list.Sort(comparer:new Descending());return storage[0]==99&&storage[1]==7&&storage[3]==1&&storage[4]==88&&list.Count==3&&list.Capacity==8&&list[0]==7&&list[2]==1?7:0;"), 2];
        yield return ["receiver_argument_order", Source("List<int> data=new(){1,7,3};int trace=0;Once(ref data,ref trace).Sort(Make(ref trace));return trace==12&&data[0]==7?7:0;", members:"static ref List<int> Once(ref List<int> data,ref int trace){trace=trace*10+1;return ref data;}static Descending Make(ref int trace){trace=trace*10+2;return default;}"), 1];
        yield return ["read_during_argument", Source("List<int> data=new(){1,7,3};data.Sort(Choose(data.Count));return data[0]==7?7:0;", members:"static Descending Choose(int count)=>default;"), 1];
        yield return ["generic", Source("Span<int> data=stackalloc int[]{1,7,3};Sort<int,Descending>(data,default);return data[0]==7?7:0;", members:"static void Sort<T,C>(Span<T> data,C comparer)where T:unmanaged where C:unmanaged,IComparer<T>{data.Sort(comparer);}"), 0];
        yield return ["generic_inherited", Source("Span<int> data=stackalloc int[]{7,1,3};data.Sort(new Ascending<bool>());return data[0]==1&&data[2]==7?7:0;", "interface IOrder<T>:IComparer<T>{}struct Ascending<T>:IOrder<int>{public readonly int Compare(int x,int y)=>x<y?-1:x>y?1:0;}"), 0];
        yield return ["row", Source("Span<Row> data=stackalloc Row[]{new(){Key=1,Tag=11},new(){Key=7,Tag=77},new(){Key=3,Tag=33}};data.Sort(new Order());return data[0].Tag==11&&data[1].Tag==33&&data[2].Tag==77?7:0;", "struct Row{public int Key,Tag;}struct Order:IComparer<Row>{public readonly int Compare(Row x,Row y){int result=x.Key<y.Key?-1:x.Key>y.Key?1:0;x.Tag=0;y.Key=0;return result;}}"), 0];
        yield return ["wide_comparer_and_elements", Source("Span<Wide> data=stackalloc Wide[]{new(){Key=7,Tag=77},new(){Key=1,Tag=11},new(){Key=3,Tag=33}};WideOrder order=new(){Direction=1,A=1,B=2,C=3,D=4};data.Sort(order);return data[0].Tag==77&&data[1].Tag==33&&data[2].Tag==11&&order.A==1?7:0;", "struct Wide{public long Key,Tag,A,B,C,D;}struct WideOrder:IComparer<Wide>{public long Direction,A,B,C,D;public readonly int Compare(Wide x,Wide y)=>x.Key==y.Key?0:x.Key<y.Key?(int)Direction:-(int)Direction;}"), 0];
        yield return ["record", Source("List<Row> data=new(){new(7,77),new(1,11),new(3,33)};data.Sort(new Order());return data[0].Tag==11&&data[1].Tag==33&&data[2].Tag==77?7:0;", "readonly record struct Row(int Key,int Tag);struct Order:IComparer<Row>{public readonly int Compare(Row x,Row y)=>x.Key<y.Key?-1:x.Key>y.Key?1:0;}"), 1];
        yield return ["tuple", Source("Span<(int Key,int Tag)> data=stackalloc (int Key,int Tag)[]{(7,77),(1,11),(3,33)};data.Sort(new Order());return data[0].Tag==11&&data[2].Tag==77?7:0;", "struct Order:IComparer<(int Key,int Tag)>{public readonly int Compare((int Key,int Tag) x,(int Key,int Tag) y)=>x.Key<y.Key?-1:x.Key>y.Key?1:0;}"), 0];
        yield return ["nullable", Source("List<int?> data=new(){7,null,3};data.Sort(new Order());return !data[0].HasValue&&data[1].Value==3&&data[2].Value==7?7:0;", "struct Order:IComparer<int?>{public readonly int Compare(int? x,int? y)=>!x.HasValue?y.HasValue?-1:0:!y.HasValue?1:x.Value<y.Value?-1:x.Value>y.Value?1:0;}"), 1];
        yield return ["bool", Source("Span<bool> data=stackalloc bool[]{false,true,false};data.Sort(new Order());return data[0]&&!data[1]&&!data[2]?7:0;", "struct Order:IComparer<bool>{public readonly int Compare(bool x,bool y)=>x==y?0:x?-1:1;}"), 0];
        yield return ["enum", Source("Span<Key> data=stackalloc Key[]{Key.High,Key.Low,Key.Middle};data.Sort(new Order());return data[0]==Key.Low&&data[1]==Key.Middle&&data[2]==Key.High?7:0;", "enum Key:byte{Low=0,Middle=128,High=255}struct Order:IComparer<Key>{public readonly int Compare(Key x,Key y)=>(byte)x<(byte)y?-1:x==y?0:1;}"), 0];
        yield return ["zero_size", Source("Span<Unit> data=stackalloc Unit[33];data.Sort(new Order());return data.Length==33?7:0;", "struct Unit{}struct Order:IComparer<Unit>{public readonly int Compare(Unit x,Unit y)=>0;}"), 0];
        yield return ["runtime_direction", Source("Span<int> data=stackalloc int[]{1,7,3};Order order=Choose(true);data.Sort(order);return data[0]==7&&data[2]==1?7:0;", "struct Order:IComparer<int>{public bool Reverse;public readonly int Compare(int x,int y)=>x==y?0:(x>y)==Reverse?-1:1;}", "static Order Choose(bool reverse)=>new(){Reverse=reverse};"), 0];
        yield return ["conditional_comparer", Source("Span<int> data=stackalloc int[]{1,7,3};data.Sort(true?new Descending():default);return data[0]==7?7:0;"), 0];
        yield return ["switch_comparer", Source("Span<int> data=stackalloc int[]{1,7,3};int choice=1;data.Sort(choice switch{1=>new Descending(),_=>default});return data[0]==7?7:0;"), 0];
        yield return ["comparison_overloads", Source("Span<int> data=stackalloc int[]{1,7,3};data.Sort(new Descending());data.Sort(static(x,y)=>x<y?-1:x>y?1:0);if(data[0]!=1)return 1;data.Sort(comparison:Compare);data.Sort(new Descending());data.Sort(true?static(x,y)=>x<y?-1:x>y?1:0:static(x,y)=>0);return data[0]==1&&data[2]==7?7:0;", members:"static int Compare(int x,int y)=>x<y?-1:x>y?1:0;"), 0];
        yield return ["identity_before_user_conversion", Source("Span<int> data=stackalloc int[]{1,7,3};Order c=default;data.Sort(c);if(data[0]!=7)return 1;data.Sort(comparison:c);return data[0]==1?7:0;", "struct Order:IComparer<int>{public readonly int Compare(int x,int y)=>x>y?-1:x<y?1:0;public static implicit operator Comparison<int>(Order value)=>static(x,y)=>x<y?-1:x>y?1:0;}"), 0];
        yield return ["static_property_comparer", Source("Span<int> data=stackalloc int[]{1,7,3};data.Sort(Host.Order);return data[0]==7?7:0;", Descending+"static class Host{public static Descending Order=>default;}"), 0];
        yield return ["source_after_sort", Source("Holder holder=new(){Values=new(){1,7,3}};holder.Values.Sort(new Descending());List<int> moved=holder.Values;return moved[0]==7&&moved[2]==1?7:0;", "struct Holder{public List<int> Values;}"+Descending), 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Comparer_sort_matches_common_csharp_results_without_sort_allocations(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("Span<int> data=stackalloc int[1];data.Sort(comparer:0);", Descending, "SHP3045")]
    [InlineData("List<int> data=new();data.Sort(comparer:new Other());", "struct Other{public int Compare(int x,int y)=>0;}", "SHP3015")]
    [InlineData("List<int> data=new();data.Sort(comparer:new Other());", "struct Other:IComparer<long>{public int Compare(long x,long y)=>0;}", "SHP3015")]
    [InlineData("List<int> data=new();data.Sort(comparison:new Descending());", Descending, "SHP1004")]
    [InlineData("List<int> data=new();data.Sort(comparer:static(x,y)=>0);", Descending, "SHP3015")]
    [InlineData("List<int> data=new();data.Sort(comparer:new Other());", "class Other:IComparer<int>{public int Compare(int x,int y)=>0;}", "SHP3057")]
    [InlineData("List<int> data=new();data.Sort(comparer:new Other());", "struct Other:IComparer<int>{public int[] Storage;public int Compare(int x,int y)=>0;}", "SHP3057")]
    [InlineData("Span<int> data=stackalloc int[1];Other c;data.Sort(c);", "struct Other:IComparer<int>{public int State;public readonly int Compare(int x,int y)=>State;}", "SHP2001")]
    [InlineData("ReadOnlySpan<int> data=[1,3];data.Sort(new Descending());", Descending, "OWN2006")]
    [InlineData("List<Owner> data=new();data.Sort(comparer:new Other());", "class Owner{}struct Other:IComparer<Owner>{public int Compare(Owner x,Owner y)=>0;}", "SHP3057")]
    [InlineData("Span<int> data=stackalloc int[1];Descending c=default;data.Sort(ref c);", Descending, "SHP3045")]
    public void Invalid_shapes_types_and_initialization_are_rejected(string body, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body+"return 0;",types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("List<int> data=new(){1,7};data.Sort(Next(ref data));")]
    [InlineData("int[] data=[1,7];data.AsSpan().Sort(Replace(ref data));")]
    [InlineData("List<int> data=new(){1,7};ref int held=ref data[0];data.Sort(new Descending());held=0;")]
    public void Active_borrows_and_source_changes_remain_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source(body+"return 0;", members:
            "static Descending Next(ref List<int> data){data=new();return default;}static Descending Replace(ref int[] data){data=new int[2];return default;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    [Fact]
    public void Mutable_state_is_one_private_snapshot_for_the_whole_sort()
    {
        var compilation = FrontendTests.Compile(StatefulSource);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        var llvm = compilation.EmitLlvm();
        var headers = Regex.Matches(llvm, @"define internal [^\r\n]*@sharpest_sort_comparer_[^\r\n]*");
        Assert.NotEmpty(headers);
        Assert.All(headers.Cast<Match>(), header =>
        {
            Assert.DoesNotContain("memory(", header.Value);
            Assert.DoesNotContain("willreturn", header.Value);
        });
        Assert.Contains("%order = call i32 @s", llvm);
    }

    private static string MatrixSource() => Source("""
        foreach(int n in new int[]{0,1,2,15,16,17,33,65,129}){
            Span<int> data=stackalloc int[n];for(int i=0;i<n;i++)data[i]=(i*37)%n;
            data.Sort(new Descending());
            for(int i=0;i<n;i++)if(data[i]!=n-1-i)return 1;
        }
        return 7;
        """);

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_release_short_comparer_cases_match(bool optimize)
    {
        var cases = Values().Select(entry=>(string)entry[1]).Append(StatefulSource).Append(MatrixSource()).ToArray();
        var definitions = string.Concat(cases.Select((source,index)=>"namespace Case"+index+"{"+source.Replace("static int Main()","public static int Run()")+"}"));
        var source = definitions+"static class Entry{static int Main(){"+
            string.Concat(cases.Select((_,index)=>$"if(Case{index}.Program.Run()!=7)return {index+1};"))+"return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path,"comparer-sort.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_unused_sort_retains_private_state_and_callback_panic(bool optimize)
    {
        var source = Source("Span<int> data=stackalloc int[]{3,2,1};data.Sort(new Counter());return 0;",
            "struct Counter:IComparer<int>{public int Calls;public int Compare(int x,int y){Calls++;if(Calls==2){int zero=0;return 1/zero;}return x<y?-1:x>y?1:0;}}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"comparer-sort-panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_forced_heap_fallback_shares_one_mutable_comparer_state(bool optimize)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("comparer-heap.sp", """
            using System;using System.Collections.Generic;
            struct Counter:IComparer<int>{
                public int Calls;
                public int Compare(int x,int y){Calls++;return x<y?-1:x>y?1:0;}
            }
            static class Api{
                public static int Ping()=>0;
                public static void Sort(Span<int> data){data.Sort(new Counter());}
            }
            """));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("ping","Api.Ping")]);
        var match = Regex.Match(ir,@"define internal void @(?<name>sharpest_sort_comparer_\d+)\(ptr nocapture %data, i32 %length, (?<type>%\w+) %comparer_value\)");
        Assert.True(match.Success);
        ir += $$"""

            define dllexport i32 @forced(ptr %data, i32 %length) {
              %state = alloca {{match.Groups["type"].Value}}
              store {{match.Groups["type"].Value}} zeroinitializer, ptr %state
              %count = zext i32 %length to i64
              call void @{{match.Groups["name"].Value}}_intro(ptr %data, i64 %count, i32 0, ptr %state)
              %calls_ptr = getelementptr {{match.Groups["type"].Value}}, ptr %state, i32 0, i32 0
              %calls = load i32, ptr %calls_ptr
              ret i32 %calls
            }
            """;
        using var directory = new TestDirectory();
        var stem = Path.Combine(directory.Path,"comparer-heap");
        NativeLlvm.EmitObject(ir,stem+".obj",optimize,compilation.Lir!.LayoutTypes);
        var toolchain = NativeToolchain.Discover();
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib","/out:"+stem+".dll",
            stem+".obj",toolchain.Kernel32Path,toolchain.ResolveRuntimeLibrary(),toolchain.ResolveMemoryLibrary()],TimeSpan.FromSeconds(10));
        Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
        nint module = NativeLibrary.Load(stem+".dll");
        nint storage = Marshal.AllocHGlobal(65*sizeof(int));
        try
        {
            var sort = Marshal.GetDelegateForFunctionPointer<SortBuffer>(NativeLibrary.GetExport(module,"forced"));
            Assert.Equal(0,sort(0,0));
            foreach(int length in new[]{1,2,17,33,65})
            {
                for(int index=0;index<length;index++)Marshal.WriteInt32(storage,index*sizeof(int),length-index);
                int calls=sort(storage,length);
                Assert.True(calls>=length-1,$"length={length}, calls={calls}");
                for(int index=0;index<length;index++)Assert.Equal(index+1,Marshal.ReadInt32(storage,index*sizeof(int)));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(storage);
            NativeLibrary.Free(module);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SortBuffer(nint data,int length);
}
