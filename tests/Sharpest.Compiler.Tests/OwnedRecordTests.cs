using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public static class OwnedRecordCases
{
    public static string Source(string body,string helpers="") => """
        using System;
        using System.Collections.Generic;
        readonly record struct Message(int Code,string Text) {
            public override string ToString()=>$"{Code}:{Text}";
            public bool IsSeven()=>Text=="7";
        }
        readonly record struct Outer(Message Item,int Id);
        readonly record struct Resource(Leaf Item);
        readonly record struct Buffer(int[] Items);
        readonly record struct Bag(List<int> Items);
        readonly record struct Maybe(Message? Item);
        readonly record struct Empty;
        class Leaf { public int Value; }
        class Holder { public Message Item; }
        static class Program {
            static Message Make(int n)=>new(n,$"{n}");
            static Message Echo(Message value)=>value;
            static bool Read(in Message value)=>value.Code==7&&value.IsSeven();
            static int TextLength(in string text)=>text=="7"?7:0;
            static ref Message Identity(ref Message value)=>ref value;
            static void Write(out Message value){value=Make(7);}
            static int Mark(ref int order,int n){order=order*10+n;return n;}
            static string MarkText(ref int order,int n){order=order*10+n;return $"{n}";}
        """+helpers+" public static int Main(){"+body+"} }";

    public static IEnumerable<object[]> All()
    {
        yield return Case("literal","Message a=new(7,\"7\"); return Read(a)?7:0;",0);
        yield return Case("default","Message a=default; return a.Code==0?7:0;",0);
        yield return Case("empty_constructor","Message a=new(); return a.Code==0?7:0;",0);
        yield return Case("move","Message a=Make(7); Message b=a; return Read(b)?7:0;",1);
        yield return Case("return","Message a=Echo(Make(7)); return Read(a)?7:0;",1);
        yield return Case("overwrite","Message a=Make(1); a=Make(7); return Read(a)?7:0;",2);
        yield return Case("self_move","Message a=Make(7); a=a; return Read(a)?7:0;",1);
        yield return Case("out","Message a; Write(out a); return Read(a)?7:0;",1);
        yield return Case("ref","Message a=Make(1); Identity(ref a)=Make(7); return Read(a)?7:0;",2);
        yield return Case("format","Message a=Make(7); string s=a.ToString(); return s==\"7:7\"&&Read(a)?7:0;",2);
        yield return Case("format_temporary","return Make(7).ToString()==\"7:7\"?7:0;",2);
        yield return Case("property_temporary","return Make(7).Text==\"7\"?7:0;",1);
        yield return Case("implicit_in","Message a=Make(7); return TextLength(a.Text);",1);
        yield return Case("concat","Message a=Make(7); string s=a.Text+\"!\"; return s==\"7!\"&&Read(a)?7:0;",2);
        yield return Case("interpolation","Message a=Make(7); string s=$\"[{a.Text}]\"; return s==\"[7]\"&&Read(a)?7:0;",2);
        yield return Case("equality","Message a=Make(7),b=Make(7); return a==b&&a.Equals(b)&&!(a!=b)&&Read(a)&&Read(b)?7:0;",2);
        yield return Case("inequality","Message a=Make(7),b=new(7,\"8\"); return a!=b&&!a.Equals(b)&&Read(a)?7:0;",1);
        yield return Case("equality_temporary","return Make(7)==Make(7)?7:0;",2);
        yield return Case("hash","Message a=Make(7),b=Make(7); return a.GetHashCode()==b.GetHashCode()&&Read(a)&&Read(b)?7:0;",2);
        yield return Case("nested","Outer a=new(Make(7),3); return Read(a.Item)&&a.Id==3?7:0;",1);
        yield return Case("nested_equality","Outer a=new(Make(7),3),b=new(Make(7),3); return a==b&&a.GetHashCode()==b.GetHashCode()&&Read(a.Item)?7:0;",2);
        yield return Case("class_field","Holder a=new(){Item=Make(7)}; return Read(a.Item)?7:0;",2);
        yield return Case("array","Message[] a={Make(1),Make(7)}; return Read(a[1])?7:0;",3);
        yield return Case("array_replace","Message[] a={Make(1)}; a[0]=Make(7); return Read(a[0])?7:0;",3);
        yield return Case("list","List<Message> a=new(1); a.Add(Make(7)); return Read(a[0])?7:0;",2);
        yield return Case("nullable","Message? a=Make(7); if(!a.HasValue)return 0; Message b=(Message)a; return Read(b)?7:0;",1);
        yield return Case("nullable_default","Message? a=null; return a is null?7:0;",0);
        yield return Case("nullable_coalesce","Message? a=null; Message b=a??Make(7); return Read(b)?7:0;",1);
        yield return Case("branch","Message a=Make(7); if(a.Code==7)return Read(a)?7:0; return 0;",1);
        yield return Case("loop","int sum=0; for(int i=0;i<3;i++){Message a=Make(7); if(Read(a))sum++;} return sum==3?7:0;",3);
        yield return Case("initializer","Message a=new(){Code=7,Text=$\"{7}\"}; return Read(a)?7:0;",1);
        yield return Case("initializer_override","Message a=new(1,$\"{1}\"){Code=7,Text=$\"{7}\"}; return Read(a)?7:0;",2);
        yield return Case("named_order","int order=0; Message a=new(Text:MarkText(ref order,1),Code:Mark(ref order,2)); return order==12&&a.Code==2&&a.Text==\"1\"?7:0;",1);
        yield return Case("resource","Resource a=new(new Leaf{Value=7}); Resource b=a; return b.Item.Value;",1);
        yield return Case("buffer","Buffer a=new(new int[]{7}); return a.Items[0];",1);
        yield return Case("bag","List<int> values=new(1);values.Add(7); Bag a=new(values); return a.Items[0];",1);
        yield return Case("owning_variant_member","Maybe a=new(Make(7)); return a.Item.HasValue?7:0;",1);
        yield return Case("scalar_override","return new Empty().ToString()==\"seven\"?7:0;",0,
            declarations:"readonly record struct Empty {public override string ToString()=>\"seven\";}");
    }

    private static object[] Case(string name,string body,int allocations,string declarations="") =>
        [name,declarations.Length==0?Source(body):Source(body).Replace("readonly record struct Empty;",declarations),7,allocations];
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Message a=new(7,\"7\");return 7;"),[]);
        yield return (Source("Message a=Make(7);Message b=a;return 7;"),["a1:1","d1"]);
        yield return (Source("Message a=Make(1);a=Make(7);return 7;"),["a1:1","a2:1","d1","d2"]);
        yield return (Source("Message a=new(1,$\"{1}\"){Text=$\"{7}\"};return 7;"),["a1:1","a2:1","d1","d2"]);
        yield return (Source("Message a=Make(7);string text=a.ToString();return 7;"),["a1:1","a2:3","d2","d1"]);
        yield return (Source("Message? a=Make(7);Message b=(Message)a;return 7;"),["a1:1","d1"]);
        yield return (Source("Message[] a={Make(7)};return 7;"),["a1:24","a2:1","d2","d1"]);
        yield return (Source("List<Message> a=new(1);a.Add(Make(7));return 7;"),["a1:24","a2:1","d2","d1"]);
        yield return (Source("Message a=Make(7),b=Make(7);bool same=a==b;int hash=a.GetHashCode();return 7;"),["a1:1","a2:1","d2","d1"]);
    }
}

