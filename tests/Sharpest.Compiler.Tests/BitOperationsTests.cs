using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BitOperationsTests
{
    private static string Source(string body, string members = "", string imports = "using System;using System.Numerics;") =>
        imports + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Shared()
    {
        foreach (var type in new[] { "uint", "ulong", "nuint" })
        {
            var width = type == "uint" ? 32 : 64;
            var prefix = $"{type} zero=0,one=1,top=one<<{width - 1},all=~zero;";
            yield return [$"{type}_population", Source(prefix + $"return BitOperations.PopCount(zero)==0&&BitOperations.PopCount(top)==1&&BitOperations.PopCount(all)=={width}?7:1;")];
            yield return [$"{type}_leading", Source(prefix + $"return BitOperations.LeadingZeroCount(zero)=={width}&&BitOperations.LeadingZeroCount(one)=={width - 1}&&BitOperations.LeadingZeroCount(top)==0?7:1;")];
            yield return [$"{type}_trailing", Source(prefix + $"return BitOperations.TrailingZeroCount(zero)=={width}&&BitOperations.TrailingZeroCount(top)=={width - 1}&&BitOperations.TrailingZeroCount(all)==0?7:1;")];
            yield return [$"{type}_rotate_left", Source(prefix + $"return BitOperations.RotateLeft(top|one,1)==3&&BitOperations.RotateLeft(one,-1)==top&&BitOperations.RotateLeft(one,{width})==one&&BitOperations.RotateLeft(one,int.MinValue)==one?7:1;")];
            yield return [$"{type}_rotate_right", Source(prefix + $"return BitOperations.RotateRight(one,1)==top&&BitOperations.RotateRight(top,-1)==one&&BitOperations.RotateRight(one,-{width})==one&&BitOperations.RotateRight(one,int.MaxValue)==2?7:1;")];
            yield return [$"{type}_log", Source(prefix + $"return BitOperations.Log2(zero)==0&&BitOperations.Log2(one)==0&&BitOperations.Log2(({type})3)==1&&BitOperations.Log2(top)=={width - 1}?7:1;")];
            yield return [$"{type}_power", Source(prefix + $"return !BitOperations.IsPow2(zero)&&BitOperations.IsPow2(one)&&BitOperations.IsPow2(top)&&!BitOperations.IsPow2(all)&&!BitOperations.IsPow2(({type})3)?7:1;")];
            yield return [$"{type}_round", Source(prefix + $"return BitOperations.RoundUpToPowerOf2(zero)==0&&BitOperations.RoundUpToPowerOf2(one)==1&&BitOperations.RoundUpToPowerOf2(({type})3)==4&&BitOperations.RoundUpToPowerOf2(top)==top&&BitOperations.RoundUpToPowerOf2(top+one)==0&&BitOperations.RoundUpToPowerOf2(all)==0?7:1;")];
        }
        foreach (var type in new[] { "int", "long", "nint" })
        {
            var width = type == "int" ? 32 : 64;
            var prefix = $"{type} zero=0,one=1,minimum=one<<{width - 1};";
            yield return [$"{type}_trailing", Source(prefix + $"return BitOperations.TrailingZeroCount(zero)=={width}&&BitOperations.TrailingZeroCount(minimum)=={width - 1}&&BitOperations.TrailingZeroCount(({type})(-1))==0?7:1;")];
            yield return [$"{type}_power", Source(prefix + "return !BitOperations.IsPow2(zero)&&BitOperations.IsPow2(one)&&!BitOperations.IsPow2(minimum)&&!BitOperations.IsPow2(-one)?7:1;")];
        }
        yield return ["checked", Source("return checked(BitOperations.RoundUpToPowerOf2(uint.MaxValue))==0&&checked(BitOperations.RotateLeft(0x80000000u,1))==1&&checked(BitOperations.TrailingZeroCount(int.MinValue))==31?7:1;")];
        yield return ["named_once", Source("int trace=0;uint result=BitOperations.RotateLeft(offset:Offset(ref trace),value:Value(ref trace));return result==4&&trace==21?7:1;", "static int Offset(ref int trace){trace=trace*10+2;return 2;}static uint Value(ref int trace){trace=trace*10+1;return 1;}")];
        yield return ["alias", Source("return B.PopCount(15u)+B.LeadingZeroCount(0x20000000u)+B.Log2(2u);", imports:"using B=System.Numerics.BitOperations;")];
        yield return ["namespace_alias", Source("return N.BitOperations.PopCount(127u);", imports:"using N=System.Numerics;")];
        yield return ["static_import", Source("return PopCount(127u);", imports:"using static System.Numerics.BitOperations;")];
        yield return ["global_qualified", Source("return global::System.Numerics.BitOperations.PopCount(127u);", imports:"")];
        yield return ["method_groups", Source("Func<uint,int> count=BitOperations.PopCount;Func<ulong,int,ulong> rotate=BitOperations.RotateLeft;return count((uint)rotate(127UL,64));")];
        yield return ["generic_group", Source("return Apply(BitOperations.PopCount,127u);", "static U Apply<T,U>(Func<T,U> f,T value)=>f(value);")];
        yield return ["runtime_view", Source("ReadOnlySpan<int> values=[BitOperations.PopCount(127u),BitOperations.LeadingZeroCount(0u)];return values[0]==7&&values[1]==32?7:1;")];
        yield return ["source_shadow", "namespace System.Numerics{static class BitOperations{public static int PopCount(uint value)=>7;}}static class Program{static int Main()=>System.Numerics.BitOperations.PopCount(0u);}"];
        yield return ["namespace_shadow", "namespace System.Numerics.BitOperations{static class Value{public static int Read()=>7;}}static class Program{static int Main()=>System.Numerics.BitOperations.Value.Read();}"];
    }

    [Theory]
    [MemberData(nameof(Shared))]
    public void Values_binding_and_resources_match_csharp(string name, string source)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("BitOperations.PopCount()")]
    [InlineData("BitOperations.PopCount(value)")]
    [InlineData("BitOperations.LeadingZeroCount(value)")]
    [InlineData("BitOperations.Log2(value)")]
    [InlineData("BitOperations.RoundUpToPowerOf2(value)")]
    [InlineData("BitOperations.RotateLeft(value,1)")]
    [InlineData("BitOperations.RotateLeft(1u,1L)")]
    [InlineData("BitOperations.PopCount(1f)")]
    [InlineData("BitOperations.PopCount<int>(1u)")]
    [InlineData("BitOperations.PopCount(x:1u)")]
    [InlineData("BitOperations.PopCount(ref unsigned)")]
    [InlineData("BitOperations.PopCount(in unsigned)")]
    [InlineData("BitOperations.RotateRight(1u,count:1)")]
    [InlineData("BitOperations.IsPow2(1d)")]
    [InlineData("BitOperations.Crc32C(0u,(byte)1)")]
    public void Invalid_or_unimplemented_calls_remain_diagnostics(string expression) =>
        Assert.False(FrontendTests.Compile(Source($"int value=1;uint unsigned=1;_={expression};return 0;")).Success);

    [Fact]
    public void Calls_are_not_constants_and_source_paths_do_not_grant_intrinsics()
    {
        Assert.False(FrontendTests.Compile(Source("const int count=BitOperations.PopCount(1u);return count;")).Success);
        Assert.False(FrontendTests.Compile(Source("return 0;", "static int Read(int n=BitOperations.PopCount(1u))=>n;")).Success);
        Assert.False(FrontendTests.Compile(Source("Func<int,int> count=BitOperations.PopCount;return 0;")).Success);
        var shadow = Compilation.Create(new SourceFile("<sharpest-runtime>/BitOperations.sp", "namespace System.Numerics{static class BitOperations{public static int PopCount(uint value)=>7;}}static class Program{static int Main()=>System.Numerics.BitOperations.PopCount(0u);}"));
        Assert.True(shadow.Success, string.Join("\n", shadow.Diagnostics));
        Assert.Equal(7, shadow.Interpret());
    }

    private static readonly string[] Operations = ["PopCount", "LeadingZeroCount", "TrailingZeroCount", "RotateLeft", "RotateRight", "Log2", "RoundUpToPowerOf2", "IsPow2"];

    private static (Compilation Compilation, NativeExport[] Exports) Library()
    {
        var methods = new List<string>();
        var exports = new List<NativeExport>();
        foreach (var type in new[] { "uint", "ulong", "nuint", "int", "long", "nint" })
        foreach (var operation in Operations.Where(op => !new[] { "int", "long", "nint" }.Contains(type) || op is "TrailingZeroCount" or "IsPow2"))
        {
            var name = operation + "_" + type;
            var rotate = operation is "RotateLeft" or "RotateRight";
            var result = rotate || operation == "RoundUpToPowerOf2" ? type : "int";
            methods.Add($"public static {result} {name}({type} value{(rotate ? ",int offset" : "")})=>BitOperations.{operation}(value{(rotate ? ",offset" : "")}){(operation == "IsPow2" ? "?1:0" : "")};");
            exports.Add(new(name, "Api." + name));
        }
        return (Compilation.CreateLibrary(new SourceFile("bits.sp", "using System.Numerics;static class Api{" + string.Join("", methods) + "}")), exports.ToArray());
    }

    [Fact]
    public void Ir_defines_zero_counts_and_modular_rotations_without_static_view_encoding()
    {
        var (library, exports) = Library();
        Assert.True(library.Success, string.Join("\n", library.Diagnostics));
        var ir = library.EmitLibraryLlvm(exports);
        Assert.Equal(30, library.Hir!.Functions.Count(f => f.Symbol.Container == "System.Numerics.BitOperations"));
        foreach (var type in new[] { "i32", "i64" })
        foreach (var operation in new[] { "ctpop", "ctlz", "cttz", "fshl", "fshr" }) Assert.Contains($"call {type} @llvm.{operation}.{type}(", ir);
        Assert.DoesNotContain("i1 true)", ir);
        Assert.DoesNotContain("@HeapAlloc", ir);
        var view = FrontendTests.Compile(Source("ReadOnlySpan<int> values=[BitOperations.PopCount(1u)];return values[0];"));
        Assert.True(view.Success, string.Join("\n", view.Diagnostics));
        Assert.DoesNotContain(view.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions), i => i is LirStaticView);
        var noUse = FrontendTests.Compile("using System.Numerics;using N=System.Numerics;static class Program{static int Main()=>0;}");
        Assert.True(noUse.Success, string.Join("\n", noUse.Diagnostics));
        Assert.DoesNotContain(noUse.Hir!.Functions, f => f.Symbol.Container == "System.Numerics.BitOperations");
        Assert.DoesNotContain("@llvm.ctpop", noUse.EmitLlvm());
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_entries_match_dynamic_bit_patterns_and_offsets(bool optimize)
    {
        var (library, exports) = Library();
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildLibraryAsync(library, Path.Combine(directory.Path,"bits.dll"), exports, optimize);
        var module = NativeLibrary.Load(built.LibraryPath);
        try
        {
            T Load<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));
            uint[] values32 = [0,1,2,3,7,0x7fffffff,0x80000000,0x80000001,uint.MaxValue,0x12345678];
            ulong[] values64 = [0,1,2,3,7,0x7fffffffffffffff,0x8000000000000000,0x8000000000000001,ulong.MaxValue,0x123456789abcdef0];
            int[] offsets = [int.MinValue,-65,-64,-33,-32,-1,0,1,31,32,63,64,65,int.MaxValue];
            foreach (var operation in new[] { "PopCount", "LeadingZeroCount", "TrailingZeroCount", "Log2", "IsPow2" })
            {
                var f32 = Load<Count32>(operation+"_uint"); var f64 = Load<Count64>(operation+"_ulong"); var fn = Load<CountNative>(operation+"_nuint");
                var reference32 = (Func<uint,int>)(operation switch { "PopCount"=>BitOperations.PopCount,"LeadingZeroCount"=>BitOperations.LeadingZeroCount,"TrailingZeroCount"=>BitOperations.TrailingZeroCount,"Log2"=>BitOperations.Log2,_=>value=>BitOperations.IsPow2(value)?1:0 });
                var reference64 = (Func<ulong,int>)(operation switch { "PopCount"=>BitOperations.PopCount,"LeadingZeroCount"=>BitOperations.LeadingZeroCount,"TrailingZeroCount"=>BitOperations.TrailingZeroCount,"Log2"=>BitOperations.Log2,_=>value=>BitOperations.IsPow2(value)?1:0 });
                foreach (var value in values32) Assert.Equal(reference32(value), f32(value));
                foreach (var value in values64) { Assert.Equal(reference64(value),f64(value)); Assert.Equal(reference64(value),fn((nuint)value)); }
            }
            var round32 = Load<Round32>("RoundUpToPowerOf2_uint"); var round64 = Load<Round64>("RoundUpToPowerOf2_ulong"); var roundNative = Load<RoundNative>("RoundUpToPowerOf2_nuint");
            foreach (var value in values32) Assert.Equal(BitOperations.RoundUpToPowerOf2(value),round32(value));
            foreach (var value in values64) { Assert.Equal(BitOperations.RoundUpToPowerOf2(value),round64(value)); Assert.Equal((nuint)BitOperations.RoundUpToPowerOf2(value),roundNative((nuint)value)); }
            foreach (var operation in new[] { "RotateLeft", "RotateRight" })
            {
                var f32 = Load<Rotate32>(operation+"_uint"); var f64 = Load<Rotate64>(operation+"_ulong"); var fn = Load<RotateNative>(operation+"_nuint");
                foreach (var offset in offsets)
                {
                    foreach (var value in values32) Assert.Equal(operation=="RotateLeft"?BitOperations.RotateLeft(value,offset):BitOperations.RotateRight(value,offset),f32(value,offset));
                    foreach (var value in values64)
                    {
                        var expected = operation=="RotateLeft"?BitOperations.RotateLeft(value,offset):BitOperations.RotateRight(value,offset);
                        Assert.Equal(expected,f64(value,offset)); Assert.Equal((nuint)expected,fn((nuint)value,offset));
                    }
                }
            }
            foreach (var operation in new[] { "TrailingZeroCount", "IsPow2" })
            {
                var f32 = Load<Signed32>(operation+"_int"); var f64 = Load<Signed64>(operation+"_long"); var fn = Load<SignedNative>(operation+"_nint");
                foreach (var bits in values32) { var value = unchecked((int)bits); Assert.Equal(operation=="TrailingZeroCount"?BitOperations.TrailingZeroCount(value):BitOperations.IsPow2(value)?1:0,f32(value)); }
                foreach (var bits in values64) { var value = unchecked((long)bits); var expected = operation=="TrailingZeroCount"?BitOperations.TrailingZeroCount(value):BitOperations.IsPow2(value)?1:0; Assert.Equal(expected,f64(value)); Assert.Equal(expected,fn((nint)value)); }
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Count32(uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Count64(ulong value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CountNative(nuint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint Round32(uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ulong Round64(ulong value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nuint RoundNative(nuint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint Rotate32(uint value,int offset);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ulong Rotate64(ulong value,int offset);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nuint RotateNative(nuint value,int offset);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Signed32(int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Signed64(long value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SignedNative(nint value);
}
