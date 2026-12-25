using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public static class StructConstructorCases
{
    public static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        readonly struct Position {
            private readonly int _offset;
            public int RecordIndex {get;}
            public int LineNumber {get;}
            public Position(int offset,int recordIndex,int lineNumber) {
                _offset=offset; RecordIndex=recordIndex; LineNumber=lineNumber;
            }
            public int Offset=>_offset;
            public int Sum()=>_offset+RecordIndex+LineNumber;
        }
        struct Counter {
            public int Value;
            public readonly int Snapshot=>Value;
            public readonly int Read()=>Value;
            public Counter(int n) { Value=n; }
            public void Increment(){Value++;}
        }
        readonly struct Stamp {
            public int Value {get;}
            public Stamp(){Value=7;}
        }
        readonly struct Message {
            public int Code {get;}
            public string Text {get;}
            public Message(int n) { Code=n; Text=$"{n}"; }
            public bool IsSeven()=>Code==7&&Text=="7";
        }
        class Leaf { public int Value; }
        struct Resource {
            public readonly Leaf Item;
            public Resource(int n){Item=new(){Value=n};}
            public readonly int Read()=>Item.Value;
        }
        struct Buffer {
            public int[] Items {get;}
            public Buffer(int n){Items=new int[]{n};}
            public readonly int Read()=>Items[0];
        }
        struct Replace {
            public int Value;
            public Replace(int n){Value=n;this=default;Value=7;}
        }
        struct Branch {
            public readonly int Value;
            public Branch(int n){if(n==7){Value=7;return;}Value=n;}
        }
        struct Defaults {
            public readonly int Value;
            public readonly bool Enabled;
            public Defaults(int n){Value=Value+n;}
        }
        """ + helpers + """
        static class Program {
            static int Mark(ref int order,int n){order=order*10+n;return n;}
            static int Read(in Position value)=>value.Sum();
            static Message Echo(Message value)=>value;
            static int ReadMessage(in Message value)=>value.IsSeven()?7:0;
            static ReadOnlySpan<int> Items(in Buffer value)=>value.Items;
            static int ReadCounterProperty(in Counter value)=>value.Snapshot;
            static int ReadCounterMethod(in Counter value)=>value.Read();
            static void Write(ref int value){value=8;}
        """ + " public static int Main(){" + body + "} }";

    private static object[] Case(string name, string body, int allocations=0, string helpers="") => [name, Source(body, helpers), allocations];
    public static IEnumerable<object[]> All()
    {
        yield return Case("formerly_unsupported", "S value=new(7);return 7;",helpers:"struct S { public S(int x) {} }");
        yield return Case("formerly_auto_unsupported", "R value=new();return value.Bad==0?7:0;",helpers:"struct R{public int Bad{get;}}");
        yield return Case("position", "Position p=new(1,2,4);return p.Sum();");
        yield return Case("implicit_this", "Position p=new Position(1,2,4);return Read(in p);");
        yield return Case("temporary", "return new Position(1,2,4).Sum();");
        yield return Case("copy", "Position a=new(1,2,4);Position b=a;return a.Sum()==b.Sum()?7:0;");
        yield return Case("readonly_getter", "Counter a=new(7);return ReadCounterProperty(in a);");
        yield return Case("readonly_method", "Counter a=new(7);return ReadCounterMethod(in a);");
        yield return Case("mutable_method", "Counter a=new(6);a.Increment();return a.Read();");
        yield return Case("mutable_initializer", "Counter a=new(1){Value=7};return a.Read();");
        yield return Case("constructor_order", "int order=0;Position a=new(Mark(ref order,1),Mark(ref order,2),Mark(ref order,3));return order==123&&a.Sum()==6?7:0;");
        yield return Case("initializer_order", "int order=0;Counter a=new(Mark(ref order,1)){Value=Mark(ref order,2)};return order==12&&a.Value==2?7:0;");
        yield return Case("body_before_initializer", "int order=0;Ordered a=new(Mark(ref order,1),new int[]{0}){Value=Mark(ref order,3)};return order==13&&a.Value==3?7:0;",1,
            "struct Ordered { public int Value; public Ordered(int n,int[] input){Value=n;input[0]=2;} }");
        yield return Case("parameterless", "Stamp a=new();return a.Value;");
        yield return Case("default_bypasses", "Stamp a=default;Stamp b=new();return a.Value==0&&b.Value==7?7:0;");
        yield return Case("array_bypasses", "Stamp[] a=new Stamp[1];Stamp b=new();return a[0].Value==0&&b.Value==7?7:0;",1);
        yield return Case("implicit_zero", "Position a=new();return a.Sum()==0?7:0;");
        yield return Case("early_return", "Branch a=new(7);return a.Value;");
        yield return Case("other_branch", "Branch a=new(8);return a.Value==8?7:0;");
        yield return Case("default_read", "Defaults a=new(7);return a.Value==7&&!a.Enabled?7:0;");
        yield return Case("whole_this", "Replace a=new(99);return a.Value;");
        yield return Case("message", "Message a=new(7);return ReadMessage(a);",1);
        yield return Case("message_move", "Message a=new(7);Message b=Echo(a);return ReadMessage(b);",1);
        yield return Case("message_overwrite", "Message a=new(1);a=new(7);return ReadMessage(a);",2);
        yield return Case("message_temporary", "return ReadMessage(new Message(7));",1);
        yield return Case("resource", "Resource a=new(7);return a.Read();",1);
        yield return Case("buffer", "Buffer a=new(7);return a.Read();",1);
        yield return Case("buffer_last_use", "Buffer a=new(7);var view=Items(in a);int n=view[0];a=new(8);return n;",2);
        yield return Case("loop", "int n=0;for(int i=0;i<3;i++){Message a=new(7);n+=ReadMessage(a);}return n==21?7:0;",3);
        yield return Case("readonly_field_reference", "Branch a=new(7);ref readonly int n=ref a.Value;return n;");
        yield return Case("private_constructor", "return Hidden.Make();",helpers:"struct Hidden {readonly int value;private Hidden(int n){value=n;}public static int Make(){Hidden a=new(7);return a.value;} }");
        yield return Case("shadow", "Shadow a=new(7);return a.Value;",helpers:"readonly struct Shadow {public int Value{get;}public Shadow(int Value){this.Value=Value;} }");
        yield return Case("expression_body", "Expression a=new(7);return a.Value;",helpers:"readonly struct Expression {public int Value{get;}public Expression(int n)=>Value=n;}");
        yield return Case("nested_partial", "Outer a=new(7);return a.Value.Number==0?a.Value.Item.Value:0;",1,
            "struct Inner {public int Number;public Leaf Item;}struct Outer {public Inner Value;public Outer(int n){Value.Item=new(){Value=n};}}");
        yield return Case("auto_owned_assignment", "Twice a=new(7);return a.Text==\"7\"?7:0;",2,
            "readonly struct Twice {public string Text{get;}public Twice(int n){Text=$\"{1}\";Text=$\"{n}\";}}");
        yield return Case("constructor_loop", "Accumulated a=new(4);return a.Value;",helpers:
            "readonly struct Accumulated {public int Value{get;}public Accumulated(int n){Value=1;for(int i=0;i<n;i++)Value+=i;}}");
        yield return Case("owned_parameter", "ResourceValue a=new(new Leaf{Value=7});return a.Read();",1,
            "readonly struct ResourceValue {readonly Leaf item;public ResourceValue(Leaf value){item=value;}public int Read()=>item.Value;}");
        yield return Case("this_after_owned", "Reset a=new(1);return a.Text==\"7\"?7:0;",2,
            "struct Reset {public string Text;public Reset(int n){Text=$\"{n}\";this=default;Text=$\"{7}\";}}");
    }
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Message a=new(7);Message b=a;return ReadMessage(b);"),["a1:1","d1"]);
        yield return (Source("Message a=new(1);a=new(7);return ReadMessage(a);"),["a1:1","a2:1","d1","d2"]);
        yield return (Source("Resource a=new(7);return a.Read();"),["a1:4","d1"]);
        yield return (Source("Buffer a=new(7);var view=Items(in a);int n=view[0];a=new(8);return n;"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("Owned a=new(new Leaf{Value=1}){Item=new Leaf{Value=7}};return a.Item.Value;",
            "struct Owned {public Leaf Item;public Owned(Leaf value){Item=value;}}"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("Twice a=new(7);return a.Text==\"7\"?7:0;",
            "readonly struct Twice {public string Text{get;}public Twice(int n){Text=$\"{1}\";Text=$\"{n}\";}}"),["a1:1","a2:1","d1","d2"]);
        yield return (Source("Reset a=new(1);return a.Text==\"7\"?7:0;",
            "struct Reset {public string Text;public Reset(int n){Text=$\"{n}\";this=default;Text=$\"{7}\";}}"),["a1:1","d1","a2:1","d2"]);
        yield return (Source("Owner a=new(1){Item=new Leaf{Value=7}};return a.Item.Value;",
            "struct Owner {public Leaf Item;public Owner(int n){Item=new(){Value=n};}}"),["a1:4","a2:4","d1","d2"]);
    }
}

public sealed class StructConstructorTests
{
    [Theory]
    [MemberData(nameof(StructConstructorCases.All),MemberType=typeof(StructConstructorCases))]
    public void Constructors_and_readonly_members_match_csharp(string name,string source,int allocations)
    {
        _=name;_=allocations;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
    }

    [Theory]
    [MemberData(nameof(StructConstructorCases.All),MemberType=typeof(StructConstructorCases))]
    public void Reference_constructor_values_and_resources_are_valid(string name,string source,int allocations)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(StructConstructorCases.Native),MemberType=typeof(StructConstructorCases))]
    public async Task Native_constructors_match_the_reference(string name,string source,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("readonly struct R {public int Value;}")]
    [InlineData("struct R {public static int Value{get;}}")]
    [InlineData("struct R {public int Value{get;}=7;}")]
    [InlineData("struct R {public int Value{get;set;}}")]
    [InlineData("struct R {public int Value{private get;}}")]
    [InlineData("struct R {public int Value{get;}public int Value()=>7;}")]
    [InlineData("class R {public int Value{get;}}")]
    [InlineData("class R {public R(){}}")]
    [InlineData("struct R {static R(){}}")]
    [InlineData("struct R {private R(){}}")]
    [InlineData("struct R {public Other(){}}")]
    [InlineData("struct R {public R(int n):this(){}}")]
    [InlineData("struct R {public R(int n){}public R(bool n){}}")]
    [InlineData("struct R {public R(ref int n){}}")]
    [InlineData("struct R {public R(int n=7){}}")]
    [InlineData("struct R {public readonly static int Read()=>7;}")]
    [InlineData("class R {public readonly int Read()=>7;}")]
    [InlineData("struct R {public R(int n){return 7;}}")]
    [InlineData("struct R {public ReadOnlySpan<int> Value{get;}}")]
    [InlineData("struct R {public readonly ReadOnlySpan<int> Value;}")]
    [InlineData("readonly record struct R(int X) {public int Extra {get;}}")]
    [InlineData("struct R {public R(int n){int x;int y=x;}}")]
    [InlineData("struct R {public R(int n){break;}}")]
    [InlineData("struct R {public Leaf Item;public R(int n){if(n==0)return;Item=new();}}class Leaf {}")]
    [InlineData("struct R {public Leaf Item;public R(int n){Item.Value=n;}}class Leaf {public int Value;}")]
    [InlineData("readonly struct R {public int Value{get;}public R(int n){Other().Value=n;}static R Other()=>default;}")]
    [InlineData("readonly struct R {readonly int value;public int Change(){return ++value;}}")]
    [InlineData("struct R {public int Value;public readonly int Change(){return ++Value;}}")]
    [InlineData("struct R {public Leaf Item;public R(int n){Item=new();Leaf moved=Item;}}class Leaf {}")]
    [InlineData("struct R {public R(int n){int local=n;}public int Read()=>local;}")]
    public void Invalid_or_unsupported_members_are_rejected_even_when_unused(string declarations)
    {
        var compilation=FrontendTests.Compile("using System;"+declarations+" static class Program {static int Main()=>0;}");
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Position a=new(1,2,4);a.RecordIndex=8;")]
    [InlineData("Position a=new(1,2,4);ref readonly int n=ref a.RecordIndex;")]
    [InlineData("Branch a=new(7);a.Value++;")]
    [InlineData("Branch a=new(7);Write(ref a.Value);")]
    [InlineData("Position a=new(1,2,4){RecordIndex=8};")]
    [InlineData("Branch a=new(7){Value=8};")]
    [InlineData("Resource a=new(7);Leaf b=a.Item;")]
    [InlineData("Resource a=new(7);a.Item.Value=8;")]
    [InlineData("Buffer a=new(7);a.Items[0]=8;")]
    [InlineData("Message a=new(7);Message b=a;int n=a.Code;")]
    [InlineData("Buffer a=new(7);var view=Items(in a);a=new(8);int n=view[0];")]
    [InlineData("Position a=new(1,2);")]
    [InlineData("Position a=new(true,2,4);")]
    [InlineData("Position a=new(offset:1,recordIndex:2,lineNumber:4);")]
    [InlineData("Resource a=new();")]
    [InlineData("Position a=new(1,2,4);int n=a._offset;")]
    public void Readonly_storage_moves_and_lifetimes_remain_checked(string body)
    {
        var source=StructConstructorCases.Source(body+"return 0;");
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }
}
