using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GenericMethodTests
{
    public static IEnumerable<object[]> Values()
    {
        yield return ["identity", "return Id(7);", "static T Id<T>(T value)=>value;", 7, 0];
        yield return ["explicit", "return Id<int>(7);", "static T Id<T>(T value)=>value;", 7, 0];
        yield return ["bool", "return Id(true)?7:0;", "static T Id<T>(T value)=>value;", 7, 0];
        yield return ["byte", "return Id((byte)7);", "static T Id<T>(T value)=>value;", 7, 0];
        yield return ["char", "return Id((char)65535)==(char)65535?7:0;", "static T Id<T>(T value)=>value;", 7, 0];
        yield return ["owned", "Leaf a=new(){Value=7};Leaf b=Id(a);return b.Value;", "static T Id<T>(T value)=>value;", 7, 1];
        yield return ["owned-struct", "Box a=new(){Item=new(){Value=7}};Box b=Id(a);return b.Item.Value;", "static T Id<T>(T value)=>value;", 7, 1];
        yield return ["array", "int[] a={7};int[] b=Id(a);return b[0];", "static T Id<T>(T value)=>value;", 7, 1];
        yield return ["list", "List<int> a=new();a.Add(7);List<int> b=Id(a);return b[0];", "static T Id<T>(T value)=>value;", 7, 1];
        yield return ["nested", "return Wrap(7);", "static T Id<T>(T value)=>value;static U Wrap<U>(U value)=>Id(value);", 7, 0];
        yield return ["nested-explicit", "return Wrap(7);", "static T Id<T>(T value)=>value;static U Wrap<U>(U value)=>Id<U>(value);", 7, 0];
        yield return ["recursive", "return Repeat(7,4);", "static T Repeat<T>(T value,int n){if(n==0)return value;return Repeat(value,n-1);}", 7, 0];
        yield return ["mutual", "return A(7,4);", "static T A<T>(T value,int n){if(n==0)return value;return B(value,n-1);}static U B<U>(U value,int n)=>A(value,n);", 7, 0];
        yield return ["multi", "Leaf a=new(){Value=3};return Second<Leaf,int>(a,7);", "static B Second<A,B>(A first,B second)=>second;", 7, 1];
        yield return ["ref-return", "Leaf a=new(){Value=3};ref Leaf b=ref Get(ref a);b.Value=7;return a.Value;", "static ref T Get<T>(ref T value)=>ref value;", 7, 1];
        yield return ["in-return", "Leaf a=new(){Value=7};ref readonly Leaf b=ref Get(in a);return b.Value;", "static ref readonly T Get<T>(in T value)=>ref value;", 7, 1];
        yield return ["ref-forward", "Leaf a=new(){Value=3};ref Leaf b=ref Forward(ref a);b.Value=7;return a.Value;", "static ref T Get<T>(ref T value)=>ref value;static ref U Forward<U>(ref U value)=>ref Get(ref value);", 7, 1];
        yield return ["swap-owned", "Leaf a=new(){Value=3};Leaf b=new(){Value=7};Swap(ref a,ref b);return a.Value;", "static void Swap<T>(ref T a,ref T b){T temporary=a;a=b;b=temporary;}", 7, 2];
        yield return ["out", "Leaf a=new(){Value=7};Leaf b;Assign(a,out b);return b.Value;", "static void Assign<T>(T value,out T output){output=value;}", 7, 1];
        yield return ["span", "int[] a={7};return First<int>(a);", "static T First<T>(ReadOnlySpan<T> values) where T:unmanaged=>values[0];", 7, 1];
        yield return ["span-infer", "int[] a={7};ReadOnlySpan<int> s=a;return First(s);", "static T First<T>(ReadOnlySpan<T> values) where T:unmanaged=>values[0];", 7, 1];
        yield return ["span-return", "int[] a={7};ReadOnlySpan<int> view=Tail<int>(a);return view[0];", "static ReadOnlySpan<T> Tail<T>(ReadOnlySpan<T> values)=>values.Slice(0);", 7, 1];
        yield return ["array-infer", "int[] a={3,4};return Count(a)+5;", "static int Count<T>(in T[] values)=>values.Length;", 7, 1];
        yield return ["variant", "Option<int> value=Option<int>.Some(7);return Id(value).Unwrap();", "static T Id<T>(T value)=>value;", 7, 0];
        yield return ["default-unmanaged", "return Zero<int>()+7;", "static T Zero<T>() where T:unmanaged=>default;", 7, 0];
        yield return ["copy-unmanaged", "return First(7,1);", "static T First<T>(T a,int n) where T:unmanaged{T b=a;return a;}", 7, 0];
        yield return ["struct", "Pair p=new(){Value=7};return Id(p).Value;", "static T Id<T>(T value) where T:struct=>value;", 7, 0];
        yield return ["class", "Leaf a=new(){Value=7};return Id(a).Value;", "static T Id<T>(T value) where T:class=>value;", 7, 1];
        yield return ["once-order", "int order=0;int result=Second(Once(ref order,1),Once(ref order,2));return order==12?result:0;", "static B Second<A,B>(A a,B b)=>b;static int Once(ref int order,int digit){order=order*10+digit;return 7;}", 7, 0];
        yield return ["generic-array-default", "return Make<int>(2).Length+5;", "static T[] Make<T>(int count) where T:unmanaged=>new T[count];", 7, 1];
        yield return ["nested-constraint", "return Outer(7);", "static T Outer<T>(T value) where T:unmanaged=>Inner(value);static U Inner<U>(U value) where U:struct=>value;", 7, 0];
        yield return ["choose-owned", "Leaf a=new(){Value=7};Leaf b=new(){Value=3};return Choose(a,b,true).Value;", "static T Choose<T>(T a,T b,bool first)=>first?a:b;", 7, 2];
        yield return ["ref-multiple-sources", "Leaf a=new(){Value=3};Leaf b=new(){Value=5};ref Leaf x=ref Pick(ref a,ref b,false);x.Value=7;return b.Value;", "static ref T Pick<T>(ref T a,ref T b,bool first)=>ref(first?ref a:ref b);", 7, 2];
    }

    private static string Source(string body,string methods)=>"""
        using System;
        using System.Collections.Generic;
        using Sharpest;
        public class Leaf { public int Value; }
        public struct Box { public Leaf Item; }
        public struct Pair { public int Value; }
        public static class Program { public static int Main(){
        """+body+"}"+methods+"}";

    [Theory] [MemberData(nameof(Values))]
    public void Values_and_resources(string name,string body,string methods,int expected,int allocations)
    {
        _=name;var c=FrontendTests.Compile(Source(body,methods));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }

    public static IEnumerable<object[]> NativeValues()=>Values().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    [WindowsTheory] [MemberData(nameof(NativeValues))]
    public async Task Native_values(string name,string body,string methods,int expected,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(Source(body,methods));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("static T Bad<T>(T x){T y=x;return x;}","OWN2001")]
    [InlineData("static T Bad<T>(T x) where T:struct{T y=x;return x;}","OWN2001")]
    [InlineData("static T Bad<T>(in T x)=>x;","OWN2006")]
    [InlineData("static T Bad<T>(T x)=>x+1;","SHP1004")]
    [InlineData("static int Bad<T>(T x)=>x.Value;","SHP3003")]
    [InlineData("static T Bad<T>()=>default;","SHP3005")]
    [InlineData("static T Bad<T>(){T value;return value;}","SHP2001")]
    [InlineData("static ref T Bad<T>(T value)=>ref value;","SHP3010")]
    [InlineData("static void Bad<T>(out T value){}","SHP2001")]
    [InlineData("static T Bad<T>(T value) where T:unmanaged=>Other(value);static U Other<U>(U value) where U:class=>value;","SHP3038")]
    [InlineData("static T Bad<T>(T value)=>Other(value);static U Other<U>(U value) where U:unmanaged=>value;","SHP3038")]
    [InlineData("static T Bad<T>(T value) where T:new()=>value;","SHP3038")]
    [InlineData("static T Bad<T>(T value) where T:IDisposable=>value;","SHP3038")]
    [InlineData("static T Bad<T,T>(T value)=>value;","SHP1003")]
    [InlineData("static T Bad<T>(T value)=>7;","SHP1004")]
    [InlineData("static T Bad<T>(T value) where U:struct=>value;","SHP3038")]
    public void Unused_templates_are_checked_before_instantiation(string methods,string code)
    {
        var c=FrontendTests.Compile(Source("return 0;",methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Theory]
    [InlineData("return Id<int,bool>(7);","static T Id<T>(T x)=>x;","SHP3038")]
    [InlineData("return Id<int>(7);","static int Id(int x)=>x;","SHP0002")]
    [InlineData("return Id(7,true);","static T Id<T>(T x,T y)=>x;","SHP3038")]
    [InlineData("return Id(7);","static T Id<T>(T x) where T:class=>x;","SHP3038")]
    [InlineData("Leaf a=new();return Id(a).Value;","static T Id<T>(T x) where T:struct=>x;","SHP3038")]
    [InlineData("Box a=new(){Item=new()};return Id(a).Item.Value;","static T Id<T>(T x) where T:unmanaged=>x;","SHP3038")]
    [InlineData("int[] a={7};ReadOnlySpan<int> s=a;Id(s);return 0;","static T Id<T>(T x)=>x;","SHP3038")]
    [InlineData("Leaf a=new(){Value=7};Leaf b=Id(a);return a.Value+b.Value;","static T Id<T>(T x)=>x;","OWN2001")]
    [InlineData("Leaf a=new(){Value=7};return Read(in a).Value;","static T Read<T>(in T x)=>x;","OWN2006")]
    [InlineData("Leaf a=new(){Value=7};ref Leaf b=ref Get(ref a);Leaf c=a;return b.Value+c.Value;","static ref T Get<T>(ref T value)=>ref value;","OWN2002")]
    [InlineData("int Id=3;return Id<int>(7);","static T Id<T>(T value)=>value;","SHP1002")]
    [InlineData("int a=3;Swap(ref a,ref a);return a;","static void Swap<T>(ref T a,ref T b){T t=a;a=b;b=t;}","OWN2002")]
    [InlineData("int[] a={7};ref readonly int value=ref First<int>(a);a=new int[]{3};return value;","static ref readonly T First<T>(ReadOnlySpan<T> values)=>ref values[0];","SHP3010")]
    public void Invalid_calls_are_rejected(string body,string methods,string code)
    {
        var c=FrontendTests.Compile(Source(body,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Concrete_instantiations_are_deduplicated_and_templates_are_not_emitted()
    {
        var c=FrontendTests.Compile(Source("return Id<int>(Id(3))+Other();","static T Id<T>(T x)=>x;static int Other()=>Id(4);"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(7,c.Interpret());
        var instance=Assert.Single(c.Hir!.Functions,f=>f.Symbol.Name.StartsWith("Id"));
        Assert.Equal("Id<int>",instance.Symbol.Name);Assert.Equal(TypeSymbol.Int,Assert.Single(instance.Symbol.TypeArguments));
        Assert.Contains("; Program.Id<int>",c.EmitLlvm());
    }

    public static IEnumerable<object[]> CSharpValues()=>Values().Where(c=>(string)c[0]!="variant");
    [Theory] [MemberData(nameof(CSharpValues))]
    public void Shared_syntax_matches_csharp(string name,string body,string methods,int expected,int allocations)
    {
        _=name;_=allocations;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(Source(body,methods).Replace("using Sharpest;","")));
    }

    [Fact]
    public void Generic_calls_across_files_and_namespaces_share_a_concrete_instance()
    {
        var c=Compilation.Create(new SourceFile("main.sp","""
            using Helpers;
            static class Program { static int Main()=>Tools.Id(3)+Other();static int Other()=>Helpers.Tools.Id<int>(4); }
            """),new SourceFile("tools.sp","namespace Helpers;public static class Tools{public static T Id<T>(T value)=>value;}"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(7,c.Interpret());
        Assert.Single(c.Hir!.Functions,f=>f.Symbol.TypeArguments.Count!=0);
    }

    [Fact]
    public void Private_generic_definition_preserves_access_checks()
    {
        var c=FrontendTests.Compile("static class Tools{static T Id<T>(T x)=>x;}static class Program{static int Main()=>Tools.Id(7);}");
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP1006");
    }

    [Fact]
    public void Expanding_polymorphic_recursion_is_bounded()
    {
        var c=FrontendTests.Compile(Source("return Expand(7);","static int Expand<T>(T value)=>Expand(new T[]{value});"));
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP3039");
    }

    [Fact]
    public void Multiple_specializations_do_not_reuse_the_wrong_body_or_layout()
    {
        var c=FrontendTests.Compile(Source("Leaf a=new(){Value=7};Leaf b=Id(a);return Id(true)&&Id((byte)7)==7&&Id((char)65535)==(char)65535?Id(b).Value:0;","static T Id<T>(T value)=>value;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(7,c.Interpret());
        Assert.Equal(4,c.Hir!.Functions.Count(f=>f.Symbol.Name.StartsWith("Id<")));
        Assert.DoesNotContain(c.Lir!.LayoutTypes,type=>type is TypeParameterSymbol);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Per_instance_metrics_measure_the_actual_object_without_changing_output(bool optimize)
    {
        const string source="""
            using System.Runtime.CompilerServices;
            public static class Program {
                [MethodImpl(MethodImplOptions.NoInlining)] static T Id<T>(T first,T second,bool choose)=>choose?first:second;
                public static int Read(int value,int other)=>Id(value,other,value>other);
                static int Main()=>Read(7,3);
            }
            """;
        var timings=new BuildTimings();var c=Compilation.CreateWithTimings(timings,new SourceFile("metrics.sp",source));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var plain=FrontendTests.Compile(source);
        Assert.Equal(plain.EmitLlvm(),c.EmitLlvm());
        var metric=Assert.Single(timings.GenericInstantiations);Assert.Equal("Program.Id",metric.Definition);
        Assert.Equal("Program.Id<int>",metric.Instance);Assert.Equal(["int"],metric.TypeArguments);
        Assert.True(metric.BindingMilliseconds>=0);Assert.True(metric.LlvmIrBytes>0);Assert.Null(metric.ObjectCodeExtentBytes);
        var symbol=Assert.Single(c.Hir!.Functions,f=>f.Symbol.Name=="Id<int>").Symbol;
        var ir=c.EmitLlvm();var header=ir.IndexOf("define internal i32 @s"+symbol.Id+"(",StringComparison.Ordinal);
        var end=ir.IndexOf("\n}",header,StringComparison.Ordinal)+2;
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(ir[header..end]),metric.LlvmIrBytes);
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"measured","module.dll"),[new("read","Program.Read")],optimize);
        await NativeBuild.BuildLibraryAsync(plain,Path.Combine(directory.Path,"plain","module.dll"),[new("read","Program.Read")],optimize);
        Assert.Equal(File.ReadAllBytes(Path.Combine(directory.Path,"plain","module.dll")),File.ReadAllBytes(build.LibraryPath));
        Assert.True(Assert.Single(timings.GenericInstantiations).ObjectCodeExtentBytes>0);
    }

    [Theory]
    [InlineData("int[] a={7};return First(a);","static T First<T>(ReadOnlySpan<T> values) where T:unmanaged=>values[0];","SHP3038")]
    [InlineData("return Id(7);","static T Id<T>(T value) where T:struct{T other=value;return value;}","OWN2001")]
    [InlineData("return First(7);","static int First<T>(T value){T[] values=new T[2];return values.Length;}","SHP3012")]
    [InlineData("return Read(7);","static int Read<T>(T value)=>value.Value;","SHP3003")]
    public void A_concrete_scalar_does_not_grant_unproven_template_capabilities(string body,string methods,string code)
    {
        var c=FrontendTests.Compile(Source(body,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Leaf a=new(){Value=7};Leaf b=Id(a);return b.Value;","static T Id<T>(T value)=>value;"),["a1:4","d1"]);
        yield return (Source("Leaf a=new(){Value=3};Leaf b=new(){Value=7};Swap(ref a,ref b);return a.Value;","static void Swap<T>(ref T a,ref T b){T t=a;a=b;b=t;}"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("Leaf a=new(){Value=3};Leaf b=new(){Value=7};Leaf old=Replace(ref a,b);return a.Value;","static T Replace<T>(ref T target,T value){T old=target;target=value;return old;}"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("int[] a={3,5,7};return Count(in a);","static int Count<T>(in T[] values)=>values.Length;"),["a1:12","d1"]);
    }

    [Fact]
    public void Unused_generic_definition_is_validated_and_reports_zero_instances()
    {
        var timings=new BuildTimings();
        var c=Compilation.CreateLibraryWithTimings(timings,new SourceFile("unused.sp","static class Library{public static T Id<T>(T value)=>value;}"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Empty(c.Hir!.Functions);
        Assert.Empty(timings.GenericInstantiations);Assert.Equal(0,Assert.Single(timings.GenericDefinitions).InstanceCount);
    }

    [Fact]
    public async Task Cli_reports_generic_definitions_and_only_requested_instances()
    {
        using var directory=new TestDirectory();var source=Path.Combine(directory.Path,"generic.sp");var report=Path.Combine(directory.Path,"report.json");
        await File.WriteAllTextAsync(source,Source("return Id(3)+Id<int>(4);","static T Id<T>(T value)=>value;static T Unused<T>(T value)=>value;"));
        var result=await ProcessRunner.RunAsync("dotnet",[Path.Combine(AppContext.BaseDirectory,"sharpest.dll"),"check",source,"--timings",report]);
        Assert.Equal(0,result.ExitCode);using var json=System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(report));
        var instances=json.RootElement.GetProperty("GenericInstantiations");Assert.Equal(1,instances.GetArrayLength());
        Assert.Equal("Program.Id<int>",instances[0].GetProperty("Instance").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null,instances[0].GetProperty("ObjectCodeExtentBytes").ValueKind);
        var definitions=json.RootElement.GetProperty("GenericDefinitions");Assert.Equal(2,definitions.GetArrayLength());
        Assert.Equal(1,definitions[0].GetProperty("InstanceCount").GetInt32());Assert.Equal(0,definitions[1].GetProperty("InstanceCount").GetInt32());
    }

    [Theory]
    [InlineData("class T{public static int Read()=>7;}static class Program{static int Main()=>Bad(7);static int Bad<T>(T value)=>T.Read();}")]
    [InlineData("class @unmanaged{}static class Program{static int Main()=>0;static T Bad<T>(T value) where T:@unmanaged=>value;}")]
    public void Ordinary_type_names_and_escaped_constraints_do_not_grant_template_capabilities(string source)
    {
        var c=FrontendTests.Compile(source);Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP3038");
    }

    [Fact]
    public void Type_parameter_shadows_a_static_property_owner()
    {
        var c=FrontendTests.Compile("class T{public static int Value=>7;}static class Program{static int Main()=>Bad(7);static int Bad<T>(T value)=>T.Value;}");
        Assert.False(c.Success);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Template_validation_does_not_generate_concrete_callees_of_unused_templates(bool used)
    {
        var source=Source(used?"return Id(7);":"return 0;","static T Unused<T>(T value){int ignored=Id(3);return value;}static T Id<T>(T value)=>value;");
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(used?7:0,c.Interpret());
        Assert.Equal(used?1:0,c.Hir!.Functions.Count(f=>f.Symbol.TypeArguments.Count!=0));
    }

    [Fact]
    public void Csharp12_inference_does_not_cross_writable_to_readonly_view_conversion()
    {
        var c=FrontendTests.Compile(Source("int[] a={7};Span<int> s=a;return First(s);","static T First<T>(ReadOnlySpan<T> s) where T:unmanaged=>s[0];"));
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP3038");
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Existing_element_reference_return_boundary_is_preserved(bool generic)
    {
        var method=generic?"static ref readonly T First<T>(ReadOnlySpan<T> values)=>ref values[0];":"static ref readonly int First(ReadOnlySpan<int> values)=>ref values[0];";
        var c=FrontendTests.Compile(Source("return 0;",method));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code=="SHP3010");Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }
}
