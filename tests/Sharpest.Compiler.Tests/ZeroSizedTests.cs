using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ZeroSizedTests
{
    private const string Types = """
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        struct Empty { }
        readonly record struct Unit;
        struct Nested { public Empty First; public Unit Second; }
        struct Mixed { public Empty First; public int Value; public Nested Last; }
        class EmptyObject { }
        class EmptyFields { public Empty First; public Nested Last; }
        struct Buffers { public Empty[] Array; public List<Nested> List; public OwnedIterator<Empty> Iterator; }
        class Shelf { public Buffers Values; }
        """;

    internal static string Source(string body, string methods = "") => Types +
        "static class Program { public static int Main() { " + body + " } " + methods + " }";

    [Theory]
    [InlineData("Empty", 0, 1)]
    [InlineData("Unit", 0, 1)]
    [InlineData("Nested", 0, 1)]
    [InlineData("Mixed", 4, 4)]
    [InlineData("Option<Empty>", 1, 1)]
    [InlineData("Option<Nested>", 1, 1)]
    [InlineData("Option<Option<Empty>>", 1, 1)]
    [InlineData("Result<Empty,Nested>", 1, 1)]
    [InlineData("Option<Result<Empty,Nested>>", 1, 1)]
    [InlineData("Result<Empty,bool>", 1, 1)]
    [InlineData("Result<bool,Empty>", 1, 1)]
    [InlineData("Result<Empty,int>", 8, 4)]
    [InlineData("Result<int,Empty>", 8, 4)]
    [InlineData("Result<Empty,EmptyObject>", 8, 8)]
    public void Layout_uses_only_payload_bytes_and_required_discriminants(string type, int size, int alignment)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", "static int Layout(" + type + " value)=>0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var value = compilation.Hir!.Functions.Single(f => f.Symbol.Name == "Layout").Symbol.Parameters[0].Type;
        var layout = TargetLayout.Get(value);
        Assert.Equal(size, layout.Size);
        Assert.Equal(alignment, layout.Alignment);
        if (type == "Mixed") Assert.Equal(new[] { 0, 0, 4 }, layout.Fields.Select(f => f.Offset));
    }

    [Fact]
    public void Empty_classes_keep_a_positive_allocation_payload()
    {
        var compilation = FrontendTests.Compile(Source("return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        foreach (var type in compilation.Hir!.Types.Where(t => t.Name is "EmptyObject" or "EmptyFields"))
        {
            Assert.Equal(8, TargetLayout.Get(type).Size);
            Assert.Equal(1, TargetLayout.GetObjectPayload(type).Size);
        }
    }

    public static IEnumerable<object[]> Values()
    {
        yield return ["transport", "Empty a=Make(); Set(out a); Change(ref a); return Read(in a);",
            "static Empty Make()=>new(); static void Set(out Empty value){value=new();} static void Change(ref Empty value){value=Make();} static int Read(in Empty value)=>7;"];
        yield return ["nested-fields", "Mixed a; a.Value=7; Mixed b=a; b.First=new(); b.Last=new(); return b.Value;", ""];
        yield return ["record", "Unit a=new(); Unit b=a with {}; return a==b && b.Equals(a) && b.GetHashCode()==0?7:0;", ""];
        yield return ["array-effects", "int count=0; Empty[] a={Make(ref count),Make(ref count),Make(ref count)}; Empty b=a[2]; return count+a.Length+1;",
            "static Empty Make(ref int count){count++;return new();}"];
        yield return ["array-ref", "Nested[] a=new Nested[7]; ref Nested item=ref a[6]; item=new(); return a.Length;", ""];
        yield return ["array-copy", "Empty[] a=new Empty[7]; var view=a.AsSpan(); Empty[] b=view.Slice(1,5).ToArray(); return b.Length+2;", ""];
        yield return ["span-transfer", "Empty[] a=new Empty[5]; Empty[] b=new Empty[7]; var src=a.AsSpan(); var dst=b.AsSpan(); src.CopyTo(dst); return src.TryCopyTo(dst.Slice(0,4))?0:7;", ""];
        yield return ["grow", "List<Nested> a=new(); for(int i=0;i<5;i++)a.Add(new()); return a.Count==5 && a.Capacity==8?7:0;", ""];
        yield return ["shrink", "List<Empty> a=new(7); a.Add(new()); a.Add(new()); Empty[] b=a.IntoArray(); return b.Length+5;", ""];
        yield return ["reserved-empty", "List<Empty> a=new(7); Empty[] b=a.IntoArray(); return b.Length+7;", ""];
        yield return ["borrow-iteration", "Empty[] a=new Empty[7]; int count=0; foreach(ref var item in a.AsSpan()){item=new();count++;} return count;", ""];
        yield return ["consume-iteration", "List<Nested> a=new(3); a.Add(new()); a.Add(new()); int count=5; foreach(var item in a.IntoIter())count++; return count;", ""];
        yield return ["iterator-early-exit", "Empty[] a=new Empty[7]; foreach(var item in a.IntoIter())break; return 7;", ""];
        yield return ["owned-fields", "Shelf shelf=new(){Values=new(){Array=new Empty[7],List=new(3),Iterator=new Empty[2].IntoIter()}}; shelf.Values.List.Add(new()); return shelf.Values.Array.Length;", ""];
        yield return ["only-empty-class", "EmptyFields a=new(); EmptyObject b=new(); return 7;", ""];
        yield return ["option-some-none", "Option<Empty> a=Option<Empty>.Some(new()); Option<Empty> b=default; Empty v=a.Unwrap(); return b.IsNone?7:0;", ""];
        yield return ["result-both-empty", "var a=Choose(true); var b=Choose(false); Empty x=a.Unwrap(); Nested y=b.UnwrapErr(); return 7;",
            "static Result<Empty,Nested> Choose(bool ok)=>ok?Result<Empty,Nested>.Ok(new()):Result<Empty,Nested>.Err(new());"];
        yield return ["nested-variant", "var a=Option<Result<Empty,Nested>>.Some(Result<Empty,Nested>.Err(new())); return a.Unwrap().IsErr?7:0;", ""];
        yield return ["bool-niche", "var a=Result<Empty,bool>.Ok(new()); var b=Result<bool,Empty>.Err(new()); Empty x=a.Unwrap(); Empty y=b.UnwrapErr(); return 7;", ""];
        yield return ["int-tag", "var a=Result<Empty,int>.Err(7); var b=Result<int,Empty>.Ok(7); return a.UnwrapErr()==b.Unwrap()?7:0;", ""];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Logical_values_and_resources_remain_correct(string name, string body, string methods)
    {
        _ = name;
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        var allocations = name == "owned-fields" ? 1 : name == "only-empty-class" ? 2 : 0;
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> NativeValues() => Values().SelectMany(c => new[] { c.Append(false).ToArray(), c.Append(true).ToArray() });
    [WindowsTheory] [MemberData(nameof(NativeValues))]
    public async Task Native_values_and_layout_checks(string name, string body, string methods, bool optimize)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Maximum_logical_capacity_does_not_request_element_storage(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("""
            Empty[] values=new Empty[int.MaxValue];
            List<Nested> list=new(int.MaxValue);
            values[int.MaxValue-1]=new();
            list.Add(new());
            return values.Length==int.MaxValue && list.Count==1 && list.Capacity==int.MaxValue?7:0;
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "maximum.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    public static IEnumerable<(string Source, string[] Events)> ResourceTraces()
    {
        foreach (var item in Values())
        {
            var name = (string)item[0];
            var events = name == "owned-fields" ? new[] { "a1:48", "d1" }
                : name == "only-empty-class" ? new[] { "a1:1", "a2:1", "d2", "d1" } : [];
            yield return (Source((string)item[1], (string)item[2]), events);
        }
    }

    public static IEnumerable<object[]> Panics()
    {
        foreach (var body in new[] {
            "Empty[] a=new Empty[0]; Empty x=a[0]; return 0;",
            "Empty[] a=new Empty[2]; a[2]=new(); return 0;",
            "List<Empty> a=new(7); Empty x=a[0]; return 0;",
            "int n=-1; Empty[] a=new Empty[n]; return 0;",
            "int n=-1; List<Empty> a=new(n); return 0;",
            "Option<Empty> a=default; Empty x=a.Unwrap(); return 0;",
            "var a=Result<Empty,Nested>.Err(new()); Empty x=a.Unwrap(); return 0;",
            "Empty[] a=new Empty[3]; Empty[] b=new Empty[2]; a.AsSpan().CopyTo(b.AsSpan()); return 0;"
        }) foreach (var optimize in new[] { false, true }) yield return [body, optimize];
    }

    [WindowsTheory] [MemberData(nameof(Panics))]
    public async Task Zero_storage_preserves_failures(string body, bool optimize)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "panic.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    [Theory]
    [InlineData("List<Empty> a=new(); a.Add(new()); var view=CollectionsMarshal.AsSpan(a); a.Add(new()); return view.Length;")]
    [InlineData("Empty[] a=new Empty[2]; Empty[] b=a; return a.Length;")]
    public void Ownership_and_borrow_rules_still_apply_to_zero_storage(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code.StartsWith("OWN", StringComparison.Ordinal));
    }
}
