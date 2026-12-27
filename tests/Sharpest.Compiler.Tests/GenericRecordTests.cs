using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GenericRecordTests
{
    internal static string Source(string body,string types="",string helpers="") => """
        using System;
        using System.Collections.Generic;
        using Sharpest;
        public class Leaf { public int Value; }
        readonly record struct Box<T>(T Value) {
            public int Tag=>7;
            public U Echo<U>(U value)=>value;
        }
        readonly record struct Pair<T>(T First,T Second) where T:unmanaged {
            public Pair<T> Swap()=>new(Second,First);
            public Pair<T> Replace(T value)=>this with {First=value};
        }
        readonly record struct Defaulted<T>(T Value=default,int Tag=7) where T:unmanaged;
        """+types+"static class Program{public static int Main(){"+body+"}"+helpers+"}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["scalar","Box<int> a=new(7);return a.Value;",0];
        yield return ["byte-char","Box<byte> a=new(7);Box<char> b=new((char)7);return a.Value==b.Value?7:0;",0];
        yield return ["bool","Box<bool> a=new(true);return a.Value?7:0;",0];
        yield return ["nested","Box<Box<int>> a=new(new(7));return a.Value.Value;",0];
        yield return ["equality","Box<int> a=new(7),b=new(7),c=new(3);return a==b&&a.Equals(b)&&a!=c&&a.GetHashCode()==b.GetHashCode()?7:0;",0];
        yield return ["nested-equality","Box<Pair<int>> a=new(new(7,3)),b=new(new(7,3));return a==b&&a.GetHashCode()==b.GetHashCode()?7:0;",0];
        yield return ["deconstruct","Box<int> a=new(7);int value;a.Deconstruct(out value);return value;",0];
        yield return ["open-deconstruct","Pair<int> a=new(7,3);return First(a);",0];
        yield return ["with","Pair<int> a=new(3,4);Pair<int> b=a with {First=7};return b.First==7&&a.First==3?7:0;",0];
        yield return ["open-with-helper","Pair<int> a=new(3,4);return a.Replace(7).Swap().Second;",0];
        yield return ["initializer","Box<int> a=new(){Value=7};return a.Value;",0];
        yield return ["default","Box<int> a=default;return a.Value+7;",0];
        yield return ["optional","Defaulted<int> a=new(3);Defaulted<char> b=new(Tag:7);return a.Tag==7&&b.Value==0?b.Tag:0;",0];
        yield return ["member-generic","Box<bool> a=new(true);return a.Echo(7);",0];
        yield return ["getter","Box<int> a=new(3);return a.Tag;",0];
        yield return ["inferred-method","Box<int> a=new(7);return Read(a);",0];
        yield return ["late-concrete-with","return Change(7).Value;",0];
        yield return ["late-owned","Box<Leaf> a=Make(new Leaf{Value=7});return a.Value.Value;",1];
        yield return ["move","Box<Leaf> a=new(new Leaf{Value=7});Box<Leaf> b=a;return b.Value.Value;",1];
        yield return ["array","Box<Leaf>[] a={new(new Leaf{Value=7})};return a[0].Value.Value;",2];
        yield return ["list","List<Box<Leaf>> a=new(1);a.Add(new(new Leaf{Value=7}));return a[0].Value.Value;",2];
        yield return ["text-equality","Box<string> a=new($\"{7}\"),b=new($\"{7}\");return a==b&&a.GetHashCode()==b.GetHashCode()?7:0;",2];
        yield return ["readonly-buffer","Box<int[]> a=new(new int[]{7});ReadOnlySpan<int> b=a.Value;return b[0];",1];
        yield return ["out-owned","Box<Leaf> a;Assign(out a);return a.Value.Value;",1];
        yield return ["named-order","int order=0;Pair<int> a=new(Second:Mark(ref order,1),First:Mark(ref order,2));return order==12&&a.First==2&&a.Second==1?7:0;",0];
        yield return ["zero-size","Empty<int> a=new();Box<Empty<int>> b=new(a);return b==b?7:0;",0];
    }

    private static string Program(string body)=>Source(body,"readonly record struct Empty<T>;", """
        static T Read<T>(Box<T> value) where T:unmanaged=>value.Value;
        static Box<T> Make<T>(T value)=>new(value);
        static Box<T> Change<T>(T value) where T:unmanaged {Box<T> a=new(value);return a with {Value=Keep(value)};}
        static T Keep<T>(T value)=>value;
        static T First<T>(Pair<T> value) where T:unmanaged {T a,b;value.Deconstruct(out a,out b);return a;}
        static int Mark(ref int order,int n){order=order*10+n;return n;}
        static void Assign(out Box<Leaf> value){value=new(new Leaf{Value=7});}
        """);

    [Theory] [MemberData(nameof(Values))]
    public void Values_match_csharp(string name,string body,int allocations)
    {
        _=name;_=allocations;Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(Program(body).Replace("using Sharpest;","")));
    }

    [Theory] [MemberData(nameof(Values))]
    public void Reference_values_and_resources(string name,string body,int allocations)
    {
        _=name;var c=FrontendTests.Compile(Program(body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }

    public static IEnumerable<object[]> NativeValues()=>Values().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    [WindowsTheory] [MemberData(nameof(NativeValues))]
    public async Task Native_values(string name,string body,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(Program(body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Box<Leaf> a=new(new Leaf{Value=7});Box<Leaf> b=a;return a.Value.Value;","OWN2001")]
    [InlineData("Box<Leaf> a=new(new Leaf{Value=7});Leaf b=a.Value;return b.Value;","OWN2003")]
    [InlineData("Box<Leaf> a=new(new Leaf{Value=7});a.Value.Value=3;return 0;","SHP3006")]
    [InlineData("Box<int> a=new(7);a.Value=3;return 0;","SHP3004")]
    [InlineData("Box<int> a=new(7);ref readonly int b=ref a.Value;return b;","SHP3008")]
    [InlineData("Box<Leaf> a=new(new Leaf{Value=7});var b=a with {};return 0;","SHP3028")]
    [InlineData("Box<Leaf> a=new(new Leaf{Value=7});return a==a?7:0;","SHP3031")]
    [InlineData("Box<int[]> a=new(new int[]{7});Span<int> b=a.Value;return b[0];","SHP3006")]
    [InlineData("Box<int[]> a=new(new int[]{7});ReadOnlySpan<int> b=a.Value;a=new(new int[]{3});return b[0];","OWN2002")]
    [InlineData("Box<Leaf> a=default;return 0;","SHP3005")]
    [InlineData("Box<ReadOnlySpan<int>> a;return 0;","SHP3038")]
    public void Invalid_operations_are_rejected(string body,string code)
    {
        var c=FrontendTests.Compile(Source(body));Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Theory]
    [InlineData("readonly record struct R<T>(T Value){public T Read()=>Value;}","OWN2006")]
    [InlineData("readonly record struct R<T>(T Value){public static T Twice(T value){T other=value;return value;}}","OWN2001")]
    [InlineData("readonly record struct R<T>(T Value){public static T Unset(){T value;return value;}}","SHP2001")]
    [InlineData("readonly record struct R<T>(T Value=default);","SHP3005")]
    [InlineData("readonly record struct R<T>(T Value){public static bool Same(R<T> a,R<T> b)=>a==b;}","SHP3031")]
    [InlineData("readonly record struct R<T>(T Value) where T:unmanaged{public static bool Same(R<T> a,R<T> b)=>a==b;}","SHP3031")]
    [InlineData("readonly record struct R<T>(T Value) where T:unmanaged{public int Hash()=>GetHashCode();}","SHP1002")]
    [InlineData("readonly record struct R<T>(T Value){public static int Number(T value)=>value+1;}","SHP1004")]
    [InlineData("readonly record struct R<T>(R<T> Value);","SHP3002")]
    [InlineData("readonly record struct R<T>(T Value){enum Flag{One}}","SHP0002")]
    [InlineData("record R<T>(T Value);","SHP3028")]
    public void Unused_templates_are_checked(string types,string code)
    {
        var c=FrontendTests.Compile(Source("return 0;",types));Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Constructed_identity_and_layout_use_actual_fields()
    {
        var c=FrontendTests.Compile(Source("Box<int> a=new(7),b=a;Box<bool> d=new(true);return d.Value?b.Value:0;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var boxes=c.Hir!.Types.Where(t=>t.Name=="Box").ToArray();Assert.Equal(2,boxes.Length);
        var integer=Assert.Single(boxes,t=>t.TypeArguments[0]==TypeSymbol.Int);var boolean=Assert.Single(boxes,t=>t.TypeArguments[0]==TypeSymbol.Bool);
        Assert.True(integer.IsReadOnlyRecord&&integer.IsCopy);Assert.True(boolean.IsReadOnlyRecord&&boolean.IsCopy);
        Assert.Equal(4,TargetLayout.Get(integer).Size);Assert.Equal(1,TargetLayout.Get(boolean).Size);
        Assert.All(boxes,t=>Assert.All(t.Fields,f=>{Assert.Same(t,f.DeclaringType);Assert.True(f.IsInitOnlyProperty);}));
        Assert.Equal(2,c.Hir.Functions.Count(f=>f.Symbol.Name=="<Equals>"&&f.Symbol.Container.StartsWith("Box<",StringComparison.Ordinal)));
    }

    [Fact]
    public void Namespaces_and_generic_interface_getters_are_preserved()
    {
        var c=Compilation.Create(new SourceFile("records.sp","using Sharpest.CompilerServices;namespace Library{public readonly record struct R<T>(T Value):IValue<T> where T:unmanaged;public interface IValue<T> where T:unmanaged{[ReadOnlyReceiver] T Value{get;}}}"),
            new SourceFile("main.sp","using Library;static class Program{static T Read<T,U>(in U value) where T:unmanaged where U:IValue<T> =>value.Value;static int Main(){R<int> value=new(7);return Read<int,R<int>>(value);}}"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(7,c.Interpret());
    }

    [Fact]
    public void Unused_open_records_do_not_enter_native_layouts_or_functions()
    {
        var c=FrontendTests.Compile("readonly record struct R<T>(T Value);static class Program{static int Main()=>7;}");
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Single(c.Hir!.Functions);
        Assert.DoesNotContain(c.Lir!.LayoutTypes,t=>t is NamedTypeSymbol{TypeArguments.Count:>0});
    }

    [Theory]
    [InlineData("where T:class","int")]
    [InlineData("where T:struct","Leaf")]
    [InlineData("where T:unmanaged","Leaf")]
    public void Record_constraints_are_enforced(string constraint,string argument)
    {
        var c=FrontendTests.Compile(Source($"R<{argument}> value;return 0;",$"readonly record struct R<T>(T Value) {constraint};"));
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP3038");
    }

    [Fact]
    public void Late_helpers_for_nongeneric_records_are_also_emitted()
    {
        var c=FrontendTests.Compile("readonly record struct R(int Value);static class Program{static R Change<T>(T ignored){R a=new(3);return a with{Value=7};}static int Main()=>Change(true).Value;}");
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(7,c.Interpret());
        Assert.Contains(c.Hir!.Functions,f=>f.Symbol.Name.StartsWith("<with",StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("readonly record struct R<T>(T Value=default(T),int Tag=7) where T:unmanaged;","R<char> a=new(Tag:7);return a.Value==0?a.Tag:0;")]
    [InlineData("readonly record struct R<T>(T Value) where T:class;","R<Leaf> a=new(new Leaf{Value=7});return a.Value.Value;")]
    [InlineData("struct Owned{public Leaf Item;}readonly record struct R<T>(T Value) where T:struct;","R<Owned> a=new(new Owned{Item=new Leaf{Value=7}});return a.Value.Item.Value;")]
    public void Defaults_and_category_constraints_keep_actual_semantics(string types,string body)
    {
        var source=Source(body,types);var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Equal(7,c.Interpret());Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source.Replace("using Sharpest;","")));
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Box<Leaf> a=new(new Leaf{Value=7});Box<Leaf> b=a;return b.Value.Value;"),["a1:4","d1"]);
        yield return (Source("Box<int[]> a=new(new int[]{7});ReadOnlySpan<int> b=a.Value;return b[0];"),["a1:4","d1"]);
        yield return (Source("Box<string> a=new($\"{7}\"),b=new($\"{7}\");return a==b?7:0;"),["a1:1","a2:1","d2","d1"]);
    }
}
