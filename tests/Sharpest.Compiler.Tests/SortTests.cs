using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SortTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    private static IEnumerable<(string Type, string Low, string Middle, string High)> Scalars()
    {
        yield return ("byte", "0", "128", "byte.MaxValue");
        yield return ("sbyte", "sbyte.MinValue", "0", "sbyte.MaxValue");
        yield return ("short", "short.MinValue", "0", "short.MaxValue");
        yield return ("ushort", "0", "32768", "ushort.MaxValue");
        yield return ("char", "'\\0'", "'\\ud800'", "'\\uffff'");
        yield return ("int", "int.MinValue", "0", "int.MaxValue");
        yield return ("uint", "0", "2147483648u", "uint.MaxValue");
        yield return ("long", "long.MinValue", "0", "long.MaxValue");
        yield return ("ulong", "0", "9223372036854775808ul", "ulong.MaxValue");
        yield return ("nint", "nint.MinValue", "0", "nint.MaxValue");
        yield return ("nuint", "0", "(nuint)9223372036854775808ul", "nuint.MaxValue");
        yield return ("float", "float.NegativeInfinity", "-0.0f", "float.PositiveInfinity");
        yield return ("double", "double.NegativeInfinity", "-0.0", "double.PositiveInfinity");
    }

    private static string ScalarBody(string type, string low, string middle, string high) => $$"""
        {{type}} low={{low}},middle={{middle}},high={{high}};
        Span<{{type}}> input=stackalloc {{type}}[]{high,low,middle,low};
        List<{{type}}> list=new(8){high,low,middle,low};
        input.Sort();list.Sort();
        if(input[0]!=low||input[1]!=low||input[2]!=middle||input[3]!=high)return 1;
        if(list[0]!=low||list[1]!=low||list[2]!=middle||list[3]!=high||list.Count!=4||list.Capacity!=8)return 2;
        return input.BinarySearch(high)==3&&list.BinarySearch(high)==3?7:0;
        """;

    public static IEnumerable<object[]> Values()
    {
        foreach (var (type, low, middle, high) in Scalars())
            yield return [type, Source(ScalarBody(type, low, middle, high)), 1];
        yield return ["bool", Source("Span<bool> input=stackalloc bool[]{true,false,true,false};List<bool> list=new(8){true,false,true,false};input.Sort();list.Sort();return !input[0]&&!input[1]&&input[2]&&input[3]&&!list[0]&&!list[1]&&list[2]&&list[3]?7:0;"), 1];
        yield return ["empty", Source("Span<int>.Empty.Sort();List<int> list=new();list.Sort();return list.Count==0&&list.Capacity==0?7:0;"), 0];
        yield return ["reserved_empty", Source("List<int> list=new(9);list.Sort();return list.Count==0&&list.Capacity==9?7:0;"), 1];
        yield return ["singleton", Source("int[] input=[7];input.AsSpan().Sort();return input[0];"), 1];
        yield return ["slice", Source("int[] input=[99,7,3,5,1,88];input.AsSpan(1,4).Sort();return input[0]==99&&input[1]==1&&input[2]==3&&input[3]==5&&input[4]==7&&input[5]==88?7:0;"), 1];
        yield return ["prefix", Source("List<int> list=new(8){5,1,3,-99};list.RemoveAt(3);list.Sort();if(list[0]!=1||list[1]!=3||list[2]!=5||list.Count!=3||list.Capacity!=8)return 1;list.Clear();list.Sort();list.Add(7);return list[0];"), 1];
        yield return ["receiver_once", Source("int[] input=[3,1];int trace=0;Once(input,ref trace).Sort();return trace==1&&input[0]==1&&input[1]==3?7:0;", "static Span<int> Once(Span<int> input,ref int trace){trace++;return input;}"), 1];
        yield return ["list_receiver_once", Source("List<int> list=new(){3,1};int trace=0;Once(ref list,ref trace).Sort();return trace==1&&list[0]==1?7:0;", "static ref List<int> Once(ref List<int> list,ref int trace){trace++;return ref list;}"), 1];
        yield return ["field", Source("Holder holder=new(){Values=new(){3,1}};holder.Values.Sort();return holder.Values[0]==1&&holder.Values[1]==3?7:0;", types: "class Holder{public List<int> Values;}"), 2];
        yield return ["mutable_alias", Source("List<int> list=new(){3,1};ref List<int> alias=ref list;alias.Sort();return list[0]==1?7:0;"), 1];
        yield return ["last_shared_use", Source("int[] input=[3,1];ref readonly int first=ref input[0];int before=first;input.AsSpan().Sort();return before==3&&input[0]==1?7:0;"), 1];
        yield return ["move_after", Source("List<int> list=new(){3,1};list.Sort();List<int> moved=list;return moved[0]==1&&moved[1]==3?7:0;"), 1];
        yield return ["temporary", Source("Make().Sort();return 7;", "static List<int> Make()=>new(){3,1};"), 1];
        yield return ["generic", Source("int[] input=[3,1];Order(input.AsSpan());return input[0]==1?7:0;", "static void Order<T>(Span<T> input) where T:unmanaged{input.Sort();}"), 1];
        yield return ["user_methods", Source("Other value=default;int[] input=[3];value.Sort();return value.Value==7&&input.Sort()==3?7:0;", types: "struct Other{public int Value;public void Sort(){Value=7;}}static class Extensions{public static int Sort(this int[] input)=>input[0];}"), 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Scalar_sort_matches_csharp_and_preserves_resources(string name, string source, int allocations)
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

    private static string FloatingBody(string type)
    {
        var fromBits = type == "float" ? "Int32BitsToSingle" : "Int64BitsToDouble";
        var toBits = type == "float" ? "SingleToInt32Bits" : "DoubleToInt64Bits";
        var bits = type == "float" ? "int" : "long";
        var nan1 = type == "float" ? "0x7fc00001" : "0x7ff8000000000001";
        var nan2 = type == "float" ? "unchecked((int)0xffc00002)" : "unchecked((long)0xfff8000000000002)";
        var negativeZero = type == "float" ? "int.MinValue" : "long.MinValue";
        return $$"""
            {{type}} a=BitConverter.{{fromBits}}({{nan1}}),b=BitConverter.{{fromBits}}({{nan2}});
            {{type}} negativeZero=BitConverter.{{fromBits}}({{negativeZero}});
            Span<{{type}}> input=stackalloc {{type}}[65];
            for(int i=0;i<65;i++)input[i]=i%5==0?a:i%5==1?b:i%5==2?negativeZero:i%5==3?0:1;
            input.Sort();int first=0,second=0,negative=0,positive=0,ones=0;
            for(int i=0;i<65;i++){
                {{bits}} value=BitConverter.{{toBits}}(input[i]);
                if(value=={{nan1}})first++;else if(value=={{nan2}})second++;else if(value=={{negativeZero}})negative++;else if(value==0)positive++;else if(input[i]==1)ones++;else return 1;
                if(i<26&&!{{type}}.IsNaN(input[i])||i>=26&&i<52&&input[i]!=0||i>=52&&input[i]!=1)return 2;
            }
            return first==13&&second==13&&negative==13&&positive==13&&ones==13&&input.BinarySearch({{type}}.NaN)>=0?7:0;
            """;
    }

    [Theory]
    [InlineData("float")]
    [InlineData("double")]
    public void Floating_sort_preserves_nan_payloads_and_signed_zero_bits(string type)
    {
        var source = Source(FloatingBody(type));
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("Span<int>.Empty.Sort(1);", "SHP1004")]
    [InlineData("Span<int>.Empty.Sort<int>();", "SHP3045")]
    [InlineData("ReadOnlySpan<int> input=[3,1];input.Sort();", "OWN2006")]
    [InlineData("List<int> list=new();list.Sort(0,0,null,0);", "SHP3015")]
    [InlineData("List<int> list=new();list.Sort<int>();", "SHP3015")]
    [InlineData("List<Pair> list=new();list.Sort();", "SHP3015")]
    [InlineData("Span<Pair> input=stackalloc Pair[0];input.Sort();", "SHP3045")]
    [InlineData("List<int?> list=new();list.Sort();", "SHP3015")]
    [InlineData("Span<Pair> input=stackalloc Pair[0];Order(input);", "SHP3045")]
    [InlineData("List<int> list;list.Sort();", "SHP2001")]
    [InlineData("List<int> list=new();Read(in list);", "SHP3006")]
    [InlineData("List<int> list=new(){3,1};List<int> moved=list;list.Sort();", "OWN2001")]
    [InlineData("List<int> list=new(){3,1};ref readonly int value=ref list[0];list.Sort();return value;", "OWN2002")]
    [InlineData("int[] data=[3,1];ReadOnlySpan<int> input=data;data.AsSpan().Sort();return input[0];", "OWN2002")]
    [InlineData("Holder holder=new(){Values=new(){3,1}};ref readonly int value=ref holder.Values[0];holder.Values.Sort();return value;", "OWN2002")]
    public void Invalid_calls_and_live_borrow_conflicts_are_rejected(string body, string code)
    {
        var methods = body.Contains("Read(in list)", StringComparison.Ordinal) ? "static void Read(in List<int> list){list.Sort();}" : "";
        var compilation = FrontendTests.Compile(Source(body + "return 0;", methods + "static void Order<T>(Span<T> input) where T:unmanaged{input.Sort();}", "struct Pair{public int Value;}struct Holder{public List<int> Values;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    private static string MatrixBody(string type) => $$"""
        Span<{{type}}> input=stackalloc {{type}}[257];
        int[] lengths=[0,1,2,15,16,17,31,32,33,65,129,257];
        for(int sample=0;sample<lengths.Length;sample++)for(int shape=0;shape<5;shape++){
            int n=lengths[sample];
            for(int i=0;i<n;i++){
                int value=shape==0?i:shape==1?n-i-1:shape==2?3:shape==3?(i<n/2?i:n-i-1):(i*37+11)%n;
                input[i]=({{type}})value;
            }
            input[..n].Sort();
            for(int i=1;i<n;i++)if(input[i-1]>input[i])return 1;
            if(shape<2)for(int i=0;i<n;i++)if(input[i]!=({{type}})i)return 2;
            if(shape==2)for(int i=0;i<n;i++)if(input[i]!=({{type}})3)return 3;
            if(shape==3)for(int i=0;i<n;i++)if(input[i]!=({{type}})(i/2))return 4;
            if(shape==4)for(int i=0;i<n;i++)if(input[i]!=({{type}})i)return 5;
        }
        return 7;
        """;

    [Theory]
    [InlineData("int")]
    [InlineData("double")]
    public void Short_lengths_and_partition_shapes_sort_correctly(string type)
    {
        var source = Source(MatrixBody(type));
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Fact]
    public void Helpers_are_emitted_on_demand_without_heap_calls()
    {
        var unused = FrontendTests.Compile(Source("return 0;"));
        Assert.DoesNotContain("@sharpest_sort_", unused.EmitLlvm());
        var used = Compilation.CreateLibrary(new SourceFile("sort.sp", "using System;static class Api{public static void Signed(Span<int> data){data.Sort();}public static void Unsigned(Span<uint> data){data.Sort();}}"));
        Assert.True(used.Success, string.Join("\n", used.Diagnostics));
        var llvm = used.EmitLibraryLlvm([new("signed", "Api.Signed"), new("unsigned", "Api.Unsigned")]);
        Assert.Contains("define internal void @sharpest_sort_i32_s(", llvm);
        Assert.Contains("define internal void @sharpest_sort_i32_u(", llvm);
        Assert.DoesNotContain("@HeapAlloc", llvm);
        Assert.DoesNotContain("@HeapFree", llvm);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_release_scalar_types_and_partition_shapes_match(bool optimize)
    {
        var members = Scalars().Select((s, i) => $"static int Scalar{i}(){{{ScalarBody(s.Type, s.Low, s.Middle, s.High)}}}").ToArray();
        var calls = string.Concat(Enumerable.Range(0, members.Length).Select(i => $"if(Scalar{i}()!=7)return {i + 1};"));
        var source = Source(calls + "Span<bool> flags=stackalloc bool[65];for(int i=0;i<65;i++)flags[i]=i%2==1;flags.Sort();for(int i=0;i<65;i++)if(flags[i]!=(i>=33))return 80;return IntMatrix()==7&&DoubleMatrix()==7&&FloatBits()==7&&DoubleBits()==7?0:90;", string.Concat(members) +
            "static int IntMatrix(){" + MatrixBody("int") + "}static int DoubleMatrix(){" + MatrixBody("double") +
            "}static int FloatBits(){" + FloatingBody("float") + "}static int DoubleBits(){" + FloatingBody("double") + "}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "sort.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_short_guarded_ranges_and_forced_heap_fallback_preserve_elements(bool optimize)
    {
        var types = new[] { (Name: "bytes", Type: "byte", Width: 1, Kind: "i8_u"),
            (Name: "chars", Type: "char", Width: 2, Kind: "i16_u"),
            (Name: "longs", Type: "long", Width: 8, Kind: "i64_s"),
            (Name: "doubles", Type: "double", Width: 8, Kind: "double") };
        var compilation = Compilation.CreateLibrary(new SourceFile("guarded-sort.sp", "using System;static class Api{" +
            string.Concat(types.Select(t => $"public static void {t.Name}(Span<{t.Type}> data){{data.Sort();}}")) + "}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var exports = types.Select(t => new NativeExport(t.Name, "Api." + t.Name)).ToArray();
        // Test-only exports force the existing introsort depth to zero; production APIs gain no switch.
        var ir = compilation.EmitLibraryLlvm(exports) + string.Concat(types.Select(t => $$"""

            define dllexport void @heap_{{t.Name}}(ptr %data, i32 %length) {
              %count = zext i32 %length to i64
              call void @sharpest_sort_{{t.Kind}}_intro(ptr %data, i64 %count, i32 0)
              ret void
            }
            """));
        using var directory = new TestDirectory();
        var stem = Path.Combine(directory.Path, "guarded-sort");
        NativeLlvm.EmitObject(ir, stem + ".obj", optimize, compilation.Lir!.LayoutTypes);
        var toolchain = NativeToolchain.Discover();
        var arguments = new List<string> { "/nologo", "/machine:x64", "/dll", "/noentry", "/nodefaultlib", "/out:" + stem + ".dll",
            stem + ".obj", toolchain.Kernel32Path, toolchain.ResolveRuntimeLibrary(), toolchain.ResolveMemoryLibrary() };
        arguments.AddRange(exports.Select(e => $"/export:{e.Name}=sharpest_export_{e.Name}"));
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath, arguments, TimeSpan.FromSeconds(10));
        Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
        nint module = NativeLibrary.Load(stem + ".dll");
        try
        {
            foreach (var (name, _, width, _) in types)
            foreach (bool forced in new[] { false, true })
            {
                var sort = Marshal.GetDelegateForFunctionPointer<SortBuffer>(NativeLibrary.GetExport(module, (forced ? "heap_" : "") + name));
                var floating = name == "doubles";
                int Compare(long left, long right) => floating
                    ? BitConverter.Int64BitsToDouble(left).CompareTo(BitConverter.Int64BitsToDouble(right)) : left.CompareTo(right);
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
                        nint input = memory + page + (atEnd ? page - length * width : 0);
                        Assert.True(VirtualProtect(memory + page, (nuint)page, 0x04, out _));
                        var original = new long[length];
                        for (int i = 0; i < length; i++)
                        {
                            long bits = floating ? (i % 7) switch {
                                0 => 0x7ff8000000000001L, 1 => unchecked((long)0xfff8000000000002UL), 2 => long.MinValue,
                                3 => 0, _ => BitConverter.DoubleToInt64Bits(length - i) }
                                : width == 8 ? i % 3 == 0 ? long.MinValue : i % 3 == 1 ? long.MaxValue : length - i
                                : (length - i) * 577L & (width == 1 ? 255 : 65535);
                            original[i] = bits;
                            if (width == 1) Marshal.WriteByte(input, i, (byte)bits);
                            else if (width == 2) Marshal.WriteInt16(input, i * 2, unchecked((short)bits));
                            else Marshal.WriteInt64(input, i * 8, bits);
                        }
                        sort(input, length);
                        var actual = new long[length];
                        for (int i = 0; i < length; i++) actual[i] = width == 1 ? Marshal.ReadByte(input, i)
                            : width == 2 ? unchecked((ushort)Marshal.ReadInt16(input, i * 2)) : Marshal.ReadInt64(input, i * 8);
                        var expected = original.OrderBy(value => value, Comparer<long>.Create(Compare)).ToArray();
                        for (int i = 0; i < length; i++) Assert.Equal(0, Compare(expected[i], actual[i]));
                        Assert.Equal(original.Order(), actual.Order());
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
