using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ComparisonSortTests
{
    private const string Row = "struct Row{public int Key;public int Tag;}";
    private const string Descending = "static int Desc(int x,int y)=>x<y?int.MaxValue:x>y?int.MinValue:0;";
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["descending", Source("int[] data=[1,7,3,5];data.AsSpan().Sort(comparison:Desc);List<int> list=new(8){1,7,3,5};list.Sort(comparison:Desc);return data[0]==7&&data[1]==5&&data[2]==3&&data[3]==1&&list[0]==7&&list[3]==1&&list.Capacity==8?7:0;", Descending), 2];
        yield return ["lambda", Source("Span<int> data=stackalloc int[]{1,7,3};data.Sort(static (x,y)=>x<y?1:x>y?-1:0);return data[0]==7&&data[1]==3&&data[2]==1?7:0;"), 0];
        yield return ["mixed_default", Source("Span<int> data=stackalloc int[]{1,7,3};data.Sort(Desc);if(data[0]!=7)return 1;data.Sort();return data[0]==1&&data[2]==7?7:0;", Descending), 0];
        yield return ["comparison_identity", Source("Func<int> scalar=static()=>7;Comparison<int> order=new Comparison<int>(Desc);Comparison<int> copy=new(order);return scalar()==7&&copy.Invoke(x:1,y:7)==int.MaxValue?7:0;", Descending), 0];
        yield return ["row", Source("Row[] data=[new(){Key=1,Tag=11},new(){Key=3,Tag=33},new(){Key=2,Tag=22}];data.AsSpan().Sort(static (x,y)=>x.Key<y.Key?1:x.Key>y.Key?-1:0);return data[0].Key==3&&data[0].Tag==33&&data[1].Tag==22&&data[2].Tag==11?7:0;", types: Row), 1];
        yield return ["copy_callback", Source("List<Row> list=new(){new(){Key=1,Tag=11},new(){Key=3,Tag=33},new(){Key=2,Tag=22}};list.Sort(Compare);return list[0].Key==3&&list[0].Tag==33&&list[1].Tag==22&&list[2].Tag==11?7:0;", "static int Compare(Row x,Row y){int order=x.Key<y.Key?1:x.Key>y.Key?-1:0;x.Key=99;y.Tag=99;return order;}", Row), 1];
        yield return ["wide", Source("Span<Wide> data=stackalloc Wide[]{new(){A=1,B=11,C=111,D=1111},new(){A=3,B=33,C=333,D=3333},new(){A=2,B=22,C=222,D=2222}};data.Sort(static (x,y)=>x.A<y.A?-1:x.A>y.A?1:0);return data[0].D==1111&&data[1].C==222&&data[2].B==33?7:0;", types: "struct Wide{public long A;public long B;public long C;public long D;}"), 0];
        yield return ["record", Source("List<Item> data=new(){new(3,33),new(1,11),new(2,22)};data.Sort(static (x,y)=>x.Key<y.Key?-1:x.Key>y.Key?1:0);return data[0].Tag==11&&data[1].Tag==22&&data[2].Tag==33?7:0;", types: "readonly record struct Item(int Key,int Tag);"), 1];
        yield return ["tuple", Source("Span<(int key,int tag)> data=stackalloc (int key,int tag)[]{(3,33),(1,11),(2,22)};data.Sort(static (x,y)=>x.key<y.key?-1:x.key>y.key?1:0);return data[0].tag==11&&data[1].tag==22&&data[2].tag==33?7:0;"), 0];
        yield return ["enum", Source("Span<Code> data=stackalloc Code[]{Code.High,Code.Low,Code.Middle};data.Sort(static (x,y)=>(byte)x<(byte)y?-1:(byte)x>(byte)y?1:0);return data[0]==Code.Low&&data[1]==Code.Middle&&data[2]==Code.High?7:0;", types: "enum Code:byte{Low=0,Middle=128,High=255}"), 0];
        yield return ["nullable", Source("List<int?> data=new(){7,null,3};data.Sort(static (x,y)=>!x.HasValue?y.HasValue?-1:0:!y.HasValue?1:x.Value<y.Value?-1:x.Value>y.Value?1:0);return !data[0].HasValue&&data[1].Value==3&&data[2].Value==7?7:0;"), 1];
        yield return ["bool", Source("Span<bool> data=stackalloc bool[]{false,true,false};data.Sort(static (x,y)=>x==y?0:x?-1:1);return data[0]&&!data[1]&&!data[2]?7:0;"), 0];
        yield return ["zero_size", Source("Span<Empty> data=stackalloc Empty[33];data.Sort(static (x,y)=>0);return data.Length==33?7:0;", types: "struct Empty{}"), 0];
        yield return ["slice", Source("int[] data=[99,1,7,3,88];data.AsSpan(1,3).Sort(Desc);return data[0]==99&&data[1]==7&&data[2]==3&&data[3]==1&&data[4]==88?7:0;", Descending), 1];
        yield return ["prefix", Source("List<int> data=new(8){1,7,3,99};data.RemoveAt(3);data.Sort(Desc);return data.Count==3&&data.Capacity==8&&data[0]==7&&data[2]==1?7:0;", Descending), 1];
        yield return ["evaluation_order", Source("List<int> data=new(){1,7};int trace=0;Once(ref data,ref trace).Sort(Make(ref trace));return trace==12&&data[0]==7?7:0;", Descending + "static ref List<int> Once(ref List<int> data,ref int trace){trace=trace*10+1;return ref data;}static Comparison<int> Make(ref int trace){trace=trace*10+2;return Desc;}"), 1];
        yield return ["empty_evaluation", Source("List<int> data=new();int calls=0;data.Sort(Make(ref calls));Span<int>.Empty.Sort(Make(ref calls));return calls==2?7:0;", "static Comparison<int> Make(ref int calls){calls++;return static (x,y)=>x/(x-y);}"), 0];
        yield return ["singleton_no_callback", Source("Span<int> data=stackalloc int[]{7};data.Sort(static (x,y)=>x/(x-y));return data[0];"), 0];
        yield return ["read_during_argument", Source("List<int> data=new(){1,7};data.Sort(Choose(data.Count));return data[0];", Descending + "static Comparison<int> Choose(int count)=>Desc;"), 1];
        yield return ["generic", Source("Span<int> data=stackalloc int[]{1,7};Comparison<int> comparison=Desc;Order(data,comparison);return data[0];", Descending + "static void Order<T>(Span<T> data,Comparison<T> comparison) where T:unmanaged{data.Sort(comparison);}"), 0];
        yield return ["source_after", Source("List<int> data=new(){1,7};data.Sort(Desc);List<int> moved=data;moved.Clear();moved.Add(7);return moved[0];", Descending), 1];
        yield return ["callback_allocation", Source("Span<int> data=stackalloc int[]{1,7};data.Sort(Compare);return data[0];", "static int Compare(int x,int y){int[] scratch=[x,y];return scratch[0]<scratch[1]?1:scratch[0]>scratch[1]?-1:0;}"), -1];
        yield return ["floating_custom_order", Source(FloatingBody()), 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Comparisons_and_copy_sorting_match_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        if (allocations >= 0) Assert.Equal(allocations, result.AllocationCount);
        else Assert.True(result.AllocationCount > 0);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("Span<int>.Empty.Sort(other:static (x,y)=>0);", "SHP3045")]
    [InlineData("List<int> data=new();data.Sort(other:static (x,y)=>0);", "SHP3015")]
    [InlineData("List<int> data=new();Comparison<int> comparison;data.Sort(comparison);", "SHP2001")]
    [InlineData("List<int> data=new();Func<int,int,int> comparison=static (x,y)=>0;data.Sort(comparison);", "SHP1004")]
    [InlineData("List<int> data=new();data.Sort(static (int x)=>0);", "SHP1004")]
    [InlineData("List<int> data=new();int offset=1;data.Sort((x,y)=>offset);", "SHP3058")]
    [InlineData("List<int> data=new();data.Sort(static (x,y)=>true);", "SHP1004")]
    [InlineData("List<Leaf> data=new();data.Sort(static (x,y)=>0);", "SHP3057")]
    [InlineData("List<Owned> data=new();data.Sort(static (x,y)=>0);", "SHP3057")]
    [InlineData("ReadOnlySpan<int> data=[1,7];data.Sort(static (x,y)=>0);", "OWN2006")]
    [InlineData("List<int> data=new(){1,7};data.Sort(Change(ref data));", "OWN2002")]
    [InlineData("List<int> data=new(){1,7};data.Sort(Consume(data));", "OWN2002")]
    [InlineData("int[] data=[1,7];data.AsSpan().Sort(Replace(ref data));", "OWN2002")]
    [InlineData("int[] data=[1,7];ReadOnlySpan<int> read=data;data.AsSpan().Sort(static (x,y)=>0);return read[0];", "OWN2002")]
    public void Invalid_callbacks_and_source_invalidation_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;", Descending +
            "static Comparison<int> Change(ref List<int> data){data.Clear();return Desc;}static Comparison<int> Consume(List<int> data)=>Desc;static Comparison<int> Replace(ref int[] data){data=[3];return Desc;}",
            "class Leaf{public int Value;}struct Owned{public Leaf Value;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    private static string MatrixBody() => """
        Span<Row> data=stackalloc Row[129];int[] lengths=[0,1,2,15,16,17,33,65,129];
        for(int sample=0;sample<lengths.Length;sample++){
            int n=lengths[sample];for(int i=0;i<n;i++)data[i]=new(){Key=(i*37+11)%n,Tag=1000+(i*37+11)%n};
            data[..n].Sort(static (x,y)=>x.Key<y.Key?1:x.Key>y.Key?-1:0);
            for(int i=0;i<n;i++)if(data[i].Key!=n-i-1||data[i].Tag!=1000+n-i-1)return 1;
        }
        return 7;
        """;

    private static string FloatingBody() => """
        double first=BitConverter.Int64BitsToDouble(0x7ff8000000000001),second=BitConverter.Int64BitsToDouble(unchecked((long)0xfff8000000000002));
        double negativeZero=BitConverter.Int64BitsToDouble(long.MinValue);
        Span<double> data=stackalloc double[65];for(int i=0;i<65;i++)data[i]=i%5==0?first:i%5==1?second:i%5==2?negativeZero:i%5==3?0:1;
        data.Sort(static (x,y)=>double.IsNaN(x)?double.IsNaN(y)?0:1:double.IsNaN(y)?-1:x>y?-1:x<y?1:0);
        int a=0,b=0,positive=0,negative=0;
        for(int i=0;i<65;i++){
            long bits=BitConverter.DoubleToInt64Bits(data[i]);
            if(bits==0x7ff8000000000001)a++;if(bits==unchecked((long)0xfff8000000000002))b++;
            if(bits==0)positive++;if(bits==long.MinValue)negative++;
            if(i<13&&data[i]!=1||i>=13&&i<39&&data[i]!=0||i>=39&&!double.IsNaN(data[i]))return 1;
        }
        return a==13&&b==13&&positive==13&&negative==13?7:0;
        """;

    [Fact]
    public void Aggregate_partition_boundaries_preserve_complete_values()
    {
        var source = Source(MatrixBody(), types: Row);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Fact]
    public void Callback_helpers_keep_effects_and_use_no_comparison_allocation()
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("comparison.sp", "using System;static class Api{public static void Sort(Span<int> data){data.Sort(static (x,y)=>x<y?1:x>y?-1:0);}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var llvm = compilation.EmitLibraryLlvm([new("sort", "Api.Sort")]);
        var headers = Regex.Matches(llvm, @"define internal [^\r\n]*@sharpest_sort_comparison_[^\r\n]*");
        Assert.NotEmpty(headers);
        Assert.All(headers.Cast<Match>(), match => Assert.DoesNotContain("memory(", match.Value));
        Assert.DoesNotContain("@HeapAlloc", llvm);
        Assert.DoesNotContain("@HeapFree", llvm);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_callback_panic_is_preserved_when_sorted_output_is_unused(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("Span<int> data=stackalloc int[]{3,1};data.Sort(static (x,y)=>x/(y-y));return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "comparison-panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_release_callbacks_copy_values_and_partition_paths_match(bool optimize)
    {
        var source = Source("return Rows()==7&&WideValues()==7&&BoolValues()==7&&EmptyValues()==7&&NullableValues()==7&&FloatValues()==7&&ListValues()==7?0:90;", "static int Rows(){" + MatrixBody() + "}static int FloatValues(){" + FloatingBody() + "}" +
            "static int WideValues(){Span<Wide> data=stackalloc Wide[33];for(int i=0;i<33;i++)data[i]=new(){A=32-i,B=i,C=i+100,D=i+1000};data.Sort(static (x,y)=>x.A<y.A?-1:x.A>y.A?1:0);for(int i=0;i<33;i++)if(data[i].A!=i||data[i].B!=32-i||data[i].D!=1032-i)return 1;return 7;}" +
            "static int BoolValues(){Span<bool> data=stackalloc bool[]{false,true,false};data.Sort(static (x,y)=>x==y?0:x?-1:1);return data[0]&&!data[1]&&!data[2]?7:0;}" +
            "static int EmptyValues(){Span<Empty> data=stackalloc Empty[33];data.Sort(static (x,y)=>0);return 7;}" +
            "static int ListValues(){List<Row> data=new(40);for(int i=0;i<33;i++)data.Add(new(){Key=i,Tag=100+i});Comparison<Row> order=Choose(true);data.Sort(order);for(int i=0;i<33;i++)if(data[i].Key!=32-i||data[i].Tag!=132-i)return 1;return data.Count==33&&data.Capacity==40?7:0;}static Comparison<Row> Choose(bool reverse)=>reverse?Descending:Ascending;static int Descending(Row x,Row y){int order=x.Key<y.Key?int.MaxValue:x.Key>y.Key?int.MinValue:0;x.Tag=999;y.Key=999;return order;}static int Ascending(Row x,Row y)=>x.Key<y.Key?-1:x.Key>y.Key?1:0;" +
            "static int NullableValues(){int?[] storage=new int?[33];Span<int?> data=storage;for(int i=0;i<33;i++)data[i]=i%2==0?null:32-i;data.Sort(static (x,y)=>!x.HasValue?y.HasValue?-1:0:!y.HasValue?1:x.Value<y.Value?-1:x.Value>y.Value?1:0);for(int i=0;i<17;i++)if(data[i].HasValue)return 1;for(int i=17;i<33;i++)if(data[i].Value!=1+(i-17)*2)return 2;return 7;}",
            Row + "struct Wide{public long A;public long B;public long C;public long D;}struct Empty{}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "comparison-sort.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_aggregate_guard_pages_and_forced_heap_fallback_preserve_pairs(bool optimize)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("comparison-guard.sp", "using System;" + Row +
            "static class Api{public static int Ping()=>0;public static void Sort(Span<Row> data){data.Sort(Compare);}static int Compare(Row x,Row y)=>x.Key<y.Key?1:x.Key>y.Key?-1:x.Tag<y.Tag?-1:x.Tag>y.Tag?1:0;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("ping", "Api.Ping")]);
        var helper = Regex.Match(ir, @"define internal void @(?<name>sharpest_sort_comparison_\w+)_intro\(").Groups["name"].Value;
        Assert.NotEmpty(helper);
        var callback = Assert.Single(compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirFunctionAddress>()).Function;
        var method = compilation.Lir.Functions.Single(function => function.Symbol.FullName == "Api.Sort").Symbol;
        ir += $$"""

            define dllexport void @sort(ptr %data, i32 %length) {
              %pointer = insertvalue %sharpest.array poison, ptr %data, 0
              %view = insertvalue %sharpest.array %pointer, i32 %length, 1
              call void @s{{method.Id}}(%sharpest.array %view)
              ret void
            }
            define dllexport void @forced(ptr %data, i32 %length) {
              %count = zext i32 %length to i64
              call void @{{helper}}_intro(ptr %data, i64 %count, i32 0, ptr @s{{callback.Id}})
              ret void
            }
            """;
        using var directory = new TestDirectory();
        var stem = Path.Combine(directory.Path, "comparison-guard");
        NativeLlvm.EmitObject(ir, stem + ".obj", optimize, compilation.Lir.LayoutTypes);
        var toolchain = NativeToolchain.Discover();
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath, ["/nologo", "/machine:x64", "/dll", "/noentry", "/nodefaultlib", "/out:" + stem + ".dll",
            stem + ".obj", toolchain.Kernel32Path, toolchain.ResolveRuntimeLibrary(), toolchain.ResolveMemoryLibrary()], TimeSpan.FromSeconds(10));
        Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
        nint module = NativeLibrary.Load(stem + ".dll");
        try
        {
            foreach (string name in new[] { "sort", "forced" })
            {
                var sort = Marshal.GetDelegateForFunctionPointer<SortBuffer>(NativeLibrary.GetExport(module, name));
                sort(0, 0);
                int page = Environment.SystemPageSize;
                nint memory = VirtualAlloc(0, (nuint)(page * 3), 0x3000, 0x04);
                Assert.NotEqual(0, memory);
                try
                {
                    Assert.True(VirtualProtect(memory, (nuint)page, 0x01, out _));
                    Assert.True(VirtualProtect(memory + page * 2, (nuint)page, 0x01, out _));
                    foreach (int length in new[] { 0, 1, 2, 15, 16, 17, 33, 65, 129 })
                    foreach (bool atEnd in new[] { false, true })
                    {
                        nint data = memory + page + (atEnd ? page - length * 8 : 0);
                        var expected = Enumerable.Range(0, length).Select(i => (Key: i * 37 % 7, Tag: i)).OrderByDescending(x => x.Key).ThenBy(x => x.Tag).ToArray();
                        for (int i = 0; i < length; i++) { Marshal.WriteInt32(data, i * 8, i * 37 % 7); Marshal.WriteInt32(data, i * 8 + 4, i); }
                        sort(data, length);
                        for (int i = 0; i < length; i++) Assert.Equal(expected[i], (Marshal.ReadInt32(data, i * 8), Marshal.ReadInt32(data, i * 8 + 4)));
                    }
                    sort(memory, 0);
                }
                finally { Assert.True(VirtualFree(memory, 0, 0x8000)); }
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SortBuffer(nint data, int count);
    [DllImport("kernel32", SetLastError = true)] private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protection);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualProtect(nint address, nuint size, uint protection, out uint previous);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualFree(nint address, nuint size, uint type);
}
