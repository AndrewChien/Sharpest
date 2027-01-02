using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class ExtensionPatternIterationTests
{
    private const string Types = """
        struct Numbers{public int Count;public int Calls;}
        struct Cursor{public int Count;int i;public bool MoveNext(){i++;return i<=Count;}public readonly int Current=>i;}
        """;
    private const string Basic = "public static Cursor GetEnumerator(this Numbers source)=>new Cursor{Count=source.Count};";
    private static string Source(string extensions, string body, string types = "", string methods = "", string imports = "using Tools;") =>
        "using System;" + imports + Types + types + "namespace Tools{static class Extensions{" + extensions + "}}static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string extensions, string body, int expected, string types = "", string methods = "", string imports = "using Tools;", int allocations = 0) =>
        [name, Source(extensions, body, types, methods, imports), expected, allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("value", Basic, "int sum=0;foreach(var item in new Numbers{Count=3})sum+=item;return sum;", 6);
        yield return Case("empty", Basic, "foreach(var item in new Numbers())return 1;return 0;", 0);
        yield return Case("continue_break", Basic, "int sum=0;foreach(int item in new Numbers{Count=4}){if(item==1)continue;sum+=item;if(item==3)break;}return sum;", 5);
        yield return Case("return", Basic, "foreach(var item in new Numbers{Count=3})return item;return 0;", 1);
        yield return Case("nested", Basic, "int sum=0;foreach(var item in new Numbers{Count=2})foreach(var other in new Numbers{Count=3})sum+=item+other;return sum;", 21);
        yield return Case("scalar", "public static Cursor GetEnumerator(this int count)=>new Cursor{Count=count};", "int sum=0;foreach(var item in 3)sum+=item;return sum;", 6);
        yield return Case("enum", "public static Cursor GetEnumerator(this Size size)=>new Cursor{Count=(int)size};", "int sum=0;foreach(var item in Size.Three)sum+=item;return sum;", 6, "enum Size{Three=3}");
        yield return Case("readonly", "public static Cursor GetEnumerator(this in Numbers source)=>new Cursor{Count=source.Count};", "Numbers source=new(){Count=3};return Sum(in source);", 6, methods:"static int Sum(in Numbers source){int sum=0;foreach(var item in source)sum+=item;return sum;}");
        yield return Case("readonly_temporary", "public static Cursor GetEnumerator(this in Numbers source)=>new Cursor{Count=source.Count};", "int sum=0;foreach(var item in new Numbers{Count=3})sum+=item;return sum;", 6);
        yield return Case("once", Basic, "int calls=0;int sum=0;foreach(var item in Make(out int trace,ref calls))sum+=item+trace;return sum+calls;", 13, methods:"static Numbers Make(out int trace,ref int calls){trace=2;calls++;return new Numbers{Count=3};}");
        yield return Case("instance_priority", "public static Cursor GetEnumerator(this Instance source)=>new Cursor{Count=9};", "int sum=0;foreach(var item in new Instance())sum+=item;return sum;", 6, "struct Instance{public Cursor GetEnumerator()=>new Cursor{Count=3};}");
        yield return Case("non_generic_priority", "public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=2};" + Basic, "int sum=0;foreach(var item in new Numbers{Count=3})sum+=item;return sum;", 6);
        yield return Case("value_in_priority", Basic + "public static Cursor GetEnumerator(this in Numbers source)=>new Cursor{Count=9};", "Numbers source=new(){Count=3};int sum=0;foreach(var item in source)sum+=item;return sum;", 6);
        yield return Case("template_selection", "public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=2};" + Basic, "Numbers source=new(){Count=3};int count=0;foreach(var item in source)count++;return count+Count(source);", 5, methods:"static int Count<T>(T source){int count=0;foreach(var item in source)count++;return count;}");
        yield return Case("template_instance_selection", "public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=2};", "Instance source=new();return Count(source);", 2, "struct Instance{public Cursor GetEnumerator()=>new Cursor{Count=3};}", "static int Count<T>(T source){int count=0;foreach(var item in source)count++;return count;}");
        yield return Case("optional", "public static Cursor GetEnumerator(this Numbers source,int count=3)=>new Cursor{Count=count};", "int sum=0;foreach(var item in new Numbers())sum+=item;return sum;", 6);
        yield return Case("params", "public static Cursor GetEnumerator(this Numbers source,params int[] unused)=>new Cursor{Count=3+unused.Length};", "int sum=0;foreach(var item in new Numbers())sum+=item;return sum;", 6);
        yield return Case("zero_beats_optional", Basic + "public static Cursor GetEnumerator(this Numbers source,int count=9)=>new Cursor{Count=count};", "int sum=0;foreach(var item in new Numbers{Count=3})sum+=item;return sum;", 6);
        yield return Case("using_static", Basic, "int sum=0;foreach(var item in new Numbers{Count=3})sum+=item;return sum;", 6, imports:"using static Tools.Extensions;");
        yield return Case("generic_owner", "public static ItemCursor<T> GetEnumerator<T>(this Repeat<T> source)where T:unmanaged=>new ItemCursor<T>{Value=source.Value};", "Repeat<int> source=new(){Value=7};int sum=0;foreach(var item in source)sum+=item;return sum+Count(source);", 24, "struct Repeat<T>where T:unmanaged{public T Value;}struct ItemCursor<T>where T:unmanaged{public T Value;int i;public bool MoveNext(){i++;return i<=3;}public readonly T Current=>Value;}", "static int Count<T>(Repeat<T> source)where T:unmanaged{int count=0;foreach(var item in source)count++;return count;}");
        yield return Case("tuple", "public static PairCursor GetEnumerator(this Numbers source)=>new PairCursor();", "int sum=0;foreach(var(a,b) in new Numbers())sum+=a+b;return sum;", 66, "struct PairCursor{int i;public bool MoveNext(){i++;return i<=3;}public readonly(int,int) Current=>(i,i*10);}");
        yield return Case("array_priority", "public static Cursor GetEnumerator(this int[] source)=>new Cursor{Count=9};", "int sum=0;foreach(var item in new int[]{1,2,3})sum+=item;return sum;", 6, allocations:1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Extension_patterns_match_csharp_and_resources(string name, string source, int expected, int allocations)
    {
        _ = name;
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, expected, allocations);
    }

    [Fact]
    public void Inapplicable_instance_method_allows_extension_fallback()
    {
        var source = Source(Basic, "int sum=0;foreach(var item in new Numbers{Count=3})sum+=item;return sum;")
            .Replace("public int Count;public int Calls;}", "public int Count;public int Calls;public Cursor GetEnumerator(int unused)=>new Cursor{Count=9};}");
        Assert.Equal(6, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 6, 0);
    }

    [Fact]
    public void Scope_lookup_stops_at_the_nearest_namespace_and_keeps_template_choices()
    {
        const string source = """
            using Far;
            struct Numbers{}
            struct Cursor{public int Count;int i;public bool MoveNext(){i++;return i<=Count;}public readonly int Current=>i;}
            namespace Far{static class More{public static Cursor GetEnumerator(this Numbers source)=>new Cursor{Count=9};}}
            namespace Near{
                static class Extensions{public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=3};}
                static class Algorithm{public static int Sum<T>(T source){int sum=0;foreach(var item in source)sum+=item;return sum;}}
            }
            static class Program{public static int Main()=>Near.Algorithm.Sum(new Numbers());}
            """;
        Assert.Equal(6, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 6, 0);
    }

    [Fact]
    public void Global_static_import_is_visible_in_another_source_file()
    {
        var source = Source(Basic, "int sum=0;foreach(var item in new Numbers{Count=3})sum+=item;return sum;", imports:"");
        var support = new[] { "global using static Tools.Extensions;" };
        Assert.Equal(6, CSharpDifferentialTests.ExecuteCSharp(source, additionalSources:support));
        var compilation = Compilation.Create([new("main.sp", source), new("imports.sp", support[0])]);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(6, compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Extension_receiver_infers_a_constrained_enumerator_result()
    {
        var source = Source("public static E GetEnumerator<E>(this Factory<E> source)where E:ICursor,new()=>new E();",
            "return Count(new Factory<RealCursor>());",
            "interface ICursor{bool MoveNext();int Current{get;}}struct Factory<E>where E:ICursor,new(){}struct RealCursor:ICursor{int i;public bool MoveNext(){i++;return i<=3;}public readonly int Current=>i;}",
            "static int Count<E>(Factory<E> source)where E:ICursor,new(){int sum=0;foreach(var item in source)sum+=item;return sum;}");
        Assert.Equal(6, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 6, 0);
    }

    [Theory]
    [InlineData("Numbers source=new();foreach(var item in source){}return 0;")]
    [InlineData("Box box=new();foreach(var item in box.Value){}return 0;")]
    public void Ref_extension_entry_is_rejected_like_csharp_even_for_a_variable(string body)
    {
        var source = Source("public static Cursor GetEnumerator(this ref Numbers source)=>new Cursor();", body, "struct Box{public Numbers Value;}");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Contains("CS1510", error.Message);
        Reject(source, "SHP3004");
    }
    [Fact]
    public void Template_extension_selection_survives_intrinsic_array_and_string_types()
    {
        var source = Source("public static Cursor GetEnumerator<T>(this T source)=>new Cursor{Count=2};",
            "int[] numbers=new int[]{4,5,6};return Count(numbers)+Count(\"abc\");", methods:
            "static int Count<T>(T source){int count=0;foreach(var item in source)count++;return count;}");
        Assert.Equal(4, CSharpDifferentialTests.ExecuteCSharp(source));
        Check(source, 4, 1);
    }
    private const string OwnedTypes = """
        class Leaf{public int Value;}
        struct Owning{public Leaf[] Data;}
        class OwningCursor:IDisposable{
            public Leaf[] Data;int i;
            public bool MoveNext(){i++;return i<=Data.Length;}
            public ref Leaf Current=>ref Data[i-1];
            public void Dispose(){foreach(var leaf in Data)Console.Write(leaf.Value);}
        }
        """;
    private const string OwnedExtension = "public static OwningCursor GetEnumerator(this Owning source)=>new OwningCursor{Data=source.Data};";
    private const string OwnedSource = "Owning source=new(){Data=new Leaf[]{new(){Value=1},new(){Value=2},new(){Value=3}}};";

    [Theory]
    [InlineData("int sum=0;foreach(ref var item in source){item.Value+=10;sum+=item.Value;}return sum;", 36, "111213")]
    [InlineData("foreach(var item in source){break;}return 0;", 0, "123")]
    [InlineData("foreach(ref readonly var item in source){if(item.Value<3)continue;return item.Value;}return 0;", 3, "123")]
    public void Owning_receiver_transfer_and_reference_elements_use_normal_cleanup(string body, int expected, string output)
    {
        var compilation = FrontendTests.Compile(Source(OwnedExtension, OwnedSource + body, OwnedTypes));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(output, result.StandardOutput);
        Assert.Equal(5, result.AllocationCount);
        Assert.Equal(5, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("public static Cursor GetEnumerator(this ref Numbers source)=>new Cursor();", "foreach(var item in new Numbers()){}return 0;", "", "", "SHP3004")]
    [InlineData("public static Cursor GetEnumerator(this ref Numbers source)=>new Cursor();", "Numbers source=new();return Bad(in source);", "", "static int Bad(in Numbers source){foreach(var item in source){}return 0;}", "SHP3004")]
    [InlineData("public static Cursor GetEnumerator<T,U>(this T source)=>new Cursor();", "foreach(var item in new Numbers()){}return 0;", "", "", "SHP3017")]
    [InlineData("public static Cursor GetEnumerator<T>(this T source)where T:class=>new Cursor();", "foreach(var item in new Numbers()){}return 0;", "", "", "SHP3017")]
    [InlineData("public static Cursor GetEnumerator(this Numbers source,int required)=>new Cursor();", "foreach(var item in new Numbers()){}return 0;", "", "", "SHP3017")]
    [InlineData("public static int GetEnumerator(this Numbers source)=>0;", "foreach(var item in new Numbers()){}return 0;", "", "", "SHP3017")]
    [InlineData("private static Cursor GetEnumerator(this Numbers source)=>new Cursor();", "foreach(var item in new Numbers()){}return 0;", "", "", "SHP3017")]
    [InlineData("public static Cursor GetEnumerator(this Bad source)=>new Cursor();", "foreach(var item in new Bad()){}return 0;", "struct Bad{public int GetEnumerator()=>0;}", "", "SHP3017")]
    [InlineData(OwnedExtension, OwnedSource + "foreach(var item in source){}return source.Data.Length;", OwnedTypes, "", "OWN2001")]
    [InlineData(OwnedExtension, OwnedSource + "foreach(var item in source)item.Value++;return 0;", OwnedTypes, "", "SHP3006")]
    public void Invalid_shapes_permissions_and_moves_are_rejected(string extensions, string body, string types, string methods, string code)
    {
        Reject(Source(extensions, body, types, methods), code);
    }

    [Fact]
    public void Ambiguous_extensions_do_not_use_the_result_shape_to_choose()
    {
        var source = Source(Basic, "foreach(var item in new Numbers()){}return 0;") +
            "namespace Tools{static class Other{public static int GetEnumerator(this Numbers source)=>0;}}";
        Reject(source, "SHP3054");
    }

    [Fact]
    public void Unused_template_requires_an_applicable_extension()
    {
        Reject(Source("public static Cursor GetEnumerator(this Numbers source)=>new Cursor();", "return 0;", methods:
            "static int Bad<T>(T source){foreach(var item in source){}return 0;}"), "SHP3017");
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_extensions_keep_readonly_sources_and_reference_element_addresses(bool optimize)
    {
        var source = Source(OwnedExtension + "public static Cursor GetEnumerator(this in Numbers source)=>new Cursor{Count=source.Count};",
            OwnedSource + "int sum=0;foreach(ref var item in source){item.Value+=10;sum+=item.Value;}Numbers numbers=new(){Count=3};foreach(var item in numbers)sum+=item;Console.Write(sum);return 0;", OwnedTypes);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "extension-pattern.exe"), optimize: optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("11121342", result.StandardOutput);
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
