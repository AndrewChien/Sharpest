using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BinarySearchTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    private static IEnumerable<(string Type, string Low, string Middle, string High, string Missing)> Scalars()
    {
        yield return ("byte", "0", "128", "byte.MaxValue", "129");
        yield return ("sbyte", "sbyte.MinValue", "0", "sbyte.MaxValue", "1");
        yield return ("short", "short.MinValue", "0", "short.MaxValue", "1");
        yield return ("ushort", "0", "32768", "ushort.MaxValue", "32769");
        yield return ("char", "'\\0'", "'\\ud800'", "'\\uffff'", "'\\ud801'");
        yield return ("int", "int.MinValue", "0", "int.MaxValue", "1");
        yield return ("uint", "0", "2147483648u", "uint.MaxValue", "2147483649u");
        yield return ("long", "long.MinValue", "0", "long.MaxValue", "1");
        yield return ("ulong", "0", "9223372036854775808ul", "ulong.MaxValue", "9223372036854775809ul");
        yield return ("nint", "nint.MinValue", "0", "nint.MaxValue", "1");
        yield return ("nuint", "0", "(nuint)9223372036854775808ul", "nuint.MaxValue", "(nuint)9223372036854775809ul");
        yield return ("float", "float.NegativeInfinity", "-0.0f", "float.PositiveInfinity", "1f");
        yield return ("double", "double.NegativeInfinity", "-0.0", "double.PositiveInfinity", "1.0");
    }

    private static string ScalarBody(string type, string low, string middle, string high, string missing) => $$"""
        {{type}} low={{low}},middle={{middle}},high={{high}},missing={{missing}};
        ReadOnlySpan<{{type}}> input=[{{low}},{{middle}},{{high}}];
        Span<{{type}}> writable=stackalloc {{type}}[]{ {{low}},{{middle}},{{high}} };
        List<{{type}}> list=new(9){ {{low}},{{middle}},{{high}} };
        if(input.BinarySearch(low)!=0||input.BinarySearch(comparable:middle)!=1||input.BinarySearch(high)!=2||input.BinarySearch(missing)!=~2)return 1;
        if(writable.BinarySearch(low)!=0||writable.BinarySearch(middle)!=1||writable.BinarySearch(high)!=2||writable.BinarySearch(missing)!=~2)return 2;
        if(list.BinarySearch(low)!=0||list.BinarySearch(item:middle)!=1||list.BinarySearch(high)!=2||list.BinarySearch(missing)!=~2)return 3;
        if(input[1..].BinarySearch(low)!=~0||input[1..].BinarySearch(high)!=1||ReadOnlySpan<{{type}}>.Empty.BinarySearch(middle)!=~0)return 4;
        return 7;
        """;

    public static IEnumerable<object[]> Values()
    {
        foreach (var (type, low, middle, high, missing) in Scalars())
            yield return [type, Source(ScalarBody(type, low, middle, high, missing)), 1];
        yield return ["bool", Source("ReadOnlySpan<bool> input=[false,true];Span<bool> writable=stackalloc bool[]{false,true};List<bool> list=new(9){false,true};return input.BinarySearch(false)==0&&input.BinarySearch(true)==1&&writable.BinarySearch(true)==1&&list.BinarySearch(false)==0&&list.BinarySearch(true)==1&&input[..1].BinarySearch(true)==~1&&input[1..].BinarySearch(false)==~0?7:0;"), 1];
        yield return ["prefix", Source("List<int> list=new(9){1,3,5};list.RemoveAt(2);if(list.BinarySearch(0)!=~0||list.BinarySearch(2)!=~1||list.BinarySearch(5)!=~2)return 1;list.Clear();if(list.BinarySearch(0)!=~0)return 2;list.Add(7);return list.BinarySearch(7)==0&&list.BinarySearch(8)==~1?7:0;"), 1];
        yield return ["empty_list", Source("List<int> list=new();return list.BinarySearch(item:7)==~0?7:0;"), 0];
        yield return ["empty_order", Source("int trace=0;int index=ReadOnlySpan<int>.Empty.BinarySearch(comparable:Next(ref trace));return index==~0&&trace==2?7:0;", "static int Next(ref int trace){trace=trace*10+2;return 7;}"), 0];
        yield return ["receiver_once", Source("int trace=0;int index=Input(ref trace).BinarySearch(Next(ref trace));return index==1&&trace==12?7:0;", "static ReadOnlySpan<int> Input(ref int trace){trace=trace*10+1;return[1,7,9];}static int Next(ref int trace){trace=trace*10+2;return 7;}"), 0];
        yield return ["temporary", Source("int trace=0;int index=Make(ref trace).BinarySearch(Next(ref trace));return index==0&&trace==12?7:0;", "static List<int> Make(ref int trace){trace=trace*10+1;return new(){7};}static int Next(ref int trace){trace=trace*10+2;return 7;}"), 1];
        yield return ["borrowed_field", Source("Holder holder=new(){Values=new(){1,7,9}};int result=Read(in holder.Values);holder.Values.Clear();return result==1&&holder.Values.Count==0?7:0;", "static int Read(in List<int> list)=>list.BinarySearch(7);", "struct Holder{public List<int> Values;}"), 1];
        yield return ["move_after", Source("List<int> list=new(){7};int index=list.BinarySearch(7);List<int> moved=list;return index==0&&moved.BinarySearch(7)==0?7:0;"), 1];
        yield return ["ignored", Source("Span<int> input=stackalloc int[]{1,7};input.BinarySearch(7);List<int> list=new(){7};list.BinarySearch(7);return 7;"), 1];
        yield return ["conversion", Source("ReadOnlySpan<int> input=[1,7];List<int> list=new(){1,7};byte value=7;return input.BinarySearch((int)value)==1&&list.BinarySearch(new Needle{Value=7})==1?7:0;", types: "struct Needle{public int Value;public static implicit operator int(Needle item)=>item.Value;}"), 1];
        yield return ["user_method", Source("Other value=default;int[] data=[7];return value.BinarySearch(7)==7&&data.BinarySearch(7)==7?7:0;", types: "struct Other{public readonly int BinarySearch(int value)=>value;}static class Extensions{public static int BinarySearch(this int[] data,int value)=>data[0];}"), 1];
        yield return ["generic", Source("Query<bool> query=default;ReadOnlySpan<int> input=[1,7,9];return query.Find(input)==1?7:0;", types: "struct Query<T>{public readonly int Find(ReadOnlySpan<int> input)=>input.BinarySearch(7);}"), 0];
        yield return ["duplicates", Source("ReadOnlySpan<int> input=[1,3,3,3,5];List<int> list=new(5){1,3,3,3,5};int a=input.BinarySearch(3),b=list.BinarySearch(3);return a>=1&&a<=3&&b>=1&&b<=3&&input.BinarySearch(4)==~4&&list.BinarySearch(4)==~4?7:0;"), 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Default_search_matches_csharp_without_query_allocations(string name, string source, int allocations)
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

    private static string FloatingBody(string type) => $$"""
        ReadOnlySpan<{{type}}> input=[{{type}}.NaN,-{{type}}.NaN,{{type}}.NegativeInfinity,-1,-0.0,0.0,1,{{type}}.PositiveInfinity];
        List<{{type}}> list=new(12){ {{type}}.NaN,-{{type}}.NaN,{{type}}.NegativeInfinity,-1,-0.0,0.0,1,{{type}}.PositiveInfinity };
        {{type}} zeroValue=0,below=-2,above=2;
        int nan=input.BinarySearch({{type}}.NaN),zero=input.BinarySearch(zeroValue),listNan=list.BinarySearch(-{{type}}.NaN),listZero=list.BinarySearch(-0.0);
        if(nan<0||nan>1||zero<4||zero>5||listNan<0||listNan>1||listZero<4||listZero>5)return 1;
        if(input.BinarySearch(below)!=~3||input.BinarySearch(above)!=~7||list.BinarySearch(-2)!=~3||list.BinarySearch(2)!=~7)return 2;
        if(input[2..].BinarySearch({{type}}.NaN)!=~0||input[..2].BinarySearch(zeroValue)!=~2||list.BinarySearch({{type}}.NegativeInfinity)!=2||list.BinarySearch({{type}}.PositiveInfinity)!=7)return 3;
        return 7;
        """;

    [Theory]
    [InlineData("float")]
    [InlineData("double")]
    public void Floating_default_order_places_nan_before_numbers_and_equates_signed_zero(string type)
    {
        // Contextual float literals still need their suffix in the common C# source.
        var source = Source(FloatingBody(type).Replace("0.0", type == "float" ? "0.0f" : "0.0"));
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("List<int> list=new();return list.BinarySearch();", "SHP3015")]
    [InlineData("List<int> list=new();return list.BinarySearch(0,0,7);", "SHP3015")]
    [InlineData("List<int> list=new();return list.BinarySearch(value:7);", "SHP3015")]
    [InlineData("List<int> list=new();return list.BinarySearch<int>(7);", "SHP3015")]
    [InlineData("List<int> list=new();int value=7;return list.BinarySearch(ref value);", "SHP3015")]
    [InlineData("List<Pair> list=new();return list.BinarySearch(default);", "SHP3015")]
    [InlineData("ReadOnlySpan<int> input=[7];return input.BinarySearch();", "SHP3045")]
    [InlineData("ReadOnlySpan<int> input=[7];return input.BinarySearch(7,0);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> input=[7];return input.BinarySearch(item:7);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> input=[7];return input.BinarySearch(value:7);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> input=[7];return input.BinarySearch<int>(7);", "SHP3045")]
    [InlineData("ReadOnlySpan<int> input=[7];int value=7;return input.BinarySearch(in value);", "SHP3045")]
    [InlineData("ReadOnlySpan<Pair> input=[];return input.BinarySearch(default);", "SHP3045")]
    [InlineData("List<int?> list=new();return list.BinarySearch(null);", "SHP3015")]
    [InlineData("List<int> list=new();return list.BinarySearch(true);", "SHP1004")]
    [InlineData("ReadOnlySpan<byte> input=[7];return input.BinarySearch(256);", "SHP1004")]
    [InlineData("List<int> list;return list.BinarySearch(7);", "SHP2001")]
    [InlineData("ReadOnlySpan<int> input;return input.BinarySearch(7);", "SHP3013")]
    [InlineData("List<int> list=new();int value;return list.BinarySearch(value);", "SHP2001")]
    [InlineData("List<int> list=new(){7};List<int> moved=list;return list.BinarySearch(7);", "OWN2001")]
    [InlineData("List<int> list=new(){7};return list.BinarySearch(Change(ref list));", "OWN2002")]
    [InlineData("List<int> list=new(){7};return list.BinarySearch(Consume(list));", "OWN2002")]
    [InlineData("int[] data=[7];return data.AsSpan().BinarySearch(Replace(ref data));", "OWN2002")]
    [InlineData("int[] data=[7];ReadOnlySpan<int> input=data;return input.BinarySearch(Mutate(data));", "OWN2002")]
    [InlineData("Holder holder=new(){Values=new(){7}};return holder.Values.BinarySearch(Change(ref holder.Values));", "OWN2002")]
    public void Invalid_shapes_types_and_source_invalidation_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body,
            "static int Change(ref List<int> list){list.Add(7);return 7;}static int Consume(List<int> list)=>list.Count;static int Replace(ref int[] data){data=[3];return 3;}static int Mutate(Span<int> data){data[0]=3;return 3;}",
            "struct Pair{public int Value;}struct Holder{public List<int> Values;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Search_results_below_minus_one_are_not_folded_away()
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<int> input=[1,3,5];int result=input.BinarySearch(4);return result < -1 ? 7 : 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Contains("icmp slt i32", compilation.EmitLlvm());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Lir_source_and_value_require_initialization(int missing)
    {
        var location = new SourceLocation("search.sp", 1, 1);
        var input = new Slot(0, "source", new SpanTypeSymbol(TypeSymbol.Int, true), location);
        var value = new Slot(1, "value", TypeSymbol.Int, location);
        var result = new Slot(2, "result", TypeSymbol.Int, location);
        var main = new FunctionSymbol(0, "Main", "Program", TypeSymbol.Int, [], location);
        var block = new LirBlock(0) { Terminator = new LirReturn(Operand.Int(0), location) };
        foreach (var slot in new[] { input, value }.Where(slot => slot.Id != missing)) block.Instructions.Add(new LirDefault(slot, location));
        block.Instructions.Add(new LirBinarySearch(result, new(input, []), Operand.From(value), location));
        var diagnostics = new DiagnosticBag();
        DefiniteAssignment.Check(new([new(main, [input, value, result], [block])], main, []), diagnostics);
        Assert.Contains(diagnostics.Items, diagnostic => diagnostic.Code == "SHP2001");
    }

    [Fact]
    public void Helpers_are_on_demand_signedness_specific_and_do_not_allocate()
    {
        var unused = FrontendTests.Compile(Source("return 0;"));
        Assert.DoesNotContain("@sharpest_binary_search", unused.EmitLlvm());
        var used = FrontendTests.Compile(Source("ReadOnlySpan<int> signed=[-1,1];ReadOnlySpan<uint> unsigned=[0,uint.MaxValue];return signed.BinarySearch(1)+unsigned.BinarySearch(uint.MaxValue);"));
        Assert.True(used.Success, string.Join("\n", used.Diagnostics));
        var llvm = used.EmitLlvm();
        Assert.Contains("define internal i32 @sharpest_binary_search_i32_s", llvm);
        Assert.Contains("define internal i32 @sharpest_binary_search_i32_u", llvm);
        Assert.DoesNotContain("@HeapAlloc", llvm);
        Assert.DoesNotContain("@HeapFree", llvm);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_release_scalar_orders_insertions_and_bounded_lengths_match(bool optimize)
    {
        var bodies = Scalars().Select((s, i) => $"static int Scalar{i}(){{{ScalarBody(s.Type, s.Low, s.Middle, s.High, s.Missing)}}}").ToArray();
        var calls = string.Concat(Enumerable.Range(0, bodies.Length).Select(i => $"if(Scalar{i}()!=7)return {i + 1};"));
        var body = """
            for(int n=0;n<=33;n++){
                List<int> list=new(n+3);int[] data=new int[n];
                for(int i=0;i<n;i++){list.Add(i*2);data[i]=i*2;}
                ReadOnlySpan<int> input=data;
                for(int value=-1;value<=n*2+1;value++){
                    int insertion=value<0?0:(value+1)/2;
                    if(insertion>n)insertion=n;
                    int expected=value>=0&&value<n*2&&value%2==0?value/2:~insertion;
                    int index=input.BinarySearch(value);
                    if(index!=expected||list.BinarySearch(value)!=expected)return 80;
                    if(expected < -1 && index >= -1)return 81;
                }
            }
            Span<bool> flags=stackalloc bool[]{false,true};
            return flags.BinarySearch(false)==0&&flags.BinarySearch(true)==1&&FloatOrder()==7&&DoubleOrder()==7?0:90;
            """;
        var source = Source(calls + body, string.Concat(bodies) +
            "static int FloatOrder(){" + FloatingBody("float").Replace("0.0", "0.0f") + "}static int DoubleOrder(){" + FloatingBody("double") + "}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "binary-search.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_short_readonly_guarded_ranges_are_not_overread_or_written(bool optimize)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("guarded-binary.sp", """
            using System;static class Api{
                public static int Byte(ReadOnlySpan<byte> input,int value)=>input.BinarySearch((byte)value);
                public static int Char(ReadOnlySpan<char> input,int value)=>input.BinarySearch((char)value);
                public static int Double(ReadOnlySpan<double> input,int value)=>input.BinarySearch((double)value);
            }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "binary-search.dll"),
            [new("bytes", "Api.Byte"), new("chars", "Api.Char"), new("doubles", "Api.Double")], optimize);
        nint module = NativeLibrary.Load(build.LibraryPath);
        try
        {
            foreach (var (name, width) in new[] { ("bytes", 1), ("chars", 2), ("doubles", 8) })
            {
                var search = Marshal.GetDelegateForFunctionPointer<Search>(NativeLibrary.GetExport(module, name));
                Assert.Equal(~0, search(0, 0, 7));
                int page = Environment.SystemPageSize;
                nint memory = VirtualAlloc(0, (nuint)(page * 3), 0x3000, 0x04);
                Assert.NotEqual(0, memory);
                try
                {
                    Assert.True(VirtualProtect(memory, (nuint)page, 0x01, out _));
                    Assert.True(VirtualProtect(memory + page * 2, (nuint)page, 0x01, out _));
                    foreach (int length in new[] { 0, 1, 2, 3, 7, 8, 9, 17, 33 })
                    foreach (bool atEnd in new[] { false, true })
                    {
                        nint input = memory + page + (atEnd ? page - length * width : width);
                        Assert.True(VirtualProtect(memory + page, (nuint)page, 0x04, out _));
                        for (int i = 0; i < length; i++)
                        {
                            if (width == 1) Marshal.WriteByte(input, i, (byte)(i * 2));
                            else if (width == 2) Marshal.WriteInt16(input, i * 2, (short)(i * 2));
                            else Marshal.WriteInt64(input, i * 8, BitConverter.DoubleToInt64Bits(i * 2));
                        }
                        var before = new byte[length * width];
                        Marshal.Copy(input, before, 0, before.Length);
                        Assert.True(VirtualProtect(memory + page, (nuint)page, 0x02, out _));
                        for (int value = 0; value <= length * 2; value++)
                            Assert.Equal(value < length * 2 && value % 2 == 0 ? value / 2 : ~((value + 1) / 2), search(input, length, value));
                        var after = new byte[before.Length];
                        Marshal.Copy(input, after, 0, after.Length);
                        Assert.Equal(before, after);
                    }
                    Assert.Equal(~0, search(memory, 0, 7));
                }
                finally { Assert.True(VirtualFree(memory, 0, 0x8000)); }
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Search(nint source, int length, int value);
    [DllImport("kernel32", SetLastError = true)] private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protection);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualProtect(nint address, nuint size, uint protection, out uint previous);
    [DllImport("kernel32", SetLastError = true)] private static extern bool VirtualFree(nint address, nuint size, uint type);
}
