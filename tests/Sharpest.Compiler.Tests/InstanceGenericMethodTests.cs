using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InstanceGenericMethodTests
{
    internal static string Source(string body,string types="",string helpers="") => """
        using System;
        using Sharpest.CompilerServices;
        public class Leaf { public int Value; }
        public struct Ops {
            public int Bias;
            public T Id<T>(T value)=>value;
            public T Forward<T>(T value)=>Id<T>(value);
            public T ExplicitThis<T>(T value)=>this.Id<T>(value);
            public T Inferred<T>(T value)=>Id(value);
            public T Repeat<T>(T value,int n) {if(n==0)return value;return Repeat(value,n-1);}
            public T After<T>(T value) {Bias++;return value;}
            public void Put<T>(T value,out T output){output=value;}
            public void Swap<T>(ref T a,ref T b){T saved=a;a=b;b=saved;}
            public readonly ref T Ref<T>(ref T value)=>ref value;
            public readonly ref readonly T Peek<T>(in T value)=>ref value;
            public readonly ref T Pick<T>(ref T a,ref T b,bool first)=>ref(first?ref a:ref b);
            public readonly T First<T>(ReadOnlySpan<T> values) where T:unmanaged=>values[0];
            public readonly int Count<T>(in T[] values)=>values.Length;
            public readonly int NoArgs<T>()=>Bias;
        }
        public class Owner<T> {
            public T Item;
            [ReadOnlyReceiver] public U Move<U>(U value)=>value;
            [ReadOnlyReceiver] public ref readonly T Read<U>(U ignored)=>ref Item;
        }
        public struct Counter<T> where T:unmanaged {
            public T Value;
            public readonly T Read<U>(U ignored)=>Value;
            public readonly U Echo<U>(U value)=>value;
        }
        """+types+"static class Program{static int Next(ref int n){n=n*10+1;return 0;}static int Arg(ref int n){n=n*10+2;return 7;}static Ops Make()=>new(){Bias=7};public static int Main(){"+body+"}"+helpers+"}";

    public static IEnumerable<object[]> Values()
    {
        yield return Case("inference","Ops o=new();return o.Id(7);");
        yield return Case("explicit","Ops o=new();return o.Id<int>(7);");
        yield return Case("bool-char-byte","Ops o=new();return o.Id(true)&&o.Id((char)65535)==(char)65535?o.Id((byte)7):0;");
        yield return Case("implicit-explicit-this","Ops o=new();return o.Forward(7);");
        yield return Case("implicit-inferred-this","Ops o=new();return o.Inferred(7);");
        yield return Case("explicit-this","Ops o=new();return o.ExplicitThis(7);");
        yield return Case("recursion","Ops o=new();return o.Repeat(7,4);");
        yield return Case("owned","Ops o=new();Leaf a=new(){Value=7};Leaf b=o.Id(a);return b.Value;",1);
        yield return Case("out-owned","Ops o=new();Leaf a=new(){Value=7};Leaf b;o.Put(a,out b);return b.Value;",1);
        yield return Case("swap-owned","Ops o=new();Leaf a=new(){Value=3},b=new(){Value=7};o.Swap(ref a,ref b);return a.Value;",2);
        yield return Case("ref-return","Ops o=new();int a=3;ref int r=ref o.Ref(ref a);r=7;return a;");
        yield return Case("in-return","Ops o=new();Leaf a=new(){Value=7};ref readonly Leaf r=ref o.Peek(in a);return r.Value;",1);
        yield return Case("multi-source","Ops o=new();int a=3,b=5;ref int r=ref o.Pick(ref a,ref b,false);r=7;return b;");
        yield return Case("first-explicit-view","Ops o=new();int[] a={7};return o.First<int>(a);",1);
        yield return Case("first-inferred-view","Ops o=new();int[] a={7};ReadOnlySpan<int> s=a;return o.First(s);",1);
        yield return Case("array-inference","Ops o=new();int[] a={3,4};return o.Count(a)+5;",1);
        yield return Case("no-arguments","Ops o=new(){Bias=7};return o.NoArgs<int>();");
        yield return Case("temporary-readonly","return Make().NoArgs<int>();");
        yield return Case("receiver-once-order","Ops[] a={new(){Bias=3}};int n=0;int x=a[Next(ref n)].After(Arg(ref n));return n==12&&x==7&&a[0].Bias==4?7:0;",1);
        yield return Case("generic-owner","Counter<int> a=new(){Value=7};return a.Read(true);");
        yield return Case("distinct-owners","Counter<int> a=new(){Value=7};Counter<bool> b=new(){Value=true};return b.Read((byte)0)?a.Read((byte)0):0;");
        yield return Case("owned-generic-class","Owner<Leaf> o=new(){Item=new(){Value=3}};Leaf a=new(){Value=7};Leaf b=o.Move(a);return b.Value;",3);
        yield return Case("receiver-borrow","Owner<Leaf> o=new(){Item=new(){Value=7}};ref readonly Leaf r=ref o.Read(0);return r.Value;",2);
        yield return Case("ref-struct","int[] a={7};Reader r=new(a);return r.Echo(7);",1,
            "public readonly ref struct Reader{private readonly ReadOnlySpan<int> data;public Reader(ReadOnlySpan<int> value){data=value;}public T Echo<T>(T value)=>value;}");
        yield return Case("interface-dispatch","Runner r=new(){Bias=2};Mapper m=new();return r.Map<Mapper,int>(m,5);",0,
            "public interface IMap<T>{[ReadOnlyReceiver] T Apply(int value);}public readonly struct Mapper:IMap<int>{public int Apply(int value)=>value;}public struct Runner{public int Bias;public readonly V Map<M,V>(M mapper,int value) where M:IMap<V> =>mapper.Apply(value+Bias);}");
        yield return Case("shadowed-type-parameter","Shadow<int> s=new(){Value=3};Leaf x=s.Echo(new Leaf(){Value=7});return s.Value==3?x.Value:0;",1,
            "public struct Shadow<T> where T:unmanaged{public T Value;public T Echo<T>(T value)=>value;}");
    }

    private static object[] Case(string name,string body,int allocations=0,string types="") => [name,Source(body,types),allocations];

    [Theory] [MemberData(nameof(Values))]
    public void Reference_and_csharp_preserve_values_and_resources(string name,string source,int allocations)
    {
        _=name;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source,InstanceMethodTests.AttributeSupport));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_values_match(string name,string source,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Ops o=new();Leaf a=new();Leaf b=o.Id(a);return a.Value;","","OWN2001")]
    [InlineData("Ops o=new();int a=3;o.Swap(ref a,ref a);return a;","","OWN2002")]
    [InlineData("Owner<Leaf> o=new(){Item=new()};ref readonly Leaf r=ref o.Read(0);o=new(){Item=new()};return r.Value;","","OWN2002")]
    [InlineData("Ops o=new();return Bad(in o);","static int Bad(in Ops o)=>o.Id(7);","SHP3006")]
    [InlineData("return Ops.Id<int>(7);","","SHP1004")]
    [InlineData("return Make().Id(7);","","SHP3004")]
    [InlineData("Ops o=new();return o.NoArgs();","","SHP3038")]
    [InlineData("Ops o=new();return o.Id<int,bool>(7);","","SHP3038")]
    [InlineData("Ops o=new();int[] a={7};Span<int> s=a;return o.First(s);","","SHP3038")]
    public void Invalid_calls_preserve_existing_boundaries(string body,string helpers,string code)
    {
        var c=FrontendTests.Compile(Source(body,helpers:helpers));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Theory]
    [InlineData("public T Bad<T>(T value){T copy=value;return value;}","OWN2001")]
    [InlineData("public T Bad<T>(in T value)=>value;","OWN2006")]
    [InlineData("public ref T Bad<T>(T value)=>ref value;","SHP3010")]
    [InlineData("public void Bad<T>(out T value){}","SHP2001")]
    [InlineData("public T Bad<T>()=>default;","SHP3005")]
    [InlineData("public T Bad<T>(T value)=>value+1;","SHP1004")]
    [InlineData("public readonly T Bad<T>(T value){Bias++;return value;}","SHP3006")]
    public void Unused_instance_templates_are_checked(string method,string code)
    {
        var c=FrontendTests.Compile("public struct Ops{public int Bias;"+method+"}static class Program{static int Main()=>0;}");
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Receiver_identity_and_owner_layout_are_preserved_while_instances_are_shared()
    {
        var c=FrontendTests.Compile(Source("Counter<int> a=new(){Value=3},b=new(){Value=4};Counter<bool> flag=new(){Value=true};return flag.Read(0)?a.Read(0)+b.Read<int>(0):0;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(7,c.Interpret());
        var instances=c.Hir!.Functions.Where(f=>f.Symbol.Name=="Read<int>").Select(f=>f.Symbol).ToArray();
        Assert.Equal(2,instances.Length);Assert.Equal(2,instances.Select(f=>f.Container).Distinct().Count());
        Assert.All(instances,f=>Assert.Same(f.Parameters[0],f.Receiver));
        Assert.All(instances,f=>Assert.Equal(ParameterMode.In,f.Receiver!.Mode));
        Assert.DoesNotContain(c.Hir.Functions,f=>f.Symbol.Name=="Read");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Instance_metrics_observe_noinline_code_and_do_not_change_library_bytes(bool optimize)
    {
        const string source="""
            using System.Runtime.CompilerServices;
            public struct Picker {
                public int Bias;
                [MethodImpl(MethodImplOptions.NoInlining)]
                public readonly T Choose<T>(T first,T second,bool takeFirst)=>takeFirst?first:second;
            }
            public static class Api {
                public static int Read(int a,int b){Picker p=new();return p.Choose(a,b,a>b);}
            }
            """;
        var timings=new BuildTimings();
        var c=Compilation.CreateLibraryWithTimings(timings,new SourceFile("metrics.sp",source));
        var plain=Compilation.CreateLibrary(new SourceFile("metrics.sp",source));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.True(plain.Success,string.Join("\n",plain.Diagnostics));
        Assert.Equal(plain.EmitLibraryLlvm([new("read","Api.Read")]),c.EmitLibraryLlvm([new("read","Api.Read")]));
        var instance=Assert.Single(c.Hir!.Functions,f=>f.Symbol.Name=="Choose<int>").Symbol;
        Assert.True(instance.NoInlining);Assert.Same(instance.Parameters[0],instance.Receiver);
        var metric=Assert.Single(timings.GenericInstantiations);
        Assert.Equal("Picker.Choose",metric.Definition);Assert.Equal("Picker.Choose<int>",metric.Instance);
        Assert.Equal(["int"],metric.TypeArguments);Assert.True(metric.LlvmIrBytes>0);Assert.Null(metric.ObjectCodeExtentBytes);
        using var directory=new TestDirectory();
        var measured=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"measured","module.dll"),[new("read","Api.Read")],optimize);
        var baseline=await NativeBuild.BuildLibraryAsync(plain,Path.Combine(directory.Path,"plain","module.dll"),[new("read","Api.Read")],optimize);
        Assert.Equal(File.ReadAllBytes(baseline.LibraryPath),File.ReadAllBytes(measured.LibraryPath));
        Assert.True(Assert.Single(timings.GenericInstantiations).ObjectCodeExtentBytes>0);
    }

    [Theory]
    [InlineData("public struct Ops{private T Id<T>(T value)=>value;}static class Program{static int Main(){Ops o=new();return o.Id(7);}}","SHP1006")]
    [InlineData("public struct Ops{public readonly int Expand<T>(T value)=>Expand(new T[]{value});}static class Program{static int Main(){Ops o=new();return o.Expand(7);}}","SHP3039")]
    [InlineData("public struct Ops{public int Id<T>(T value){return 7;}public readonly int Forward<T>(T value)=>Id(value);}static class Program{static int Main()=>0;}","SHP3006")]
    public void Instance_templates_keep_access_recursion_and_receiver_checks(string source,string code)
    {
        var c=FrontendTests.Compile(source);Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code==code);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Ops o=new();Leaf a=new(){Value=7};Leaf b=o.Id(a);return b.Value;"),["a1:4","d1"]);
        yield return (Source("Ops o=new();Leaf a=new(){Value=3},b=new(){Value=7};o.Swap(ref a,ref b);return a.Value;"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("Owner<Leaf> o=new(){Item=new(){Value=7}};ref readonly Leaf r=ref o.Read(0);return r.Value;"),["a1:8","a2:4","d2","d1"]);
    }
}
