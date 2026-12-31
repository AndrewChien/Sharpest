using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DelegateBorrowTests
{
    private const string Attributes = """
        namespace Sharpest.CompilerServices {
            [System.AttributeUsage(System.AttributeTargets.ReturnValue)]
            public sealed class BorrowedFromAttribute(params string[] sources) : System.Attribute {}
        }
        """;

    private static string Source(string body, string helpers = "", string declarations = "") => """
        using System;
        using System.Collections.Generic;
        using System.Runtime.CompilerServices;
        using Sharpest.CompilerServices;
        [return:BorrowedFrom("input")] public delegate ReadOnlySpan<int> View(ReadOnlySpan<int> input);
        [return:BorrowedFrom("input")] public delegate Span<int> Mutable(Span<int> input);
        [return:BorrowedFrom("left","right")] public delegate ReadOnlySpan<int> Pick(ReadOnlySpan<int> left,ReadOnlySpan<int> right,bool first);
        [return:BorrowedFrom("input")] public delegate ref int Reference(ref int input);
        [return:BorrowedFrom("input")] public delegate ref readonly int Frozen(in int input);
        [return:BorrowedFrom("input")] public delegate ref Leaf Owner(ref Leaf input);
        [return:BorrowedFrom("input")] public delegate ReadOnlySpan<T> View<T>(ReadOnlySpan<T> input) where T:unmanaged;
        [return:BorrowedFrom("input")] public delegate Row RowView(ReadOnlySpan<int> input);
        [return:BorrowedFrom] public delegate ReadOnlySpan<int> StaticView(int ignored);
        [return:BorrowedFrom("input")] public delegate ReadOnlySpan<int> ArrayView(in int[] input);
        [return:BorrowedFrom("input")] public delegate ReadOnlySpan<int> ListView(in List<int> input);
        [return:BorrowedFrom("input")] public delegate ReadOnlySpan<int> ObjectView(in Box input);
        public class Leaf{public int Value;}
        public class Box{public int[] Values;}
        public struct Holder{public View Callback;}
        public readonly ref struct Row{
            readonly ReadOnlySpan<int> values;
            public Row(ReadOnlySpan<int> data){values=data;}
            public ReadOnlySpan<int> Data()=>values;
        }
        """ + declarations + """
        static class Program{
            static ReadOnlySpan<int> Tail(ReadOnlySpan<int> input)=>input.Slice(1);
            static ReadOnlySpan<T> Identity<T>(ReadOnlySpan<T> input) where T:unmanaged=>input;
            static ref int Same(ref int input)=>ref input;
            static ref readonly int Read(in int input)=>ref input;
        """ + helpers + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["view_method", "int[] a={3,7};View callback=Tail;return callback(a)[0];", "", 1];
        yield return ["view_lambda", "int[] a={3,7};View callback=static input=>input.Slice(1);return callback.Invoke(input:a)[0];", "", 1];
        yield return ["view_block", "int[] a={3,7};View callback=input=>{return input.Slice(1);};return callback(a)[0];", "", 1];
        yield return ["mutable", "int[] a={1};Mutable callback=static input=>input;var view=callback(a);view[0]=7;return a[0];", "", 1];
        yield return ["two_sources", "int[] a={3};int[] b={7};Pick callback=static (left,right,first)=>first?left:right;return callback(a,b,false)[0];", "", 2];
        yield return ["renamed", "int[] a={3,7};View callback=Renamed;return callback(a)[0];", "static ReadOnlySpan<int> Renamed(ReadOnlySpan<int> other)=>other.Slice(1);", 1];
        yield return ["ref_method", "int a=1;Reference callback=Same;callback(ref a)=7;return a;", "", 0];
        yield return ["ref_lambda", "int a=1;Reference callback=static (ref int input)=>ref input;ref int saved=ref callback(ref a);saved=7;return a;", "", 0];
        yield return ["explicit_ref_lambda", "int a=7;Reference callback=static ref int (ref int input)=>ref input;return callback(ref a);", "", 0];
        yield return ["readonly", "int a=7;Frozen callback=Read;ref readonly int saved=ref callback(in a);return saved;", "", 0];
        yield return ["readonly_lambda", "int a=7;Frozen callback=static ref readonly int (in int input)=>ref input;return callback(in a);", "", 0];
        yield return ["owned_ref", "Leaf a=new(){Value=7};Owner callback=Keep;ref Leaf saved=ref callback(ref a);return saved.Value;", "static ref Leaf Keep(ref Leaf input)=>ref input;", 1];
        yield return ["generic_method", "int[] a={7};View<int> callback=Identity;return callback(a)[0];", "", 1];
        yield return ["generic_forward", "int[] a={7};return Forward<int>(a)[0];", "static ReadOnlySpan<T> Forward<T>(ReadOnlySpan<T> input)where T:unmanaged{View<T> callback=Identity;return callback(input);}", 1];
        yield return ["aggregate", "int[] a={7};RowView callback=static input=>new Row(input);return callback(a).Data()[0];", "", 1];
        yield return ["static", "StaticView callback=static ignored=>[3,7];return callback(0)[1];", "", 0];
        yield return ["static_refinement", "int[] a={3};View callback=static input=>[7];return callback(a)[0];", "", 1];
        yield return ["returned_view", "int[] a={3,7};return Forward(a)[0];", "static ReadOnlySpan<int> Forward(ReadOnlySpan<int> input){View callback=Tail;return callback(input);}", 1];
        yield return ["indirect_forward", "int[] a={3,7};return Apply(Tail,a)[0];", "[MethodImpl(MethodImplOptions.NoInlining)]static ReadOnlySpan<int> Apply(View callback,ReadOnlySpan<int> input)=>callback(input);", 1];
        yield return ["view_snapshot", "int[] a={7};int[] b={3};Pick callback=First;return callback(a,b,Change(ref callback))[0];", "static ReadOnlySpan<int> First(ReadOnlySpan<int> left,ReadOnlySpan<int> right,bool first)=>left;static ReadOnlySpan<int> Last(ReadOnlySpan<int> left,ReadOnlySpan<int> right,bool first)=>right;static bool Change(ref Pick callback){callback=Last;return false;}", 2];
        yield return ["ref_snapshot", "int a=7;Reference callback=Same;return callback(ref Change(ref a,ref callback));", "static ref int Changed(ref int input){input++;return ref input;}static ref int Change(ref int input,ref Reference callback){callback=Changed;return ref input;}", 0];
        yield return ["returned_callback", "int[] a={3,7};return Factory()(a)[0];", "static View Factory()=>Tail;", 1];
        yield return ["array_callbacks", "int[] a={3,7};View[] callbacks={Tail,static input=>input};return callbacks[0](a)[0];", "", 2];
        yield return ["field", "int[] a={3,7};Holder holder=new(){Callback=Tail};return holder.Callback(a)[0];", "", 1];
        yield return ["stack", "Span<int> a=stackalloc int[]{3,7};View callback=Tail;return callback(a)[0];", "", 0];
        yield return ["array_handle", "int[] a={7};ArrayView callback=FromArray;return callback(in a)[0];", "[MethodImpl(MethodImplOptions.NoInlining)]static ReadOnlySpan<int> FromArray(in int[] input)=>input;", 1];
        yield return ["array_static_refinement", "int[] a={3};ArrayView callback=FromArray;return callback(in a)[0];", "[MethodImpl(MethodImplOptions.NoInlining)]static ReadOnlySpan<int> FromArray(in int[] input)=>input[0]==3?[7]:[1];", 1];
        yield return ["list_static_refinement", "List<int> a=new(){3};ListView callback=FromList;return callback(in a)[0];", "[MethodImpl(MethodImplOptions.NoInlining)]static ReadOnlySpan<int> FromList(in List<int> input)=>input[0]==3?[7]:[1];", 1];
        yield return ["object_handle", "Box box=new(){Values=new[]{7}};ObjectView callback=FromBox;return callback(in box)[0];", "[MethodImpl(MethodImplOptions.NoInlining)]static ReadOnlySpan<int> FromBox(in Box input)=>input.Values;", 2];
        yield return ["object_static_refinement", "Box box=new(){Values=new[]{3}};ObjectView callback=FromBox;return callback(in box)[0];", "[MethodImpl(MethodImplOptions.NoInlining)]static ReadOnlySpan<int> FromBox(in Box input)=>input.Values[0]==3?[7]:[1];", 2];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Borrowed_callbacks_match_csharp_and_resource_counts(string name, string body, string helpers, int allocations)
    {
        _ = name;
        var source = Source(body, helpers);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "mutable" or "two_sources" or "ref_lambda" or "readonly_lambda" or "owned_ref" or "generic_forward" or "aggregate" or "returned_view" or "indirect_forward" or "view_snapshot" or "ref_snapshot" or "array_handle" or "array_static_refinement" or "list_static_refinement" or "object_handle" or "object_static_refinement")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], (string)row[2]), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_callbacks_preserve_returned_addresses_and_abi(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("int[] a={7};View callback=static input=>input;var view=callback(a);a[0]=3;return view[0];", "", "", "OWN2002")]
    [InlineData("int[] a={3};int[] b={7};Pick callback=static (left,right,first)=>left;var view=callback(a,b,true);b[0]=1;return view[0];", "", "", "OWN2002")]
    [InlineData("int a=7;Reference callback=Same;ref int saved=ref callback(ref a);a=1;return saved;", "", "", "OWN2002")]
    [InlineData("int a=7;Frozen callback=Read;callback(in a)=1;return 0;", "", "", "SHP3006")]
    [InlineData("Leaf a=new(){Value=7};Owner callback=Keep;Leaf value=callback(ref a);return value.Value;", "static ref Leaf Keep(ref Leaf input)=>ref input;", "", "SHP3014")]
    [InlineData("View callback=static input=>input;return callback(new int[]{7})[0];", "", "", "SHP3010")]
    [InlineData("return 0;", "static ReadOnlySpan<int> Bad(){int[] a={7};View callback=static input=>input;return callback(a);}", "", "SHP3010")]
    [InlineData("View callback=static input=>new int[]{7};return 0;", "", "", "SHP3010")]
    [InlineData("View callback=static input=>stackalloc int[]{7};return 0;", "", "", "SHP3010")]
    [InlineData("int offset=1;View callback=input=>input.Slice(offset);return 0;", "", "", "SHP3058")]
    [InlineData("Reference callback=Read;return 0;", "", "", "SHP3058")]
    [InlineData("Reference callback=static int (ref int input)=>input;return 0;", "", "", "SHP1004")]
    [InlineData("Narrow callback=Other;return 0;", "static ReadOnlySpan<int> Other(ReadOnlySpan<int> a,ReadOnlySpan<int> b)=>b;", "[return:BorrowedFrom(\"a\")]delegate ReadOnlySpan<int> Narrow(ReadOnlySpan<int> a,ReadOnlySpan<int> b);", "SHP3044")]
    [InlineData("Narrow callback=static (a,b)=>b;return 0;", "", "[return:BorrowedFrom(\"a\")]delegate ReadOnlySpan<int> Narrow(ReadOnlySpan<int> a,ReadOnlySpan<int> b);", "SHP3044")]
    [InlineData("StaticView callback=static ignored=>[7];return 0;", "", "delegate ReadOnlySpan<int> Missing(ReadOnlySpan<int> input);", "SHP3040")]
    [InlineData("return 0;", "", "[BorrowedFrom(\"input\")]delegate ReadOnlySpan<int> Bad(ReadOnlySpan<int> input);", "SHP3043")]
    [InlineData("return 0;", "", "[return:BorrowedFrom(\"input\")]delegate ReadOnlySpan<int> Bad(int input);", "SHP3043")]
    [InlineData("return 0;", "", "[return:BorrowedFrom(\"input\")]delegate ref int Bad(out int input);", "SHP3043")]
    [InlineData("return 0;", "", "[return:BorrowedFrom(\"input\",\"input\")]delegate ReadOnlySpan<int> Bad(ReadOnlySpan<int> input);", "SHP3043")]
    [InlineData("return 0;", "", "[return:BorrowedFrom(\"missing\")]delegate ReadOnlySpan<int> Bad(ReadOnlySpan<int> input);", "SHP3043")]
    [InlineData("return 0;", "", "[return:BorrowedFrom]delegate int Bad();", "SHP3043")]
    [InlineData("return 0;", "static void Bad<T>()where T:unmanaged{Narrow<T> callback=Wrong<T>;}static ReadOnlySpan<T> Wrong<T>(ReadOnlySpan<T> a,ReadOnlySpan<T> b)where T:unmanaged=>b;", "[return:BorrowedFrom(\"a\")]delegate ReadOnlySpan<T> Narrow<T>(ReadOnlySpan<T> a,ReadOnlySpan<T> b)where T:unmanaged;", "SHP3044")]
    [InlineData("return 0;", "", "[return:BorrowedFrom(\"input\")][return:BorrowedFrom(\"input\")]delegate ReadOnlySpan<int> Bad(ReadOnlySpan<int> input);", "SHP3043")]
    [InlineData("return 0;", "", "[return:BorrowedFrom(1)]delegate ReadOnlySpan<int> Bad(ReadOnlySpan<int> input);", "SHP3043")]
    public void Contracts_lifetimes_and_permissions_are_enforced(string body, string helpers, string declarations, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, helpers, declarations));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
