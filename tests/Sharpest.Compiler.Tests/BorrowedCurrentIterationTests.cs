using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class BorrowedCurrentIterationTests
{
    private const string Types = """
        using System;
        ref struct Windows{
            readonly ReadOnlySpan<int> data;int next;
            public Windows(ReadOnlySpan<int> input){data=input;next=0;}
            public readonly Windows GetEnumerator()=>this;
            public bool MoveNext(){if(next>=data.Length)return false;next++;return true;}
            public readonly ReadOnlySpan<int> Current=>data.Slice(next-1,1);
        }
        readonly ref struct Row{
            readonly ReadOnlySpan<int> data;
            public Row(ReadOnlySpan<int> input){data=input;}
            public int First=>data[0];
            public ReadOnlySpan<int> Data=>data;
        }
        struct Owner{
            public int[] Data;
            public readonly Windows GetEnumerator()=>new Windows(Data);
        }
        struct WritableOwner{
            public int[] Data;
            public WritableCursor GetEnumerator(){var moved=Data;Data=new int[0];return new WritableCursor{Data=moved};}
        }
        struct WritableCursor{
            public int[] Data;int next;
            public bool MoveNext(){if(next>=Data.Length)return false;next++;return true;}
            public Span<int> Current=>Data.AsSpan(next-1,1);
        }
        """;
    private const string First = "static ReadOnlySpan<int> First(ReadOnlySpan<int> input){foreach(var window in new Windows(input))return window;return ReadOnlySpan<int>.Empty;}";
    private static string Source(string body, string methods = "", string types = "") =>
        Types + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["view", "int[] data={1,2,3};int sum=0;foreach(var window in new Windows(data))sum+=window[0];return sum;", 6, 1];
        yield return ["explicit_type", "int[] data={1,2,3};int sum=0;foreach(ReadOnlySpan<int> window in new Windows(data))sum+=window[0];return sum;", 6, 1];
        yield return ["owning_source", "Owner source=new(){Data=new int[]{1,2,3}};int sum=0;foreach(var window in source)sum+=window[0];return sum+source.Data.Length;", 9, 1];
        yield return ["stack", "ReadOnlySpan<int> data=stackalloc int[]{1,2,3};int sum=0;foreach(var window in new Windows(data))sum+=window[0];return sum;", 6, 0];
        yield return ["static", "ReadOnlySpan<int> data=[1,2,3];int sum=0;foreach(var window in new Windows(data))sum+=window[0];return sum;", 6, 0];
        yield return ["empty", "foreach(var window in new Windows(ReadOnlySpan<int>.Empty))return 1;return 0;", 0, 0];
        yield return ["continue_break_last_use", "int[] data={1,2,3};int sum=0;foreach(var window in new Windows(data)){if(window[0]==1)continue;sum+=window[0];break;}data[0]=9;return sum+data[0];", 11, 1];
        yield return ["writable", "WritableOwner source=new(){Data=new int[]{1,2,3}};int sum=0;foreach(var window in source){window[0]+=10;sum+=window[0];}return sum;", 36, 1];
        yield return ["nested", "int[] data={1,2};int sum=0;foreach(var left in new Windows(data))foreach(var right in new Windows(data))sum+=left[0]+right[0];return sum;", 12, 1];
    }

    [Theory] [MemberData(nameof(Values))]
    public void View_elements_match_csharp_and_resources(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, expected, allocations);
    }

    [Fact]
    public void View_element_can_be_traversed_with_builtin_foreach()
    {
        var source = Source("int[] data={1,2,3};int sum=0;foreach(var window in new Windows(data))foreach(int value in window)sum+=value;return sum;");
        Assert.Equal(6, CSharpDifferentialTests.ExecuteCSharp(source,
            languageVersion: Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp13));
        Check(source, 6, 1);
    }

    [Fact]
    public void Borrowed_aggregate_elements_preserve_their_underlying_input()
    {
        var source = Source("int[] data={1,2,3};int sum=0;foreach(var row in new Windows(data))sum+=row.First;return sum;")
            .Replace("public readonly ReadOnlySpan<int> Current=>data.Slice(next-1,1);", "public readonly Row Current=>new Row(data.Slice(next-1,1));");
        Assert.Equal(6, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 6, 1);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Aggregate_elements_may_return_only_when_their_source_survives(bool localSource)
    {
        var methods = localSource
            ? "static Row Read(){int[] data={7};foreach(var row in new Windows(data))return row;return new Row(data);}"
            : "static Row Read(ReadOnlySpan<int> data){foreach(var row in new Windows(data))return row;return new Row(data);}";
        var source = Source(localSource ? "return 0;" : "int[] data={7};Row row=Read(data);return row.First;", methods)
            .Replace("public readonly ReadOnlySpan<int> Current=>data.Slice(next-1,1);", "public readonly Row Current=>new Row(data.Slice(next-1,1));");
        if (localSource)
        {
            var compilation = FrontendTests.Compile(source);
            Assert.False(compilation.Success);
            Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3010");
            Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
        }
        else
        {
            Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
            Check(source, 7, 1);
        }
    }

    [Fact]
    public void Borrowed_auto_property_current_uses_its_actual_view()
    {
        const string types = "ref struct Single{public ReadOnlySpan<int> Current{get;}int next;public Single(ReadOnlySpan<int> data){Current=data;next=0;}public readonly Single GetEnumerator()=>this;public bool MoveNext(){next++;return next==1;}}";
        var source = Source("int[] data={3,4};int sum=0;foreach(var window in new Single(data))sum+=window[0]+window[1];return sum;", types:types);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 7, 1);
    }

    [Fact]
    public void Borrowed_current_from_external_input_can_outlive_the_enumerator()
    {
        var source = Source("int[] data={7,8};ReadOnlySpan<int> result=First(data);return result[0];", First);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 7, 1);
    }

    [Fact]
    public void Generic_enumerator_owner_preserves_the_view_element_type()
    {
        const string types = "ref struct GenericWindows<T>where T:unmanaged{readonly ReadOnlySpan<T> data;int next;public GenericWindows(ReadOnlySpan<T> input){data=input;next=0;}public readonly GenericWindows<T> GetEnumerator()=>this;public bool MoveNext(){if(next>=data.Length)return false;next++;return true;}public readonly ReadOnlySpan<T> Current=>data.Slice(next-1,1);}";
        var source = Source("int[] data={2,3};int sum=0;foreach(var window in new GenericWindows<int>(data))sum+=window[0];return sum;", types:types);
        Assert.Equal(5, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 5, 1);
    }

    [Fact]
    public void Interface_current_keeps_the_declared_borrow_contract()
    {
        const string attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.Property)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
        const string types = """
            interface ISource<E>{E GetEnumerator();}
            interface ICursor{bool MoveNext();[Sharpest.CompilerServices.BorrowedFrom("this")]Span<int> Current{get;}}
            """;
        const string methods = "static int Sum<S,E>(ref S source)where S:ISource<E>where E:ICursor{int sum=0;foreach(var window in source){window[0]++;sum+=window[0];}return sum;}";
        var source = Source("WritableOwner source=new(){Data=new int[]{1,2,3}};return Sum<WritableOwner,WritableCursor>(ref source);", methods, types)
            .Replace("struct WritableOwner{", "struct WritableOwner:ISource<WritableCursor>{")
            .Replace("struct WritableCursor{", "struct WritableCursor:ICursor{");
        Assert.Equal(9, CSharpDifferentialTests.ExecuteCSharp(source, attributes));
        Check(source, 9, 1);
    }

    [Fact]
    public void Static_current_and_unused_borrowed_contract_templates_are_valid()
    {
        const string types = "interface ISource<E>{E GetEnumerator();}interface ICursor{bool MoveNext();[Sharpest.CompilerServices.BorrowedFrom(\"this\")]ReadOnlySpan<int> Current{get;}}struct Empty{public Empty GetEnumerator()=>this;public bool MoveNext()=>false;public ReadOnlySpan<int> Current=>ReadOnlySpan<int>.Empty;}";
        var source = Source("foreach(var window in new Empty())return 1;return 0;", "static void Read<S,E>(ref S source)where S:ISource<E>where E:ICursor{foreach(var window in source){}}", types);
        Check(source, 0, 0);
    }

    [Theory]
    [InlineData("int[] data={1,2};foreach(var window in new Windows(data)){data[0]=9;return window[0];}return 0;", "", "OWN2002")]
    [InlineData("int[] data={1,2};foreach(var window in new Windows(data)){data=new int[]{9};return window[0];}return 0;", "", "OWN2002")]
    [InlineData("Owner source=new(){Data=new int[]{1,2}};foreach(var window in source){source.Data=new int[]{9};return window[0];}return 0;", "", "OWN2002")]
    [InlineData("return 0;", "static ReadOnlySpan<int> Bad(scoped ReadOnlySpan<int> data){foreach(var window in new Windows(data))return window;return ReadOnlySpan<int>.Empty;}", "SHP3010")]
    [InlineData("int[] data={1,2};foreach(var window in new Windows(data))window[0]=9;return 0;", "", "SHP3006")]
    [InlineData("int[] data={1,2};foreach(ref readonly var window in new Windows(data)){}return 0;", "", "SHP3017")]
    [InlineData("return 0;", "static ReadOnlySpan<int> Bad(){int[] data={1};foreach(var window in new Windows(data))return window;return ReadOnlySpan<int>.Empty;}", "SHP3010")]
    [InlineData("return 0;", "static Span<int> Bad(WritableOwner source){foreach(var window in source)return window;return Span<int>.Empty;}", "SHP3010")]
    [InlineData("int[] data={1};ReadOnlySpan<int> view=First(data);data[0]=9;return view[0];", First, "OWN2002")]
    public void Borrowed_elements_keep_permissions_and_reject_escapes(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int sum=0;foreach(var window in new ClosingSource()){sum+=window[0];}return sum;", 6, "3")]
    [InlineData("foreach(var window in new ClosingSource()){if(window[0]==1)continue;break;}return 0;", 0, "2")]
    [InlineData("foreach(var window in new ClosingSource())return window[0];return 0;", 1, "1")]
    public void Current_is_evaluated_once_and_owning_enumerator_disposes_after_use(string body, int expected, string output)
    {
        const string types = "class Closing:IDisposable{int[] data=new int[]{1,2,3};int next;int reads;public bool MoveNext(){if(next>=data.Length)return false;next++;return true;}public ReadOnlySpan<int> Current{get{reads++;return data.AsSpan(next-1,1);}}public void Dispose(){Console.Write(reads);}}";
        var source = Source(body, types:types + "struct ClosingSource{public Closing GetEnumerator()=>new Closing();}");
        using var outputWriter = new StringWriter();
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, output:outputWriter));
        Assert.Equal(output, outputWriter.ToString());
        Check(source, expected, 2, output);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_view_elements_use_real_slices_and_writable_data(bool optimize)
    {
        var source = Source("int[] data={1,2,3};int sum=0;foreach(var window in new Windows(data))sum+=window[0];WritableOwner source=new(){Data=new int[]{1,2,3}};foreach(var window in source){window[0]+=10;sum+=window[0];}Console.Write(sum);ReadOnlySpan<int> first=First(data);Console.Write(first[0]);return 0;", First);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "borrowed-current.exe"), optimize:optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("421", result.StandardOutput);
    }

    private static void Check(string source, int expected, int allocations, string output = "")
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(output, result.StandardOutput);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }
}
