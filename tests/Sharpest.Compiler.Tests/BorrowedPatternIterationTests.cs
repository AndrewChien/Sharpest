using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class BorrowedPatternIterationTests
{
    private const string Types = """
        using System;
        ref struct Cursor{
            readonly ReadOnlySpan<int> values;
            int next;
            public Cursor(ReadOnlySpan<int> input){values=input;next=0;}
            public bool MoveNext(){if(next>=values.Length)return false;next++;return true;}
            public readonly ref readonly int Current=>ref values[next-1];
            public readonly int Position=>next;
            public void Advance(int count){next+=count;}
            public readonly Cursor GetEnumerator()=>this;
        }
        readonly ref struct Values{
            readonly ReadOnlySpan<int> values;
            public Values(ReadOnlySpan<int> input){values=input;}
            public Cursor GetEnumerator()=>new Cursor(values);
        }
        struct Owner{
            public int[] Data;
            public readonly Cursor GetEnumerator()=>new Cursor(Data);
        }
        """;
    private static string Source(string body, string methods = "", string types = "") =>
        Types + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, int expected, int allocations = 1, string methods = "", string types = "") =>
        [name, Source(body, methods, types), expected, allocations];

    public static IEnumerable<object[]> ValuesCases()
    {
        yield return Case("borrowed_source", "int[] data={1,2,3};Values source=new(data);int sum=0;foreach(var item in source)sum+=item;return sum+data.Length;", 9);
        yield return Case("owning_source", "Owner source=new(){Data=new int[]{1,2,3}};int sum=0;foreach(var item in source)sum+=item;return sum+source.Data.Length;", 9);
        yield return Case("cursor_source", "int[] data={1,2,3};Cursor source=new(data);int sum=0;foreach(var item in source)sum+=item;return sum+source.Position;", 6);
        yield return Case("readonly_header", "int[] data={1,2,3};Values source=new(data);int sum=0;foreach(ref readonly int item in source)sum+=Read(in item);return sum;", 6, methods:"static int Read(in int value)=>value;");
        yield return Case("temporary_source", "int[] data={1,2,3};int sum=0;foreach(var item in new Values(data))sum+=item;return sum;", 6);
        yield return Case("continue_break", "int[] data={1,2,3,4};int sum=0;foreach(var item in new Values(data)){if(item==1)continue;sum+=item;if(item==3)break;}data[0]=9;return sum;", 5);
        yield return Case("return", "int[] data={1,2,3};foreach(ref readonly var item in new Values(data))return item;return 0;", 1);
        yield return Case("empty", "ReadOnlySpan<int> input=ReadOnlySpan<int>.Empty;foreach(var item in new Values(input))return 1;return 0;", 0, 0);
        yield return Case("nested", "int[] data={1,2};Values source=new(data);int sum=0;foreach(var item in source)foreach(var other in source)sum+=item+other;return sum;", 12);
        yield return Case("stack", "ReadOnlySpan<int> input=stackalloc int[]{1,2,3};int sum=0;foreach(var item in new Values(input))sum+=item;return sum;", 6, 0);
        yield return Case("static", "ReadOnlySpan<int> input=[1,2,3];int sum=0;foreach(var item in new Values(input))sum+=item;return sum;", 6, 0);
        yield return Case("factory", "int[] data={1,2,3};int sum=0;foreach(var item in Make(data))sum+=item;return sum;", 6, methods:"static Values Make(ReadOnlySpan<int> data)=>new Values(data);");
        yield return Case("copy_state", "int[] data={1,2,3};Cursor first=new(data);Cursor second=first;first.MoveNext();first.MoveNext();second.MoveNext();return first.Current*10+second.Current;", 21);
        yield return Case("mutable_state", "int[] data={1,2,3};Cursor cursor=new(data);cursor.Advance(1);cursor.MoveNext();return cursor.Current;", 2);
        yield return Case("data_reference_survives_cursor_advance", "int[] data={1,2,3};Cursor cursor=new(data);cursor.MoveNext();ref readonly int first=ref cursor.Current;cursor.MoveNext();return first*10+cursor.Current;", 12);
        yield return Case("last_use", "int[] data={1,2,3};Values source=new(data);int sum=0;foreach(var item in source)sum+=item;data[0]=9;return sum+data[0];", 15);
        yield return Case("generic_owner", "int[] data={1,2,3};GenericValues<int> source=new(data);int sum=0;foreach(var item in source)sum+=item;return sum;", 6, types:"readonly ref struct GenericValues<T>where T:unmanaged{readonly ReadOnlySpan<T> data;public GenericValues(ReadOnlySpan<T> input){data=input;}public GenericCursor<T> GetEnumerator()=>new GenericCursor<T>(data);}ref struct GenericCursor<T>where T:unmanaged{readonly ReadOnlySpan<T> data;int i;public GenericCursor(ReadOnlySpan<T> input){data=input;i=0;}public bool MoveNext(){if(i>=data.Length)return false;i++;return true;}public readonly T Current=>data[i-1];}");
        yield return Case("extension", "int[] data={1,2,3};Plain source=new(data);int sum=0;foreach(var item in source)sum+=item;return sum;", 6, types:"readonly ref struct Plain{public readonly ReadOnlySpan<int> Data;public Plain(ReadOnlySpan<int> input){Data=input;}}static class Extensions{public static Cursor GetEnumerator(this Plain source)=>new Cursor(source.Data);}");
    }

    [Theory] [MemberData(nameof(ValuesCases))]
    public void Borrowed_patterns_match_csharp_and_resources(string name, string source, int expected, int allocations)
    {
        _ = name;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, expected, allocations);
    }

    private const string First = "static ref readonly int First(ReadOnlySpan<int> data){foreach(ref readonly var item in new Values(data))return ref item;return ref data[0];}";

    [Fact]
    public void Borrowed_element_reference_may_outlive_the_enumerator_when_input_survives()
    {
        var source = Source("int[] data={7,8};ref readonly int item=ref First(data);return item;", First);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 7, 1);
    }

    [Fact]
    public void Constrained_source_keeps_its_declared_borrow_return_contract()
    {
        const string attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
        var source = Source("Owner source=new(){Data=new int[]{1,2,3}};return Sum(ref source);",
            "static int Sum<T>(ref T source)where T:ISource{int sum=0;foreach(var item in source)sum+=item;return sum;}",
            "interface ISource{[return:Sharpest.CompilerServices.BorrowedFrom(\"this\")]Cursor GetEnumerator();}")
            .Replace("struct Owner{", "struct Owner:ISource{");
        Assert.Equal(6, CSharpDifferentialTests.ExecuteCSharp(source, attributes));
        Check(source, 6, 1);
    }

    [Fact]
    public void Cursor_layout_contains_only_the_view_and_copy_state()
    {
        var compilation = FrontendTests.Compile(Source("return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var cursor = Assert.Single(compilation.Hir!.Types, type => type.Name == "Cursor");
        var layout = TargetLayout.Get(cursor);
        Assert.Equal(24, layout.Size);
        Assert.Equal(new[] { 0, 16 }, layout.Fields.Select(field => field.Offset));
        Assert.True(cursor.IsCopy);
        Assert.False(cursor.HasDefaultValue);
    }
    [Fact]
    public void Copy_state_fields_and_auto_properties_can_change_without_rebinding_borrows()
    {
        const string types = """
            ref struct State{
                public readonly ReadOnlySpan<int> Data;
                public int Count;
                public int Total{get;set;}
                public State(ReadOnlySpan<int> input){Data=input;Count=0;Total=0;}
                public void Step(){Count++;Total+=Data[Count-1];}
            }
            """;
        var source = Source("int[] data={3,4};State state=new(data);state.Step();state.Count=1;state.Step();state.Total++;return state.Total;", types:types);
        Assert.Equal(8, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 8, 1);
    }

    [Theory]
    [InlineData("int[] data={1,2,3};Values source=new(data);foreach(var item in source){data[0]=9;}return 0;", "", "OWN2002")]
    [InlineData("int[] data={1,2,3};Values source=new(data);foreach(var item in source){data=new int[]{9};}return 0;", "", "OWN2002")]
    [InlineData("Owner source=new(){Data=new int[]{1,2,3}};foreach(var item in source){source.Data=new int[]{9};}return 0;", "", "OWN2002")]
    [InlineData("int[] data={1,2,3};Values source=new(data);foreach(ref var item in source){}return 0;", "", "SHP3006")]
    [InlineData("int[] data={1};Cursor cursor=new(data);cursor.MoveNext();ref readonly int item=ref cursor.Current;data[0]=9;return item;", "", "OWN2002")]
    [InlineData("int[] data={1};Cursor cursor=new(data);cursor.MoveNext();ref readonly int item=ref cursor.Current;cursor.Advance(0);data=new int[]{9};return item;", "", "OWN2002")]
    [InlineData("return 0;", "static Cursor Bad(){int[] data={1};return new Cursor(data);}", "SHP3010")]
    [InlineData("return 0;", "static Cursor Bad(int[] data)=>new Cursor(data);", "SHP3010")]
    [InlineData("return 0;", "static ref readonly int Bad(Owner source){foreach(ref readonly var item in source)return ref item;return ref source.Data[0];}", "SHP3010")]
    [InlineData("return 0;", "static void Bad(Cursor cursor){cursor=new Cursor(ReadOnlySpan<int>.Empty);}", "SHP3013")]
    public void Invalid_sources_permissions_and_escapes_are_rejected(string body, string methods, string code)
        => Reject(Source(body, methods), code);

    [Theory]
    [InlineData("ref struct Bad{ReadOnlySpan<int> Data;public Bad(ReadOnlySpan<int> input){Data=input;}}", "SHP3034")]
    [InlineData("ref struct Bad{public ReadOnlySpan<int> Data{get;set;}public Bad(ReadOnlySpan<int> input){Data=input;}}", "SHP3034")]
    [InlineData("ref struct Bad{readonly Span<int> Data;public Bad(Span<int> input){Data=input;}}", "SHP3034")]
    [InlineData("ref struct Bad{readonly ReadOnlySpan<int> Data;int[] owned;public Bad(ReadOnlySpan<int> input){Data=input;owned=new int[0];}}", "SHP3034")]
    [InlineData("ref struct Bad{readonly ReadOnlySpan<int> Data;public Bad(ReadOnlySpan<int> input){} }", "SHP2001")]
    [InlineData("ref struct Bad{readonly ReadOnlySpan<int> Data;public Bad(ReadOnlySpan<int> input){Data=input;}public void Set(ReadOnlySpan<int> input){Data=input;}}", "SHP3013")]
    public void Mutable_aggregates_keep_borrow_fields_fixed_and_storage_restricted(string types, string code)
        => Reject(Source("return 0;", types:types), code);

    [Theory]
    [InlineData("int[] data={1};State state=new(data);ref int alias=ref state.Count;state.Step();return alias;")]
    [InlineData("int[] data={1};State state=new(data);return state.Combine(state.StepValue());")]
    public void Active_header_aliases_and_overlapping_mutations_are_rejected(string body)
    {
        const string types = "ref struct State{readonly ReadOnlySpan<int> data;public int Count;public State(ReadOnlySpan<int> input){data=input;Count=0;}public void Step(){Count++;}public int StepValue(){Count++;return Count;}public int Combine(int value)=>Count+value;}";
        Reject(Source(body, types:types), "OWN2002");
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_borrowed_enumerators_use_actual_state_and_original_data(bool optimize)
    {
        var source = Source("int[] data={1,2,3};Owner owner=new(){Data=data};int sum=0;foreach(ref readonly var item in owner)sum+=item;ReadOnlySpan<int> stack=stackalloc int[]{4,5};foreach(var item in new Values(stack))sum+=item;owner.Data[0]=9;Console.Write(sum);Console.Write(owner.Data[0]);ref readonly int first=ref First(owner.Data);Console.Write(first);return 0;", First);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "borrowed-pattern.exe"), optimize:optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("1599", result.StandardOutput);
    }

    private static void Check(string source, int expected, int allocations)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
