using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ReverseSequenceSearchTests
{
    private const string Row = "struct Row:IEquatable<Row>{public int Key;public int? Tag;public long Wide;public readonly bool Equals(Row other)=>Key==other.Key;}";
    private static string Source(string body, string types = "", string members = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        foreach (var (type, miss, hit) in new[] {
            ("byte", "1", "byte.MaxValue"), ("sbyte", "1", "sbyte.MinValue"),
            ("short", "1", "short.MinValue"), ("ushort", "1", "ushort.MaxValue"),
            ("char", "'a'", "'\\ud800'"), ("bool", "false", "true"),
            ("int", "1", "int.MinValue"), ("uint", "1", "uint.MaxValue"),
            ("long", "1", "long.MinValue"), ("ulong", "1", "ulong.MaxValue"),
            ("nint", "1", "nint.MinValue"), ("nuint", "1", "nuint.MaxValue"),
            ("float", "1f", "float.NaN"), ("double", "1.0", "double.NaN") })
            yield return [type, Source($$"""
                Span<{{type}}> storage=stackalloc {{type}}[35];
                for(int length=0;length<=33;length++){
                    Span<{{type}}> data=storage.Slice(1,length);data.Fill({{miss}});
                    if(data.LastIndexOf({{hit}})!=-1||data.Contains({{hit}}))return 1;
                    for(int position=0;position<length;position++){
                        data[position]={{hit}};
                        ReadOnlySpan<{{type}}> read=data;
                        if(read.LastIndexOf(value:{{hit}})!=position||!read.Contains(value:{{hit}}))return 2;
                        if(data.LastIndexOf({{hit}})!=position||data.IndexOf({{hit}})!=0)return 3;
                    }
                }
                return 7;
                """), 0];
        yield return ["list_ranges", Source("List<int> data=new(17){7,1,7,2,7};return data.LastIndexOf(7)==4&&data.LastIndexOf(7,3)==2&&data.LastIndexOf(7,3,2)==2&&data.LastIndexOf(7,3,1)==-1&&data.LastIndexOf(7,3,0)==-1&&data.LastIndexOf(0)==-1&&data.Count==5&&data.Capacity==17?7:0;"), 1];
        yield return ["list_prefix", Source("List<int> data=new(17){7,1,7};data.RemoveAt(2);if(data.LastIndexOf(7)!=0)return 1;data.Clear();return data.LastIndexOf(7)==-1&&data.LastIndexOf(0)==-1&&data.LastIndexOf(7,-2)==-1&&data.LastIndexOf(7,int.MaxValue,int.MinValue)==-1?7:0;"), 1];
        yield return ["empty_ranges", Source("List<int> data=new();return data.LastIndexOf(7)==-1&&data.LastIndexOf(7,-1)==-1&&data.LastIndexOf(7,int.MinValue)==-1&&data.LastIndexOf(7,0,-1)==-1&&data.LastIndexOf(7,int.MaxValue,int.MaxValue)==-1?7:0;"), 0];
        yield return ["named_order", Source("int trace=0;List<int> data=new(){7,1,7};int result=Once(ref data,ref trace).LastIndexOf(count:Next(ref trace,2),item:Next(ref trace,7),index:Next(ref trace,2));return result==2&&trace==1272?7:0;", members:"static ref List<int> Once(ref List<int> data,ref int trace){trace=trace*10+1;return ref data;}static int Next(ref int trace,int value){trace=trace*10+value;return value;}"), 1];
        yield return ["empty_evaluation", Source("int trace=0;List<int> data=new();int result=data.LastIndexOf(count:Next(ref trace,3),index:Next(ref trace,2),item:Next(ref trace,1));if(result!=-1||trace!=321)return 1;return !ReadOnlySpan<int>.Empty.Contains(Next(ref trace,4))&&ReadOnlySpan<int>.Empty.LastIndexOf(Next(ref trace,5))==-1&&trace==32145?7:0;", members:"static int Next(ref int trace,int value){trace=trace*10+value;return value;}"), 0];
        yield return ["signed_zero", Source("Span<double> data=stackalloc double[]{0.0,1.0,-0.0};return data.LastIndexOf(0.0)==2&&data.Contains(-0.0)&&data[..2].LastIndexOf(-0.0)==0?7:0;"), 0];
        yield return ["slice", Source("int[] data=[7,1,7,1,7];return data.AsSpan(1,3).LastIndexOf(7)==1&&!data.AsSpan(1,1).Contains(7)?7:0;"), 1];
        yield return ["equatable", Source("Row[] storage=[new(){Key=7,Tag=1,Wide=11},new(){Key=1},new(){Key=7,Tag=3,Wide=33}];ReadOnlySpan<Row> data=storage;Row needle=new(){Key=7,Tag=99};if(data.IndexOf(needle)!=0||data.LastIndexOf(needle)!=2||!data.Contains(needle)||data[..2].LastIndexOf(needle)!=0)return 1;List<Row> list=new(9){data[0],data[1],data[2]};return list.LastIndexOf(needle)==2&&list.LastIndexOf(needle,1)==0&&list.LastIndexOf(needle,2,1)==2&&list.LastIndexOf(needle,1,1)==-1&&data[2].Wide==33&&data[2].Tag==3?7:0;", Row), 2];
        yield return ["readonly_and_move", Source("List<int> data=new(){7,1,7};if(Read(in data)!=2)return 1;List<int> moved=data;moved.Add(7);return moved.LastIndexOf(7)==3?7:0;", members:"static int Read(in List<int> data)=>data.LastIndexOf(7,2,2);"), 1];
        yield return ["generic", Source("Span<Key<int>> data=stackalloc Key<int>[]{new(){Value=1},new(){Value=7}};return Find<Key<int>>(data)==1?7:0;", "interface IEq<T>:IEquatable<T>{}struct Key<T>:IEq<Key<T>>{public int Value;public readonly bool Equals(Key<T> other)=>Value==other.Value;}", "static int Find<T>(ReadOnlySpan<T> data) where T:unmanaged,IEquatable<T> => data.LastIndexOf(default(T))==-1&&data.Contains(data[1])?data.LastIndexOf(data[1]):-2;"), 0];
        yield return ["record", Source("Span<Row> data=stackalloc Row[]{new(7),new(1),new(7)};return data.LastIndexOf(new Row(7))==2&&data.Contains(new Row(1))?7:0;", "readonly record struct Row(int Key):IEquatable<Row>;"), 0];
        yield return ["unit", Source("Span<Unit> data=stackalloc Unit[17];return data.LastIndexOf(default(Unit))==16&&data.Contains(default(Unit))&&ReadOnlySpan<Unit>.Empty.LastIndexOf(default(Unit))==-1?7:0;", "struct Unit:IEquatable<Unit>{public readonly bool Equals(Unit other)=>true;}"), 0];
        yield return ["bit_intrinsics", Source("ReadOnlySpan<int> data=[1,7,1,7];uint mask=8;ReadOnlySpan<int> needles=[7];return data.LastIndexOf(7)==3&&data.IndexOf(7)==1&&data.IndexOfAny(needles)==1&&System.Numerics.BitOperations.LeadingZeroCount(mask)==28&&System.Numerics.BitOperations.TrailingZeroCount(mask)==3?7:0;"), 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Search_results_and_resources_match_common_csharp(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> InvalidRanges() => new[] {
        "new()", "new(){7}"
    }.SelectMany(list => new[] { "(7,0)", "(7,-1)", "(7,int.MinValue)", "(7,1)", "(7,0,-1)", "(7,0,2)", "(7,-1,0)", "(7,int.MaxValue,int.MaxValue)" }
        .Where(call => list == "new()" ? call is "(7,0)" or "(7,1)" : call != "(7,0)")
        .Select(call => new object[] { list, call }));

    [Theory]
    [MemberData(nameof(InvalidRanges))]
    public void Invalid_ranges_panic_like_csharp_range_failures(string list, string call)
    {
        var source = Source($"List<int> data={list};data.LastIndexOf{call};return 7;");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentOutOfRangeException>(error is TargetInvocationException invocation ? invocation.InnerException : error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("Span<int> data=stackalloc int[1];return data.LastIndexOf();", "SHP3045")]
    [InlineData("Span<int> data=stackalloc int[1];return data.Contains(item:0)?7:0;", "SHP3045")]
    [InlineData("List<int> data=new();return data.LastIndexOf(7,startIndex:0);", "SHP3015")]
    [InlineData("List<int> data=new();return data.LastIndexOf(index:0,7);", "SHP3015")]
    [InlineData("List<int> data=new();return data.LastIndexOf(7,0,0,0);", "SHP3015")]
    [InlineData("List<int> data=new();return data.LastIndexOf<int>(7);", "SHP3015")]
    [InlineData("Span<int> data=stackalloc int[1];int needle;return data.LastIndexOf(needle);", "SHP2001")]
    [InlineData("List<int> data=new();int count;return data.LastIndexOf(0,0,count);", "SHP2001")]
    [InlineData("Span<Other> data=stackalloc Other[1];return data.LastIndexOf(default(Other));", "SHP3045")]
    [InlineData("List<Other> data=new();return data.LastIndexOf(default(Other));", "SHP3015")]
    public void Invalid_shapes_contracts_and_initialization_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, "struct Other{public bool Equals(Other other)=>true;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("List<int> data=new();return data.LastIndexOf(Replace(ref data));")]
    [InlineData("List<int> data=new();return data.LastIndexOf(7,index:Replace(ref data));")]
    [InlineData("int[] data=[7];return data.AsSpan().LastIndexOf(Change(ref data));")]
    [InlineData("int[] data=[7];return data.AsSpan().Contains(Change(ref data))?7:0;")]
    public void Source_borrow_covers_all_argument_evaluation(string body)
    {
        var compilation = FrontendTests.Compile(Source(body, members:"static int Replace(ref List<int> data){data=new();return 0;}static int Change(ref int[] data){data=[1];return 0;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal));
    }

    private static readonly string Effects = Source("""
        Span<Key> data=stackalloc Key[]{new(){Value=9},new(){Value=7},new(){Value=7}};
        Key needle=new(){Value=7};
        if(data.LastIndexOf(needle)!=2||!data.Contains(new Key{Value=9}))return 1;
        List<Key> list=new(8){new(){Value=9},new(){Value=7},new(){Value=7}};
        if(list.LastIndexOf(needle)!=2||list.LastIndexOf(needle,1,1)!=1)return 2;
        if(list.LastIndexOf(needle,0,0)!=-1||ReadOnlySpan<Key>.Empty.LastIndexOf(needle)!=-1)return 3;
        return needle.Value==7&&needle.Calls==0&&data[2].Value==7&&data[2].Calls==0&&list[1].Calls==0?7:0;
        """, "struct Key:IEquatable<Key>{public int Value,Calls;public bool Equals(Key other){Calls++;if(Calls!=1||(Value==9&&other.Value==7)){int zero=0;return 1/zero==0;}int[] buffer=new int[1];buffer[0]=Value==other.Value?1:0;Value=999;other.Value=888;return buffer[0]!=0;}}");

    [Fact]
    public void Reverse_short_circuit_uses_fresh_snapshots_and_retains_effects()
    {
        var compilation = FrontendTests.Compile(Effects);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(5, result.AllocationCount);
        Assert.Equal(5, result.DropCount);
        Assert.All(Regex.Matches(compilation.EmitLlvm(), @"define internal [^\r\n]*@sharpest_equatable_[^\r\n]*").Cast<Match>(), header =>
        {
            Assert.DoesNotContain("memory(", header.Value);
            Assert.DoesNotContain("willreturn", header.Value);
        });
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_short_combination_matches(bool optimize)
    {
        var cases = Values().Select(entry => (string)entry[1]).Append(Effects).ToArray();
        var definitions = string.Concat(cases.Select((source, index) => "namespace Case" + index + "{" + source.Replace("static int Main()", "public static int Run()") + "}"));
        var source = definitions + "static class Entry{static int Main(){" + string.Concat(cases.Select((_, index) => $"if(Case{index}.Program.Run()!=7)return {index+1};")) + "return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "reverse-search.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData("List<int> data=new();data.LastIndexOf(7,0);")]
    [InlineData("List<int> data=new(){7};data.LastIndexOf(7,0,-1);")]
    [InlineData("ReadOnlySpan<Key> data=[default(Key)];data.LastIndexOf(default(Key));")]
    [InlineData("ReadOnlySpan<Key> data=[default(Key)];data.Contains(default(Key));")]
    public async Task Native_unused_results_retain_range_and_equality_panic(string body)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;", "struct Key:IEquatable<Key>{public bool Equals(Key other){int zero=0;return 1/zero==0;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "reverse-panic.exe"), true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_guarded_pages_cover_short_reverse_chunks_without_writes(bool optimize)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("reverse.sp", """
            using System;
            static class Api{
                public static int Byte(ReadOnlySpan<byte> data,int value)=>data.LastIndexOf((byte)value);
                public static int Short(ReadOnlySpan<ushort> data,int value)=>data.LastIndexOf((ushort)value);
                public static int Int(ReadOnlySpan<int> data,int value)=>data.LastIndexOf(value);
                public static int Long(ReadOnlySpan<long> data,int value)=>data.LastIndexOf(value);
            }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "reverse.dll"),
            [new("bytes", "Api.Byte"), new("shorts", "Api.Short"), new("ints", "Api.Int"), new("longs", "Api.Long")], optimize);
        var module = NativeLibrary.Load(build.LibraryPath);
        try
        {
            foreach (var (name, width) in new[] { ("bytes", 1), ("shorts", 2), ("ints", 4), ("longs", 8) })
            {
                var search = Marshal.GetDelegateForFunctionPointer<Search>(NativeLibrary.GetExport(module, name));
                var page = Environment.SystemPageSize;
                var storage = VirtualAlloc(0, (nuint)(3 * page), 0x3000, 0x04);
                Assert.NotEqual(0, storage);
                try
                {
                    Assert.True(VirtualProtect(storage, (nuint)page, 0x01, out _));
                    Assert.True(VirtualProtect(storage + 2 * page, (nuint)page, 0x01, out _));
                    var lanes = 16 / width;
                    foreach (var length in new[] { 0, 1, lanes - 1, lanes, lanes + 1, 2 * lanes + 1 })
                    foreach (var atEnd in new[] { false, true })
                    {
                        var data = storage + page + (atEnd ? page - length * width : 0);
                        Assert.True(VirtualProtect(storage + page, (nuint)page, 0x04, out _));
                        var original = new byte[length * width];
                        Marshal.Copy(original, 0, data, original.Length);
                        Assert.True(VirtualProtect(storage + page, (nuint)page, 0x02, out _));
                        Assert.Equal(-1, search(data, length, 1));
                        for (var position = 0; position < length; position++)
                        {
                            Assert.True(VirtualProtect(storage + page, (nuint)page, 0x04, out _));
                            // Little endian integral 1 for each supported storage width.
                            Marshal.WriteByte(data, position * width, 1);
                            original[position * width] = 1;
                            Assert.True(VirtualProtect(storage + page, (nuint)page, 0x02, out _));
                            Assert.Equal(position, search(data, length, 1));
                        }
                        var actual = new byte[original.Length];
                        Marshal.Copy(data, actual, 0, actual.Length);
                        Assert.Equal(original, actual);
                    }
                    Assert.Equal(-1, search(storage, 0, 1));
                    Assert.Equal(-1, search(storage + 2 * page, 0, 1));
                }
                finally { Assert.True(VirtualFree(storage, 0, 0x8000)); }
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Search(nint source, int length, int value);
    [DllImport("kernel32", SetLastError = true)] private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protection);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualProtect(nint address, nuint size, uint protection, out uint old);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualFree(nint address, nuint size, uint type);
}
