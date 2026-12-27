using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OutputDeclarationTests
{
    internal static string Source(string body,string extra="")=>"""
        using System;
        using System.Collections.Generic;
        class Leaf{public int Value;}
        readonly record struct Pair<T>(T First,T Second) where T:unmanaged;
        interface IFill{void Fill(out int value);}
        struct Producer:IFill{public void Fill(out int value){value=7;}}
        static class Program{
            static void Set(out int value,int n){value=n;}
            static bool Try(int n,out int value){value=n;return n==7;}
            static void Two(out int first,out int second,int n){first=n;second=n+1;}
            static void Make(out Leaf value,int n){value=new Leaf{Value=n};}
            static void Copy<T>(T value,out T result){result=value;}
            static void Seed<T>(out T result) where T:unmanaged{result=default;}
            static int[] Items(out int tag){tag=7;return new int[]{7};}
            static bool Next(ref int n,out Leaf item){item=new Leaf{Value=++n};return n<3;}
            static Leaf Create(out Leaf second){second=new Leaf{Value=3};return new Leaf{Value=7};}
            static int Mark(ref int n){n++;return 0;}
            static int Position(out int n){n=7;return 0;}
            static void Read<T>(ref T value,out int n) where T:IFill{value.Fill(out n);}
            public static int Main(){
        """+body+"}"+extra+"}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["inferred","Set(out var x,7);return x;",0];
        yield return ["typed","Set(out int x,7);return x;",0];
        yield return ["if-true","if(Try(7,out var x))return x;return 0;",0];
        yield return ["if-false","if(Try(3,out var x))return 0;return x+4;",0];
        yield return ["if-after","if(Try(7,out var x)){}else{}return x;",0];
        yield return ["short-circuit","bool ok=true&&Try(7,out var x)&&x==7;return ok?7:0;",0];
        yield return ["skipped-then-output","bool ok=false&&Try(7,out var x);Set(out x,7);return x;",0];
        yield return ["choice","bool ok=true?Try(7,out var x):Try(3,out x);return x;",0];
        yield return ["initializer","int n=Try(7,out var x)?x:0;return n;",0];
        yield return ["while","int n=0;while(Try(7-n++,out var x)){if(x!=7)return 0;}return n+5;",0];
        yield return ["for-initializer","for(bool ok=Try(7,out var x);ok;ok=false){if(x!=7)return 0;}return 7;",0];
        yield return ["for-condition","int n=0;for(;Try(7-n++,out var x);){if(x!=7)return 0;}return n+5;",0];
        yield return ["foreach-source","foreach(int x in Items(out var tag)){if(tag!=7||x!=7)return 0;}return 7;",1];
        yield return ["two","Two(out var x,out int y,7);return y-x+6;",0];
        yield return ["generic-input","Copy(7,out var x);return x;",0];
        yield return ["generic-output","Seed(out int x);return x+7;",0];
        yield return ["explicit-generic","Seed<int>(out var x);return x+7;",0];
        yield return ["ref-local","Set(out var x,7);ref int r=ref x;return r;",0];
        yield return ["discard","Set(out _,7);return 7;",0];
        yield return ["typed-discard","Set(out int _,7);return 7;",0];
        yield return ["var-discard","Set(out var _,7);return 7;",0];
        yield return ["two-discards","Two(out _,out _,7);return 7;",0];
        yield return ["underscore-local","int _=3;Set(out _,7);return _;",0];
        yield return ["explicit-discard-hides-nothing","int _=3;Set(out var _,7);return _+4;",0];
        yield return ["owned","Make(out var x,7);return x.Value;",1];
        yield return ["owned-typed-discard","Make(out Leaf _,7);return 7;",1];
        yield return ["owned-discard-loop","for(int i=0;i<3;i++){Make(out _,i);}return 7;",3];
        yield return ["owned-local-loop","for(int i=0;i<3;i++){Make(out var x,i);if(x.Value!=i)return 0;}return 7;",3];
        yield return ["deconstruct","Pair<int> p=new(7,3);p.Deconstruct(out var x,out _);return x;",0];
        yield return ["interface","Producer p=new();Read(ref p,out var x);return x;",0];
        yield return ["switch-input","switch(Try(7,out var x)?1:0){case 1:return x;default:return 0;}",0];
        yield return ["switch-arm","return 1 switch{1 when Try(7,out var x)=>x,_=>0};",0];
        yield return ["switch-arms-independent","return 1 switch{0=>Try(3,out var x)?x:0,_=>Try(7,out var x)?x:0};",0];
        yield return ["owned-while-condition","int n=0;while(Next(ref n,out var x)){if(x.Value!=n)return 0;}return n+4;",3];
        yield return ["owned-for-condition","int n=0;for(;Next(ref n,out var x);){if(x.Value!=n)return 0;}return n+4;",3];
        yield return ["owned-arm-local","int n=0;return 1 switch{1 when Next(ref n,out var x)=>x.Value+6,_=>0};",1];
        yield return ["generic-existing-output-once","int[] a={3};int n=0;Copy(7,out a[Mark(ref n)]);return a[0]+n-1;",1];
        yield return ["embedded-owned-loop","int n=0;while(n++<2)Make(out var x,n);return 7;",2];
        yield return ["generic-output-address-declaration","int[] a={3};Copy(7,out a[Position(out var index)]);return a[0]+index-7;",1];
        yield return ["owned-for-initializer-before-condition","int n=0;for(Leaf owner=new Leaf{Value=1};Next(ref n,out var x);){if(owner.Value!=1||x.Value!=n)return 0;}return 7;",4];
        yield return ["for-increment-output","int n=0;for(;n<2;Set(out var x,n++)){}return n+5;",0];
        yield return ["sibling-blocks","{Set(out var x,3);}{Set(out var x,7);return x;}",0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Values_match_csharp(string name,string body,int allocations)
    {
        _=name;_=allocations;Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(Source(body)));
    }
    [Theory] [MemberData(nameof(Values))]
    public void Values_and_resources(string name,string body,int allocations)
    {
        _=name;var c=FrontendTests.Compile(Source(body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var r=c.InterpretWithResources();Assert.Equal(7,r.ExitCode);Assert.Equal(allocations,r.AllocationCount);Assert.Equal(allocations,r.DropCount);
    }
    public static IEnumerable<object[]> NativeValues()=>Values().SelectMany(r=>new[]{r.Append(false).ToArray(),r.Append(true).ToArray()});
    [WindowsTheory] [MemberData(nameof(NativeValues))]
    public async Task Native_values(string name,string body,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(Source(body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var d=new TestDirectory();var b=await NativeBuild.BuildAsync(c,Path.Combine(d.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(b.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("bool ok=false&&Try(7,out var x);return x;","SHP2001")]
    [InlineData("Set(out var x,x);return x;","SHP2001")]
    [InlineData("while(Try(3,out var x)){}return x;","SHP1002")]
    [InlineData("for(bool ok=Try(7,out var x);ok;ok=false){}return x;","SHP1002")]
    [InlineData("foreach(int x in Items(out var tag)){}return tag;","SHP1002")]
    [InlineData("int x=3;Set(out var x,7);return x;","SHP1003")]
    [InlineData("Set(out var x,7);int x=3;return x;","SHP1003")]
    [InlineData("Two(out var x,out var x,7);return x;","SHP1003")]
    [InlineData("Set(out bool x,7);return 0;","SHP1004")]
    [InlineData("Set(out _,7);return _;","SHP1002")]
    [InlineData("Seed(out var x);return 0;","SHP3038")]
    [InlineData("return 1 switch{1 when Try(7,out var x)=>x,_=>x};","SHP1002")]
    [InlineData("switch(1){case 1:Set(out var x,7);break;}return 0;","SHP3025")]
    [InlineData("{Set(out var x,7);}Set(out var x,3);return x;","SHP1003")]
    [InlineData("Set(out var x,7);{Set(out var x,3);}return x;","SHP1003")]
    [InlineData("{Set(out var x,7);}int x=3;return x;","SHP1003")]
    [InlineData("Make(out var x,7);Leaf y=x;return x.Value;","OWN2001")]
    [InlineData("Make(out var x,7);ref Leaf y=ref x;Make(out x,3);return y.Value;","OWN2002")]
    [InlineData("Set(out _,7);int _=3;return _;","SHP1002")]
    [InlineData("Set(out _,7);int n=3;ref int _=ref n;return _;","SHP1002")]
    public void Invalid_operations_are_rejected(string body,string code)
    {
        var c=FrontendTests.Compile(Source(body));Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Theory]
    [InlineData("Leaf first=new Leaf{Value=1},second=Create(out var third);return second.Value;",3)]
    [InlineData("return 1 switch{1 when Next(ref n,out var x)=>x.Value,_=>7};",1)]
    public void Owned_declaration_lifetimes(string body,int allocations)
    {
        var source=Source("int n=2;"+body);
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var r=c.InterpretWithResources();Assert.Equal(7,r.ExitCode);Assert.Equal(allocations,r.AllocationCount);Assert.Equal(allocations,r.DropCount);
    }

    [Fact]
    public void Unused_templates_keep_output_definite_assignment_checks()
    {
        var c=FrontendTests.Compile(Source("return 0;","static T Bad<T>(T value){Copy(value,out var other);T moved=other;return other;}"));
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="OWN2001");
    }

    [Fact]
    public async Task Expression_bodies_capture_output_locals()
    {
        var source=Source("return Expression();","static int Expression()=>Try(7,out var x)?x:0;");
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Equal(7,c.Interpret());
        if (!OperatingSystem.IsWindows()) return;
        using var d=new TestDirectory();
        foreach(var optimize in new[]{false,true})
        {
            var b=await NativeBuild.BuildAsync(c,Path.Combine(d.Path,"body-"+optimize+".exe"),optimize);
            Assert.Equal(7,(await ProcessRunner.RunAsync(b.ExecutablePath,[])).ExitCode);
        }
    }

    [Theory]
    [InlineData("int n=Number;Set(out var Number,7);return n;","static int Number=>3;")]
    [InlineData("int n=Number();Set(out var Number,7);return n;","static int Number()=>3;")]
    public void Earlier_nonlocal_bindings_cannot_bypass_the_new_local_scope(string body,string extra)
    {
        var c=FrontendTests.Compile(Source(body,extra));Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP1002");
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Make(out _,7);Make(out var x,3);return 7;"),["a1:4","d1","a2:4","d2"]);
        yield return (Source("Leaf a=new Leaf{Value=1};Make(out var b,7);return b.Value;"),["a1:4","a2:4","d2","d1"]);
        yield return (Source("for(int i=0;i<2;i++){Make(out var x,i);}return 7;"),["a1:4","d1","a2:4","d2"]);
        yield return (Source("int n=0;while(Next(ref n,out var x)){}Make(out _,7);return 7;"),["a1:4","d1","a2:4","d2","a3:4","d3","a4:4","d4"]);
        yield return (Source("Leaf first=new Leaf{Value=1},second=Create(out var third);return second.Value;"),["a1:4","a2:4","a3:4","d3","d2","d1"]);
        yield return (Source("int n=0;while(n++<2)Make(out var x,n);return 7;"),["a1:4","d1","a2:4","d2"]);
        yield return (Source("int n=0;for(Leaf owner=new Leaf{Value=1};Next(ref n,out var x);){if(owner.Value!=1)return 0;}Make(out _,7);return 7;"),["a1:4","a2:4","d2","a3:4","d3","a4:4","d4","d1","a5:4","d5"]);
    }
}
