using Sharpest.Compiler;
using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SwitchViewTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        using Sharpest;
        enum Key{First,Second}
        class Leaf{public int Value;}
        class Buffer{public int[] Values;}
        readonly ref struct Row{
            readonly ReadOnlySpan<int> values;
            public Row(ReadOnlySpan<int> data){values=data;}
            public ReadOnlySpan<int> Data()=>values;
        }
        static class Program{
            static int Next(ref int trace){trace++;return 1;}
            static bool Guard(ref int trace,int n){trace=trace*10+n;return n==2;}
            static bool Touch(Leaf value,bool answer)=>answer;
        """ + helpers + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        const string arrays = "int[] a={3,4};int[] b={7,8};";
        yield return ["scalar", arrays + "var s=1 switch{0=>a.AsSpan(),_=>b.AsSpan()};return s[0];", "", 2];
        yield return ["selector_once", arrays + "int n=0;var s=Next(ref n) switch{0=>a.AsSpan(),_=>b.AsSpan()};return n==1?s[0]:0;", "", 2];
        yield return ["guard_order", arrays + "int n=0;var s=1 switch{1 when Guard(ref n,1)=>a.AsSpan(),1 when Guard(ref n,2)=>b.AsSpan(),_=>a.AsSpan()};return n==12?s[0]:0;", "", 2];
        yield return ["lazy", arrays + "var s=1 switch{0=>a.AsSpan(99),_=>b.AsSpan()};return s[0];", "", 2];
        yield return ["three_arms", arrays + "var s=2 switch{0=>a.AsSpan(),1=>a.AsSpan(1),_=>b.AsSpan()};return s[0];", "", 2];
        yield return ["mutable", arrays + "var s=1 switch{0=>a.AsSpan(),_=>b.AsSpan()};s[0]=7;return b[0];", "", 2];
        yield return ["last_use", arrays + "var s=1 switch{0=>a.AsSpan(),_=>b.AsSpan()};int n=s[0];a[0]=1;b[0]=2;return n;", "", 2];
        yield return ["mixed", arrays + "Span<int> p=a;ReadOnlySpan<int> q=b;var s=1 switch{0=>p,_=>q};return s[0];", "", 2];
        yield return ["mixed_reversed", arrays + "ReadOnlySpan<int> p=a;Span<int> q=b;var s=1 switch{0=>p,_=>q};return s[0];", "", 2];
        yield return ["target_arrays", arrays + "ReadOnlySpan<int> s=1 switch{0=>a,_=>b};return s[0];", "", 2];
        yield return ["returned", arrays + "var s=Choose(a,b,1);return s[0];", "static Span<int> Choose(Span<int> a,Span<int> b,int key)=>key switch{0=>a,_=>b};", 2];
        yield return ["nested", arrays + "var s=1 switch{0=>a.AsSpan(),_=>2 switch{0=>a.AsSpan(),_=>b.AsSpan()}};return s[0];", "", 2];
        yield return ["string", arrays + "var s=\"B\" switch{\"A\"=>a.AsSpan(),_=>b.AsSpan()};return s[0];", "", 2];
        yield return ["tuple", arrays + "var s=(1,2) switch{(1,var y)when y==2=>b.AsSpan(),_=>a.AsSpan()};return s[0];", "", 2];
        yield return ["enum", arrays + "var s=Key.Second switch{Key.First=>a.AsSpan(),_=>b.AsSpan()};return s[0];", "", 2];
        yield return ["nullable", arrays + "int? key=1;var s=key switch{1=>b.AsSpan(),_=>a.AsSpan()};return s[0];", "", 2];
        yield return ["option", arrays + "var key=Option<int>.Some(1);var s=key switch{{IsSome:true}=>b.AsSpan(),_=>a.AsSpan()};return s[0];", "", 2];
        yield return ["result", arrays + "var key=Result<int,int>.Ok(1);var s=key switch{{IsOk:true}=>b.AsSpan(),_=>a.AsSpan()};return s[0];", "", 2];
        yield return ["generic", arrays + "var s=Choose<int>(a,b,1);return s[0];", "static ReadOnlySpan<T> Choose<T>(ReadOnlySpan<T> a,ReadOnlySpan<T> b,int key)where T:unmanaged=>key switch{0=>a,_=>b};", 2];
        yield return ["aggregate", arrays + "var row=1 switch{0=>new Row(a),_=>new Row(b)};return row.Data()[0];", "", 2];
        yield return ["borrowed_selector", arrays + "var row=new Row(a);var s=row switch{_=>b.AsSpan()};return s[0];", "", 2];
        yield return ["static_data", "ReadOnlySpan<int> s=1 switch{0=>[3,4],_=>[7,8]};return s[0];", "", 0];
        yield return ["stack", "Span<int> a=stackalloc int[]{3,4};Span<int> b=stackalloc int[]{7,8};var s=1 switch{0=>a,_=>b};return s[0];", "", 0];
        yield return ["empty", "ReadOnlySpan<int> s=1 switch{0=>ReadOnlySpan<int>.Empty,_=>[7]};return s[0];", "", 0];
        yield return ["owned_selector", arrays + "var s=new Leaf{Value=1} switch{_=>b.AsSpan()};return s[0];", "", 3];
        yield return ["owned_variant", arrays + "var s=Option<Leaf>.Some(new(){Value=1}) switch{_=>b.AsSpan()};return s[0];", "", 3];
        yield return ["owned_guard", arrays + "var s=1 switch{1 when Touch(new(){Value=1},false)=>a.AsSpan(),_=>b.AsSpan()};return s[0];", "", 3];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, string helpers, int allocations)
    {
        _ = name;
        var source = Source(body, helpers);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, VariantCases.CSharpAdapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "guard_order" or "returned" or "mixed" or "nested" or "tuple" or "option" or "aggregate" or "stack" or "owned_selector" or "owned_variant" or "owned_guard")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], (string)row[2]), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_selection_preserves_addresses_and_cleanup(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("int[] a={3};int[] b={7};var s=0 switch{0=>a.AsSpan(),_=>b.AsSpan()};b[0]=8;return s[0];", "", "OWN2002")]
    [InlineData("int[] a={3};int[] b={7};var s=0 switch{0=>a.AsSpan(),_=>b.AsSpan()};int[] moved=b;return s[0];", "", "OWN2002")]
    [InlineData("int[] a={3};var s=0 switch{0=>new int[]{7}.AsSpan(),_=>a.AsSpan()};return s[0];", "", "SHP3013")]
    [InlineData("return 0;", "static Span<int> Bad(Span<int> input,int key){int[] local={7};return key switch{0=>input,_=>local.AsSpan()};}", "SHP3010")]
    [InlineData("return 0;", "static Span<int> Bad(int key)=>key switch{0=>stackalloc int[]{7},_=>stackalloc int[]{3}};", "SHP3010")]
    [InlineData("int[] a={3};int[] b={7};Span<int> p=a;ReadOnlySpan<int> q=b;var s=0 switch{0=>p,_=>q};s[0]=7;return 0;", "", "SHP3006")]
    [InlineData("int[] a={3};int[] b={7};Span<int> p=a;ReadOnlySpan<int> q=b;Span<int> s=0 switch{0=>p,_=>q};return 0;", "", "SHP1004")]
    [InlineData("int[] a={3};var s=1 switch{1 when Make(out var data)=>data.AsSpan(),_=>a.AsSpan()};return s[0];", "static bool Make(out int[] data){data=new[]{7};return true;}", "OWN2001")]
    [InlineData("int[] a={3};var s=(1,2) switch{(1,2) when Make(out var data)=>data.AsSpan(),_=>a.AsSpan()};return s[0];", "static bool Make(out int[] data){data=new[]{7};return true;}", "OWN2001")]
    [InlineData("int[] a={3};var s=Option<int>.Some(1) switch{{IsSome:true} when Make(out var data)=>data.AsSpan(),_=>a.AsSpan()};return s[0];", "static bool Make(out int[] data){data=new[]{7};return true;}", "OWN2001")]
    [InlineData("int[] a={3};var s=Option<Buffer>.Some(new(){Values=new[]{7}}) switch{{IsSome:true,Value:var item}=>item.Values.AsSpan(),_=>a.AsSpan()};return s[0];", "", "OWN2001")]
    [InlineData("int[] a={3};Buffer? key=new(){Values=new[]{7}};var s=key switch{Buffer item=>item.Values.AsSpan(),null=>a.AsSpan()};return s[0];", "", "OWN2001")]
    [InlineData("int[] a={3};int[] b={7};var s=Choose(a,b,0);b[0]=8;return s[0];", "static Span<int> Choose(Span<int> a,Span<int> b,int key)=>key switch{0=>a,_=>b};", "OWN2002")]
    [InlineData("int[] a={3};int[] b={7};var row=0 switch{0=>new Row(a),_=>new Row(b)};b[0]=8;return row.Data()[0];", "", "OWN2002")]
    [InlineData("int[] a={3};byte[] b={7};var s=0 switch{0=>a.AsSpan(),_=>b.AsSpan()};return s.Length;", "", "SHP1004")]
    public void Every_candidate_keeps_its_lifetime_and_permissions(string body, string helpers, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, helpers));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Return_contract_includes_nested_and_static_candidates()
    {
        var compilation = FrontendTests.Compile(Source("return 0;", "static ReadOnlySpan<int> Choose(ReadOnlySpan<int> a,ReadOnlySpan<int> b,int key)=>key switch{0=>a,_=>key switch{1=>b,_=>[7]}};"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal([-1, 0, 1], compilation.Hir!.Functions.Single(f => f.Symbol.Name == "Choose").Symbol.BorrowReturnSources.Select(s => s.ParameterIndex));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_cleanup_follows_guard_and_selector_scopes(bool optimize)
    {
        var body = "int[] a={3};int[] b={7};var s=new Leaf{Value=1} switch{_ when Touch(new(){Value=2},false)=>a.AsSpan(),_=>b.AsSpan()};var after=new Leaf{Value=3};return s[0];";
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var expected = new[] { "a1", "a2", "a3", "a4", "d4", "d3", "a5", "d5", "d2", "d1" };
        Assert.Equal(expected, compilation.InterpretWithResources().Events.Select(e => (e.StartsWith("allocate:") ? "a" : "d") + e[(e.LastIndexOf('#') + 1)..]));
        var ir = OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run", "Program.Main")]));
        using var directory = new TestDirectory();
        var objectPath = Path.Combine(directory.Path, "observed.obj");
        var libraryPath = Path.Combine(directory.Path, "observed.dll");
        NativeLlvm.EmitObject(ir, objectPath, optimize, compilation.Lir!.LayoutTypes);
        var toolchain = NativeToolchain.Discover();
        var link = await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo", "/machine:x64", "/dll", "/noentry", "/nodefaultlib", $"/out:{libraryPath}", objectPath,
                toolchain.Kernel32Path, "/export:run=sharpest_export_run", "/export:set_observer=sharpest_test_set_observer"]);
        Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
        var live = new Dictionary<nint, int>();
        var events = new List<string>();
        var errors = new List<string>();
        var allocations = 0;
        Observer observer = (kind, pointer, sizeOrSuccess) =>
        {
            if (kind == 0)
            {
                var id = ++allocations;
                if (pointer == 0 || !live.TryAdd(pointer, id)) errors.Add("invalid allocation");
                events.Add($"a{id}");
            }
            else if (sizeOrSuccess == 0 || !live.Remove(pointer, out var id)) errors.Add("invalid free");
            else events.Add($"d{id}");
        };
        var handle = NativeLibrary.Load(libraryPath);
        try
        {
            Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle, "set_observer"))(Marshal.GetFunctionPointerForDelegate(observer));
            Assert.Equal(7, Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle, "run"))());
            Assert.Empty(errors);
            Assert.Empty(live);
            Assert.Equal(expected, events);
        }
        finally { NativeLibrary.Free(handle); GC.KeepAlive(observer); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind, nint pointer, ulong sizeOrSuccess);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
