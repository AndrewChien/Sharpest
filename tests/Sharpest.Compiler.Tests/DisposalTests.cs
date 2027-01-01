using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DisposalTests
{
    private const string Resource = "class R:IDisposable{public int Tag;public R? Child;public void Touch(){Tag++;}public void Dispose(){if(Tag<0)_=Program.Crash();Tag=0;}}";
    private const string ReadOnlyResource = "class ReadOnlyResource:IDisposable{public int Tag;[Sharpest.CompilerServices.ReadOnlyReceiver,System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]public void Dispose(){if(Tag!=7)_=Program.Crash();}}";
    private static string Source(string body, string types = "", string methods = "") =>
        "using System;using System.Collections.Generic;"+Resource+types+"static class Program{public static int Crash(){int zero=0;return 1/zero;}"+
        methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string body, string order, int allocations, string types = "", string methods = "") =>
        [name, Source(body, types, methods), order, allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("automatic", "R r=new(){Tag=7};return r.Tag;", "1", 1);
        yield return Case("reverse_locals", "R a=new();R b=new();return 7;", "2,1", 2);
        yield return Case("explicit_once", "R r=new(){Tag=7};r.Dispose();return 7;", "1", 1);
        yield return Case("temporary", "new R().Dispose();return 7;", "1", 1);
        yield return Case("move", "R a=new();R b=a;return 7;", "1", 1);
        yield return Case("overwrite", "R r=new();r=new();return 7;", "1,2", 2);
        yield return Case("using_declaration", "using R a=new(),b=new();a.Touch();return 7;", "2,1", 2);
        yield return Case("using_statement", "using(R a=new()){a.Tag=7;}R b=new();return 7;", "1,2", 2);
        yield return Case("using_expression", "R r=new();using(r){R nested=new();}return 7;", "2,1", 2);
        yield return Case("using_explicit", "using var r=new R();r.Dispose();return 7;", "1", 1);
        yield return Case("nullable_null", "using R? r=null;return 7;", "", 0);
        yield return Case("nullable_present", "using R? r=new R();return 7;", "1", 1);
        yield return Case("loop_exits", "for(int i=0;i<3;i++){using R r=new();if(i==0)continue;break;}return 7;", "1,2", 2);
        yield return Case("parent_before_child", "R r=new(){Child=new R()};return 7;", "1,2", 2);
        yield return Case("array_elements", "R[] data={new(),new()};return 7;", "2,3", 3);
        yield return Case("list_clear", "List<R> data=new(1){new R()};data.Clear();return 7;", "2", 2);
        yield return Case("owned_parameter", "Consume(new R());return 7;", "1", 1, methods:"static void Consume(R value){value.Touch();}");
        yield return Case("generic_using", "Use(new R());return 7;", "1", 1, methods:"static void Use<T>(T value)where T:IDisposable{using T resource=value;}");
        yield return Case("generic_dispose", "Release(new R());return 7;", "1", 1, methods:"static void Release<T>(T value)where T:IDisposable{value.Dispose();}");
        yield return Case("inherited_interface", "Release(new Derived());return 7;", "1", 1,
            "interface J:IDisposable{}class Derived:J{public void Dispose(){}}", "static void Release<T>(T value)where T:J{value.Dispose();}");
        yield return Case("generic_class", "using Box<int> value=new(){Item=7};return value.Item;", "1", 1,
            "class Box<T>:IDisposable where T:unmanaged{public T Item;public void Dispose(){}}");
        yield return Case("constructed_generic_owned", "using Box<R> value=new(new R());return 7;", "2,1", 2,
            "class Box<T>:IDisposable{public T Item;public Box(T item){Item=item;}public void Dispose(){}}");
        yield return Case("using_move_return", "R result=Make();result.Dispose();return 7;", "1", 1, methods:
            "static R Make(){using R value=new();return value;}");
        yield return Case("ordinary_same_name", "Plain value=new();value.Dispose();return 7;", "", 1,
            "class Plain{public void Dispose(){}}");
        yield return Case("generic_overload_is_ordinary", "Overloaded value=new();Call(ref value);value.Tag=7;return value.Tag;", "1", 1,
            "interface J:IDisposable{void Dispose<V>();}class Overloaded:J{public int Tag;public void Dispose(){}public void Dispose<V>(){}}",
            "static void Call<T>(ref T value)where T:J{value.Dispose<int>();}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Resources_are_disposed_once_in_normal_exit_order(string name, string source, string order, int allocations)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        var actual = result.Events.Where(value => value.StartsWith("dispose:")).Select(value => value[(value.LastIndexOf('#')+1)..]);
        Assert.Equal(order.Length == 0 ? [] : order.Split(','), actual);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("R r=new();r.Dispose();return r.Tag;", "OWN2001")]
    [InlineData("R r=new();r.Dispose();r.Dispose();return 0;", "OWN2001")]
    [InlineData("R r=new();ref readonly int alias=ref r.Tag;r.Dispose();return alias;", "OWN2002")]
    [InlineData("R r=new(){Child=new R()};R child=(R)r.Child;return 0;", "SHP3070")]
    [InlineData("R r=new(){Child=new R()};((R)r.Child).Dispose();return 0;", "SHP3070")]
    [InlineData("using R r=new();r=new();return 0;", "SHP3070")]
    [InlineData("using R r=new();ref R alias=ref r;return 0;", "SHP3006")]
    [InlineData("using int number=7;return 0;", "SHP3070")]
    [InlineData("using R r;return 0;", "SHP3070")]
    [InlineData("R[] data={new R()};data[0].Dispose();return 0;", "SHP3014")]
    [InlineData("R? value=new R();value?.Dispose();return 0;", "SHP3014")]
    public void Consumption_and_using_bindings_preserve_ownership(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct S:IDisposable{public void Dispose(){}}", "", "SHP3070")]
    [InlineData("class Bad:IDisposable{}", "", "SHP3041")]
    [InlineData("class Bad:IDisposable{private void Dispose(){}}", "", "SHP3041")]
    [InlineData("interface I{void Dispose();}class Bad:IDisposable,I{public void Dispose(){}}", "", "SHP3070")]
    [InlineData("", "static void Bad(in R value){value.Dispose();}", "SHP3006")]
    [InlineData("", "static void Bad<T>(ref T value)where T:IDisposable{value.Dispose();}", "OWN2001")]
    [InlineData("", "static void Bad<T>(T value)where T:IDisposable{value.Dispose();value.Dispose();}", "OWN2001")]
    [InlineData("class Bad:IDisposable{public void Dispose(){Dispose();}}", "", "SHP3070")]
    public void Invalid_unused_declarations_and_templates_are_rejected(string types, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", types, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("using R value=new();Replace(ref value);return 0;", "", "static void Replace(ref R value){value=new();}")]
    [InlineData("using R value=new();value.Replace();return 0;", "static class E{public static void Replace(this ref R value){value=new();}}", "")]
    [InlineData("using R value=new();Holder holder=new(ref value);return 0;", "struct Holder{public Holder(ref R value){value=new();}}", "")]
    public void Using_handles_cannot_be_replaced_through_explicit_or_extension_ref_calls(string body, string types, string methods)
    {
        var compilation = FrontendTests.Compile(Source(body, types, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3006");
    }

    [Fact]
    public void A_same_named_source_interface_does_not_acquire_native_disposal()
    {
        var compilation = FrontendTests.Compile(Source("Plain value=new();value.Dispose();return 7;",
            "namespace Foreign{interface IDisposable{void Dispose();}}class Plain:Foreign.IDisposable{public void Dispose(){}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.DropCount);
        Assert.DoesNotContain(result.Events, value => value.StartsWith("dispose:"));
    }

    [Theory]
    [InlineData("class Holder{public R Value;}", "2", 2)]
    [InlineData("struct Holder{public R Value;}", "1", 1)]
    public void Moving_resources_out_of_ordinary_owners_keeps_field_cleanup_exact(string types, string identity, int allocations)
    {
        var compilation = FrontendTests.Compile(Source("Holder holder=new(){Value=new R()};R moved=holder.Value;moved.Dispose();return 7;", types));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(new[]{"dispose:R#"+identity}, result.Events.Where(value => value.StartsWith("dispose:")));
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("using(R value=new()){value.Touch();}return 7;")]
    [InlineData("using R value=new();value.Tag=7;return value.Tag;")]
    public void Common_using_syntax_and_mutable_payloads_match_csharp(string body)
    {
        var source = Source(body);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Fact]
    public void Readonly_hook_uses_the_actual_receiver_abi_without_changing_layout()
    {
        var compilation = FrontendTests.Compile(Source("using ReadOnlyResource resource=new(){Tag=7};return resource.Tag;", ReadOnlyResource));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var type = compilation.Hir!.Types.Single(value => value.Name == "ReadOnlyResource");
        Assert.Equal(8, TargetLayout.Get(type).Size);
        Assert.Equal(4, TargetLayout.GetObjectPayload(type).Size);
        Assert.True(type.Disposer!.PassesObjectPayload(0));
        Assert.Equal(7, compilation.InterpretWithResources().ExitCode);
        Assert.Contains($"call void @s{type.Disposer.Id}(ptr %object)", compilation.EmitLlvm());
    }

    [Fact]
    public void Panic_preserves_the_original_failure_without_running_user_cleanup()
    {
        var compilation = FrontendTests.Compile(Source("using R r=new(){Tag=-1};int[] data={0};return data[1];"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("索引", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_scope_hooks_and_explicit_consumption(bool panic)
    {
        var source = panic ? Source("using R r=new(){Tag=-1};return 7;")
            : Source("Parent parent=new(){Child=new R{Tag=7}};parent.Dispose();Use(new R());using(var r=new R()){r.Touch();}using ReadOnlyResource resource=new(){Tag=7};return 7;",
                ReadOnlyResource+"class Parent:IDisposable{public R Child;public void Dispose(){if(Child.Tag!=7)_=Program.Crash();}}", methods:
                "static void Use<T>(T value)where T:IDisposable{value.Dispose();}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "disposal.exe"), optimize:true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