public sealed class OwnedRecordTests
{
    [Theory]
    [MemberData(nameof(OwnedRecordCases.All),MemberType=typeof(OwnedRecordCases))]
    public void Shared_records_match_csharp(string name,string source,int expected,int allocations)
    {
        _=name;_=allocations;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
    }

    [Theory]
    [MemberData(nameof(OwnedRecordCases.All),MemberType=typeof(OwnedRecordCases))]
    public void Reference_records_move_borrow_and_release(string name,string source,int expected,int allocations)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(OwnedRecordCases.Native),MemberType=typeof(OwnedRecordCases))]
    public async Task Native_records_match_csharp(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Message a=Make(7);Message b=a;return a.Code;","OWN2001")]
    [InlineData("Message a=Make(7);string b=a.Text;return 0;","OWN2003")]
    [InlineData("Message a=Make(7);return EchoText(a.Text);","OWN2003")]
    [InlineData("Message a=Make(7);a.Text=\"x\";return 0;","SHP3006")]
    [InlineData("Resource a=new(new Leaf{Value=7});a.Item.Value=3;return 0;","SHP3006")]
    [InlineData("Buffer a=new(new int[]{7});a.Items[0]=3;return 0;","SHP3006")]
    [InlineData("Bag a=new(new List<int>(1));a.Items.Add(7);return 0;","SHP3006")]
    [InlineData("Buffer a=new(new int[]{7});Span<int> b=a.Items;return 0;","SHP3006")]
    [InlineData("Message a=Make(7);ref readonly string b=ref a.Text;return 0;","SHP3008")]
    [InlineData("Message a=Make(7);return TextLength(in a.Text);","SHP3004")]
    [InlineData("Message a=Make(7);var b=a with {};return 0;","SHP3028")]
    [InlineData("Message a=Make(7);int code;string text;a.Deconstruct(out code,out text);return 0;","SHP1002")]
    [InlineData("Message a=Make(7);var b=a.Text.AsBytes();a=Make(8);return b[0];","OWN2002")]
    [InlineData("Message a=Make(7);return Observe(a.Text,Change(ref a));","OWN2002")]
    [InlineData("Message a=Make(7);return a==ChangeRecord(ref a)?7:0;","OWN2002")]
    [InlineData("Resource a=new(new Leaf{Value=7}),b=new(new Leaf{Value=7});return a==b?7:0;","SHP3031")]
    [InlineData("Message? a=Make(7);Message b=a.Value;return 0;","SHP3029")]
    [InlineData("var bytes=Make(7).Text.AsBytes();return bytes[0];","SHP3013")]
    public void Illegal_copy_mutation_and_escape_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(OwnedRecordCases.Source(body,"""
            static int EchoText(string text)=>0;
            static int Change(ref Message value){value=Make(8);return 0;}
            static Message ChangeRecord(ref Message value){value=Make(8);return Make(7);}
            static int Observe(in string text,int ignored)=>TextLength(text);
            """));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("default")]
    [InlineData("new()")]
    public void Sharpest_default_text_is_empty_while_csharp_default_reference_is_null(string initializer)
    {
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(SourceFor("a.Text is null")));
        var compilation=FrontendTests.Compile(SourceFor("a.Text==\"\""));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        string SourceFor(string condition)=>OwnedRecordCases.Source("Message a="+initializer+";return "+condition+"?7:0;");
    }

    [Fact]
    public void Owning_properties_have_no_writable_or_copying_storage_contract()
    {
        var compilation=FrontendTests.Compile(OwnedRecordCases.Source("return 0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var message=compilation.Hir!.Types.Single(t=>t.Name=="Message");
        Assert.False(message.IsCopy);
        Assert.True(message.HasDefaultValue);
        Assert.Equal(24,TargetLayout.Get(message).Size);
        Assert.Equal(new[]{0,8},TargetLayout.Get(message).Fields.Select(f=>f.Offset));
        Assert.Equal(ParameterMode.In,compilation.Hir.Functions.Single(f=>f.Symbol.FullName=="Message.ToString").Symbol.Receiver!.Mode);
        Assert.All(compilation.Hir.Functions.Single(f=>f.Symbol.FullName=="Message.<Equals>").Symbol.Parameters,p=>Assert.Equal(ParameterMode.In,p.Mode));
        Assert.DoesNotContain(compilation.Hir.Functions,f=>f.Symbol.FullName=="Message.Deconstruct");
    }
}
