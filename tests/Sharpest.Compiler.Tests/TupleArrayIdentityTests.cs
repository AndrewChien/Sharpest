using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class TupleArrayIdentityTests
{
    private static string Source(string body, string methods = "") => $$"""
        using System;
        using System.Collections.Generic;
        class Leaf { public int Value; }
        struct First { public int Value; }
        struct Second { public int Value; }
        enum Code { Zero }
        static class Program
        {
            {{methods}}
            public static int Main() { {{body}} }
        }
        """;

    public static IEnumerable<object[]> Values()
    {
        static object[] Case(string name, string body, int allocations = 1, string methods = "") => [name, Source(body, methods), allocations];
        yield return Case("original_initialization", "List<(int id,bool active)> values=new(){(1,false),(7,true)};(int id,bool active)[] target=new (int,bool)[2];values.CopyTo(target);return target[0].id==1&&target[1].id==7&&target[1].active?7:0;", 2);
        yield return Case("rename_both_directions", "(int a,bool b)[] first={(7,true)};(int,bool)[] second=first;(int value,bool valid)[] last=second;return last[0].valid?last[0].value:0;");
        yield return Case("replacement", "(int value,bool valid)[] target=new (int,bool)[1];target=new (int,bool)[]{(7,true)};return target[0].value;", 2);
        yield return Case("return_and_value_parameter", "return Read(Make());", methods: "static (int id,bool active)[] Make()=>new (int,bool)[]{(7,true)};static int Read((int value,bool valid)[] data)=>data[0].valid?data[0].value:0;");
        yield return Case("implicit_in", "(int,bool)[] data={(7,true)};int result=Read(data);return data.Length==1?result:0;", methods: "static int Read(in (int value,bool valid)[] data)=>data[0].value;");
        yield return Case("explicit_in", "(int,bool)[] data={(7,true)};int result=Read(in data);return data.Length==1?result:0;", methods: "static int Read(in (int value,bool valid)[] data)=>data[0].value;");
        yield return Case("ref_parameter", "(int,bool)[] data={(1,false)};Write(ref data);return data[0].Item2?data[0].Item1:0;", methods: "static void Write(ref (int value,bool valid)[] data){data[0]=(7,true);}");
        yield return Case("ref_replace", "(int,bool)[] data={(1,false)};Write(ref data);return data[0].Item1;", 2, "static void Write(ref (int value,bool valid)[] data){data=new (int,bool)[]{(7,true)};}");
        yield return Case("out_parameter", "(int,bool)[] data;Create(out data);return data[0].Item1;", methods: "static void Create(out (int value,bool valid)[] data){data=new (int,bool)[]{(7,true)};}");
        yield return Case("out_replace", "(int,bool)[] data={(1,false)};Create(out data);return data[0].Item1;", 2, "static void Create(out (int value,bool valid)[] data){data=new (int,bool)[]{(7,true)};}");
        yield return Case("ref_local", "(int,bool)[] data={(1,false)};ref (int value,bool valid)[] alias=ref data;alias[0]=(7,true);return data[0].Item1;");
        yield return Case("readonly_local", "(int,bool)[] data={(7,true)};ref readonly (int value,bool valid)[] alias=ref data;return alias[0].value;");
        yield return Case("ref_return", "(int,bool)[] data={(1,false)};ref (int value,bool valid)[] alias=ref Get(ref data);alias[0]=(7,true);return data[0].Item1;", methods: "static ref (int value,bool valid)[] Get(ref (int,bool)[] data)=>ref data;");
        yield return Case("cast_element_write", "(int,bool)[] data={(1,false)};(((int value,bool valid)[])data)[0]=(7,true);return data[0].Item1;");
        yield return Case("nested_tuple", "((int,bool),int)[] data={((7,true),0)};((int value,bool valid) pair,int tag)[] result=data;return result[0].pair.valid?result[0].pair.value:0;");
        yield return Case("jagged", "(int,bool)[][] data={new (int,bool)[]{(7,true)}};(int value,bool valid)[][] result=data;return result[0][0].value;", 2);
        yield return Case("array_inside_tuple", "((int,bool)[],int)[] data={(new (int,bool)[]{(7,true)},0)};((int value,bool valid)[] items,int tag)[] result=data;return result[0].items[0].value;", 2);
        yield return Case("nullable_tuple", "(int,bool)?[] data={null,(7,true)};(int value,bool valid)?[] result=data;return result[0].HasValue?0:result[1].Value.value;");
        yield return Case("conditional_names", "bool choose=true;var data=choose?new (int keep,bool old)[]{(7,true)}:new (int keep,bool renamed)[]{(1,false)};return data[0].keep;");
        yield return Case("switch_names", "int choose=1;var data=choose switch{1=>new (int keep,bool old)[]{(7,true)},_=>new (int keep,bool renamed)[]{(1,false)}};return data[0].keep;");
        yield return Case("writable_span", "(int,bool)[] data={(1,false)};Span<(int value,bool valid)> view=data;view[0]=(7,true);return data[0].Item1;");
        yield return Case("readonly_span", "(int,bool)[] data={(7,true)};ReadOnlySpan<(int value,bool valid)> view=data;return view[0].value;");
        yield return Case("copy_to_renamed_target", "List<(int id,bool active)> values=new(){(7,true)};(int value,bool valid)[] target=new (int,bool)[1];values.CopyTo(target);return target[0].valid?target[0].value:0;", 2);
        yield return Case("empty", "(Leaf value,int tag)[] data=new (Leaf,int)[0];return data.Length==0?7:0;", 0);
        yield return Case("owning_temporary", "return Take(Make());", 2, "static (Leaf,int)[] Make()=>new (Leaf,int)[]{(new Leaf{Value=7},0)};static int Take((Leaf child,int tag)[] data)=>data[0].child.Value;");
        yield return Case("owning_reverse_replace", "(Leaf child,int tag)[] data=new (Leaf,int)[]{(new Leaf{Value=1},0),(new Leaf{Value=2},0)};Span<(Leaf item,int code)> view=data;view.Reverse();(Leaf value,int key)[] result=data;result[0]=(new Leaf{Value=7},0);return result[1].value.Value==1?result[0].value.Value:0;", 4);
        yield return Case("owning_early_return", "(Leaf child,int tag)[] data=new (Leaf,int)[]{(new Leaf{Value=7},0)};if(data[0].child.Value==7)return 7;return 0;", 2);
        yield return Case("discard_temporary", "_=((Leaf child,int tag)[])Make();return 7;", 2, "static (Leaf,int)[] Make()=>new (Leaf,int)[]{(new Leaf{Value=7},0)};");
        yield return Case("unused_temporary", "{(Leaf child,int tag)[] unused=((Leaf child,int tag)[])Make();}return 7;", 2, "static (Leaf,int)[] Make()=>new (Leaf,int)[]{(new Leaf{Value=7},0)};");
        yield return Case("generic_owning", "(Leaf,bool)[] data={(new Leaf{Value=7},true)};var renamed=Rename(data);return renamed[0].valid?renamed[0].value.Value:0;", 2, "static (T value,bool valid)[] Rename<T>((T,bool)[] data)=>data;");
        yield return Case("owning_text", "int number=7;(string,int)[] data={($\"{number}\",0)};(string text,int tag)[] renamed=data;return renamed[0].text==\"7\"?7:0;", 2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Names_preserve_values_resources_and_existing_storage(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("(byte,bool)[] a=new (byte,bool)[1];(int value,bool valid)[] b=a;")]
    [InlineData("(int,bool)[] a=new (int,bool)[1];(byte value,bool valid)[] b=((byte value,bool valid)[])a;")]
    [InlineData("(int,bool)[] a=new (int,bool)[1];(int value,bool valid,int tag)[] b=a;")]
    [InlineData("(Code,bool)[] a=new (Code,bool)[1];(int value,bool valid)[] b=a;")]
    [InlineData("(First,bool)[] a=new (First,bool)[1];(Second value,bool valid)[] b=a;")]
    [InlineData("(int,bool)[] a=new (int,bool)[1];(int value,bool valid)?[] b=a;")]
    [InlineData("(int,bool)[][] a=new (int,bool)[0][];(int value,bool valid)[] b=a;")]
    public void Different_element_types_are_not_reinterpreted(string body)
    {
        var compilation = FrontendTests.Compile(Source(body + "return 0;"));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("(int,bool)[] a={(7,true)};(int value,bool valid)[] b=a;return a.Length;", "", "OWN2001")]
    [InlineData("(int,bool)[] a={(7,true)};Take(a);return a.Length;", "static void Take((int value,bool valid)[] a){}", "OWN2001")]
    [InlineData("(int,bool)[] a={(7,true)};ReadOnlySpan<(int value,bool valid)> view=a;(int x,bool y)[] b=a;return view[0].value;", "", "OWN2002")]
    [InlineData("(int,bool)[] a={(7,true)};ref int item=ref a[0].Item1;List<(int value,bool valid)> values=new(){(1,false)};values.CopyTo(a);return item;", "", "OWN2002")]
    [InlineData("return 0;", "static void Bad(in (int,bool)[] a){List<(int value,bool valid)> values=new();values.CopyTo(a);}", "SHP3006")]
    [InlineData("return 0;", "static void Bad(in (int,bool)[] a){Span<(int value,bool valid)> view=((int value,bool valid)[])a;}", "SHP3006")]
    [InlineData("return 0;", "static void Bad(in (int,bool)[] a){(((int value,bool valid)[])a)[0]=(7,true);}", "SHP3006")]
    [InlineData("(int,bool)[] a={(7,true)};ref (int value,bool valid)[] b=ref ((int value,bool valid)[])a;return 0;", "", "SHP3008")]
    [InlineData("(int,bool)[] a={(7,true)};Write(ref ((int value,bool valid)[])a);return 0;", "static void Write(ref (int value,bool valid)[] a){}", "SHP3004")]
    public void Moves_borrows_readonly_and_ref_positions_are_preserved(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_names_preserve_borrowed_storage_and_owning_drops(bool owning)
    {
        var source = owning ? Source("return Take(Make());", """
            static (Leaf,int)[] Make()=>new (Leaf,int)[]{(new Leaf{Value=1},0),(new Leaf{Value=7},0)};
            static int Take((Leaf child,int tag)[] data){Span<(Leaf item,int code)> view=data;view.Reverse();return data[0].child.Value;}
            """) : Source("""
            (int,bool)[] data={(1,false)};Write(ref data);
            ReadOnlySpan<(int id,bool active)> view=data;if(!view[0].active||view[0].id!=7)return 1;
            List<(int value,bool valid)> values=new(){(3,true)};values.CopyTo(data);
            return data[0].Item2&&data[0].Item1==3?7:2;
            """, "static void Write(ref (int value,bool valid)[] data){data[0]=(7,true);}");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "tuple-array.exe"), optimize: true);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
