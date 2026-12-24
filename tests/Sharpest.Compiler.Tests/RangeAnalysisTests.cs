using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RangeAnalysisTests
{
    private static readonly (string Name, string Body, bool Unsigned)[] Cases =
    [
        ("Reassigned", "int x = 5; x = -5; return x % 31;", false),
        ("RefLocalWrite", "int x = 5; ref int r = ref x; r = -5; return x % 31;", false),
        ("RefLocalCall", "int x = 5; ref int r = ref x; SetNegative(ref r); return x % 31;", false),
        ("RefLocalRead", "int x = 5; ref int r = ref x; r = -5; return r % 31;", false),
        ("RefLocalGuard", "int x = input; bool positive = x >= 0; ref int r = ref x; r = -5; if (positive) return x % 31; return -17;", false),
        ("RefReturnWrite", "int x = 5; Get(ref x) = -5; return x % 31;", false),
        ("RefReturnCall", "int x = 5; SetNegative(ref Get(ref x)); return x % 31;", false),
        ("RefReturnRead", "int x = 5; ref int r = ref Get(ref x); r = -5; return r % 31;", false),
        ("RefReturnGuard", "int x = input; bool positive = x >= 0; Get(ref x) = -5; if (positive) return x % 31; return -17;", false),
        ("RefReturnReadonly", "int x = -5; ref readonly int r = ref Freeze(in x); return r % 31;", false),
        ("RefMultiInputWrite", "int auxiliary=5; int target=5; Second(ref auxiliary,ref target)=-5; return target % 31;", false),
        ("RefMultiInputAuxiliary", "int auxiliary=5; int target=5; int snapshot=Second(ref auxiliary,ref target); return auxiliary % 31;", false),
        ("RefMultiInputGuard", "int auxiliary=5; int target=input; bool positive=target>=0; Second(ref auxiliary,ref target)=-5; if(positive) return target % 31; return -17;", false),
        ("ArrayElementFacts", "int[] a=new int[] { 5,-5 }; a[0]=7; return a[1] % 31;", false),
        ("ArrayElementAlias", "int[] a=new int[] { 5 }; ref int r=ref a[0]; r=-5; return a[0] % 31;", false),
        ("ArrayElementCall", "int[] a=new int[] { 5 }; SetNegative(ref Get(ref a[0])); return a[0] % 31;", false),
        ("ArrayLength", "int[] a=new int[input & 7]; return a.Length % 31;", true),
        ("SpanElement", "int[] a=new int[] { 5,-5 }; System.Span<int> s=a; s[0]=7; return s[1] % 31;", false),
        ("SpanAlias", "int[] a=new int[] { 5 }; System.Span<int> s=a; ref int r=ref s[0]; r=-5; return s[0] % 31;", false),
        ("SpanSlice", "int[] a=new int[] { 5,-5 }; System.Span<int> s=a; var t=s.Slice(1); return t[0] % 31;", false),
        ("SpanLength", "int[] a=new int[input & 7]; System.ReadOnlySpan<int> s=a; return s.Length % 31;", true),
        ("OwnedArrayField", "Box[] a={ new() { Number=5 },new() { Number=-5 } }; a[0].Number=7; return a[1].Number % 31;", false),
        ("OwnedArrayRef", "Box[] a={ new() { Number=5 } }; SetNegative(ref a[0].Number); return a[0].Number % 31;", false),
        ("OwnedSpanField", "Box[] a={ new() { Number=-5 } }; System.ReadOnlySpan<Box> s=a; return s[0].Number % 31;", false),
        ("OwnedArrayLength", "Box[] a={ new() { Number=-5 } }; return a.Length % 31;", true),
        ("Parameter", "return input % 31;", false),
        ("Call", "int x = 5; x = Negative(input); return x % 31;", false),
        ("Branch", "int x = 5; if ((input & 1) == 0) x = -5; return x % 31;", false),
        ("LoopNegative", "int x = 5; for (int i = 0; i < 4; i++) x -= 7; return x % 31;", false),
        ("Overflow", "int x = 2147483647; x++; return x % 31;", false),
        ("SubtractWrap", "int x = -2147483648; x -= 1; return x % 31;", false),
        ("MultiplyWrap", "int x = 1073741824; x *= 3; return x % 31;", false),
        ("Complement", "int x = input & 1023; x = ~x; return x % 31;", false),
        ("NegateMinimum", "int x = -2147483648; x = -x; return x % 31;", false),
        ("Field", "Value v = new() { Number = 5 }; v.Number = -5; return v.Number % 31;", false),
        ("Aggregate", "Value v = new() { Number = 5 }; v = new() { Number = -5 }; return v.Number % 31;", false),
        ("StaleComparison", "int x = input; if (x >= (x = -5)) return x % 31; return -17;", false),
        ("StaleBoolean", "int x = input; bool positive = x >= 0; x = -5; if (positive) return x % 31; return -17;", false),
        ("LoopWrap", "int x = 2147483646; int sum = 0; for (int i = 0; i < 3; i++) { x++; sum += x % 31; } return sum;", false),
        ("WideLoop", "int sum = 0; int count = 0; for (int i = 2147483646; i <= 2147483647; i++) { sum += i % 31; count++; if (count == 3) break; } return sum;", false),
        ("Snapshot", "int x = -5; int y = x; x = 5; return y % 31;", false),
        ("Merge", "int x = input; if (input < 0) x = -5; else x = 5; return x % 31;", false),
        ("Conditional", "int x = input >= 0 ? 7 : -5; return x % 31;", false),
        ("NestedLoops", "int x = 5; for (int i = 0; i < 3; i++) { for (int j = 0; j < 4; j++) { x -= 7; if (x < -30) break; } if (x < -50) break; } return x % 31;", false),
        ("Nonnegative", "int x = input & 1023; return x % 31;", true),
        ("Guard", "if (input < 0) return -17; return input % 31;", true),
        ("GuardLessEqual", "if (input <= -1) return -17; return input % 31;", true),
        ("GuardGreater", "if (input > -1) return input % 31; return -17;", true),
        ("GuardEqual", "if (input == 7) return input % 31; return -17;", true),
        ("GuardNotEqual", "if (input != 7) return -17; return input % 31;", true),
        ("NegatedGuard", "if (!(input >= 0)) return -17; return input % 31;", true),
        ("BoundedLoop", "int sum = 0; for (int i = 0; i < input; i++) sum = (sum + i % 31) & 65535; return sum;", true),
        ("ModuloLoop", "int value = (input & 1023) + 1; int sum = 0; for (int i = 0; i < (input & 127); i++) { value = (value * 17 + i % 31) % 1009; sum = (sum + value) % 65521; } return sum;", true)
    ];

    private static string Source => "public class Box { public int Number; } public struct Value { public int Number; } public static class Api { " +
        "static int Negative(int value) => -(value & 31) - 1; static void SetNegative(ref int n) { n=-5; } " +
        "static ref int Get(ref int n) => ref n; static ref readonly int Freeze(in int n) => ref n; " +
        "static ref int Second(ref int auxiliary,ref int target) { auxiliary=-5; return ref target; } " +
        string.Join("\n", Cases.Select(item => $"public static int {item.Name}(int input) {{ {item.Body} }}")) + " }";

    public static IEnumerable<object[]> Remainders => Cases.Select(item => new object[] { item.Name, item.Body, item.Unsigned });

    [Theory]
    [MemberData(nameof(Remainders))]
    public void Instruction_selection_respects_mutation_control_flow_and_overflow(string name, string body, bool unsigned)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("range.sp",
            "class Box { public int Number; } struct Value { public int Number; } static class Api { static int Negative(int value) => -(value & 31) - 1; static void SetNegative(ref int n) { n=-5; } " +
            "static ref int Get(ref int n) => ref n; static ref readonly int Freeze(in int n) => ref n; " +
            "static ref int Second(ref int auxiliary,ref int target) { auxiliary=-5; return ref target; } " +
            $"public static int {name}(int input) {{ {body} }} }}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("test", "Api." + name)]);
        Assert.Contains(unsigned ? "urem i32" : "srem i32", ir);
        if (unsigned) Assert.DoesNotContain("srem i32", ir);
        else Assert.DoesNotContain("urem i32", ir);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Remainder_optimization_matches_actual_csharp_for_signed_boundaries_and_seeded_inputs(bool optimize)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("range.sp", Source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var compiler = CSharpCompilation.Create("RangeReference_" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(Source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, checkOverflow: false,
                optimizationLevel: OptimizationLevel.Release));
        using var buffer = new MemoryStream();
        var emit = compiler.Emit(buffer);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
        buffer.Position = 0;
        var context = new AssemblyLoadContext("RangeReference", isCollectible: true);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "range.dll"),
            Cases.Select(item => new NativeExport(item.Name, "Api." + item.Name)).ToArray(), optimize);
        var handle = NativeLibrary.Load(build.LibraryPath);
        try
        {
            var type = context.LoadFromStream(buffer).GetType("Api")!;
            var random = new Random(20261223);
            var inputs = new[] { int.MinValue, int.MinValue + 1, -1024, -32, -31, -1, 0, 1, 30, 31, 32,
                1024, int.MaxValue - 1, int.MaxValue }.Concat(Enumerable.Range(0, 96)
                .Select(_ => random.Next(int.MinValue, int.MaxValue))).ToArray();
            foreach (var item in Cases)
            {
                var reference = type.GetMethod(item.Name, BindingFlags.Public | BindingFlags.Static)!.CreateDelegate<Func<int, int>>();
                var native = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle, item.Name));
                foreach (var input in inputs)
                {
                    // The unbounded positive loop is checked at practical limits; other cases cover all int boundaries.
                    var argument = item.Name == "BoundedLoop" ? input & 1023 : input;
                    Assert.Equal(reference(argument), native(argument));
                }
            }
        }
        finally
        {
            NativeLibrary.Free(handle);
            context.Unload();
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int input);
}
