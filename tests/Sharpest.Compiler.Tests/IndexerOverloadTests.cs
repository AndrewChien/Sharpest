using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class IndexerOverloadTests
{
    private const string Attributes = """
        namespace Sharpest.CompilerServices {
            public sealed class ReadOnlyReceiverAttribute:System.Attribute {}
            public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute {}
        }
        """;
    private const string Counter = "struct C{public int Stored;public int Calls;public int this[short key]{get=>0;set=>Stored=0;}public int this[int row,int col]{get{Calls=Calls*10+8;return Stored+row*10+col;}set{Calls=Calls*10+9;Stored=value-row*10-col;}}}";
    private static string Source(string types, string body, string methods = "") =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Number;}"+types+"static class Program{"+
        "static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+
        "static int Crash(){int zero=0;return 1/zero;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string types, string body, int allocations = 0, string methods = "") =>
        [name, Source(types, body, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("types_and_arity", "struct C{public int this[short key]=>0;public int this[bool flag]=>flag?7:0;public int this[int a,int b]=>a+b;public int this[int key]=>key;}", "C c=new();return c[7]==7&&c[true]==7&&c[3,4]==7&&c[(short)7]==0?7:0;");
        yield return Case("constant_conversion", "struct C{public int this[short key]=>0;public int this[byte key]=>key;}", "C c=new();return c[7];");
        yield return Case("named_disambiguation", "struct C{public int this[int left,short right]=>left;public int this[short row,int col]=>col;}", "C c=new();return c[right:0,left:7];");
        yield return Case("named_source_order", Counter, "C c=new(){Stored=1};int trace=0;int result=c[col:Mark(ref trace,1),row:Mark(ref trace,2)]+=Mark(ref trace,3);return trace==123&&result==25&&c.Stored==4&&c.Calls==89?7:0;");
        yield return Case("postfix_pairing", Counter, "C c=new(){Stored=1};int previous=c[2,1]++;return previous==22&&c.Stored==2&&c.Calls==89?7:0;");
        yield return Case("prefix_pairing", Counter, "C c=new(){Stored=1};int result=++c[2,1];return result==23&&c.Stored==2&&c.Calls==89?7:0;");
        yield return Case("setter_result_type", "struct C{public int Stored;public bool this[bool flag]{set=>Stored=value?7:0;}public int this[int key]{set=>Stored=value;}}", "C c=new();bool snapshot=(c[true]=true);return snapshot?c.Stored:0;");
        yield return Case("private_member_filtered", "struct C{int this[int key]=>0;public int this[short key]=>7;}", "C c=new();return c[1];");
        yield return Case("private_member_inside", "struct C{int this[int key]=>7;public int this[short key]=>0;public int Read()=>this[1];}", "C c=new();return c.Read();");
        yield return Case("tuple_conversion", "struct C{public int this[(short A,short B) key]=>0;public int this[(int A,int B) key]=>key.A+key.B;}", "C c=new();int trace=0;int result=c[(Mark(ref trace,3),Mark(ref trace,4))];return trace==34?result:0;");
        yield return Case("lambda_conversion", "delegate int D();delegate short L();struct C{public int this[L key]=>0;public int this[D key]=>key();}", "C c=new();return c[()=>7];");
        yield return Case("user_conversion", "struct Key{public int Number;public static implicit operator Key(int number)=>new(){Number=number};}struct C{public int this[Key key]=>key.Number;public int this[bool flag]=>0;}", "C c=new();return c[7];");
        yield return Case("owned_input", "struct C{public int this[bool flag]=>0;public int this[Leaf key]=>key.Number;}", "C c=new();return c[new Leaf{Number=7}];", 1);
        yield return Case("owned_setter", "struct C{public Leaf? Stored;public int this[bool flag]{set{}}public Leaf this[Leaf key]{set=>Stored=value;}}", "C c=new();c[new Leaf()]=new Leaf{Number=7};return ((Leaf)c.Stored).Number;", 2);
        yield return Case("coalesce_present", "struct C{public int Calls;public int? this[short key]{get=>0;set=>Calls=0;}public int? this[int key]{get{Calls++;return 7;}set=>Calls=0;}}", "C c=new();int result=c[1]??=Crash();return c.Calls==1?result:0;");
        yield return Case("coalesce_missing", "struct C{public int Stored;public int? this[bool flag]{get=>0;set=>Stored=0;}public int? this[int row,int col]{get=>null;set=>Stored=(int)value;}}", "C c=new();int trace=0;int result=c[col:Mark(ref trace,1),row:Mark(ref trace,2)]??=Mark(ref trace,7);return trace==127&&c.Stored==7?result:0;");
        yield return Case("initializer_and_init", "readonly struct C{public readonly int Stored;public int this[short key]{init=>Stored=0;}public int this[int row,int col]{init=>Stored=row+col+value;}}", "int trace=0;C c=new(){[col:Mark(ref trace,1),row:Mark(ref trace,2)]=Mark(ref trace,4)};return trace==124?c.Stored:0;");
        yield return Case("ref_write", "class C{public int Stored;public int this[short key]=>0;public ref int this[int key]=>ref Stored;}", "C c=new();c[1]=7;return c.Stored;", 1);
        yield return Case("ref_interface", "interface I{int this[bool key]{get;}[BorrowedFrom(\"this\")]ref int this[int key]{get;}}class C:I{public int Stored;public ref int this[int renamed]=>ref Stored;public int this[bool renamed]=>0;}", "C c=new();Write(ref c);return c.Stored;", 1, "static void Write<T>(ref T c)where T:I{c[1]=7;}");
        yield return Case("readonly_ref", "class C{public int Stored;public int this[short key]=>0;[ReadOnlyReceiver]public ref readonly int this[int key]=>ref Stored;}", "C c=new(){Stored=7};ref readonly int alias=ref c[1];return alias;", 1);
        yield return Case("view_return", "struct C{public int this[bool flag]=>0;public ReadOnlySpan<int> this[ReadOnlySpan<int> key]=>key;}", "C c=new();int[] data={7};ReadOnlySpan<int> view=c[data];return view[0];", 1);
        yield return Case("generic_frozen_body", "struct C<K>where K:unmanaged{public int this[K key]=>7;public int this[int key]=>0;public int Read(K key)=>this[key];}", "C<int> c=new();return c.Read(1);");
        yield return Case("generic_concrete_specificity", "struct C<K>where K:unmanaged{public int this[K key]=>0;public int this[int key]=>7;}", "C<int> c=new();return c[1];");
        yield return Case("generic_frozen_update", "struct C<K>where K:unmanaged{public int Stored;public int this[K key]{get=>Stored;set=>Stored=value;}public int this[int key]{get=>0;set=>Stored=0;}public int Add(K key)=>this[key]+=7;}", "C<int> c=new();return c.Add(1)==7?c.Stored:0;");
        yield return Case("interface_reordered", "interface I{int this[short key]{get;}int this[int row,int col]{get;}}struct C:I{public int this[int x,int y]=>x*10+y;public int this[short renamed]=>0;}", "C c=new();int trace=0;int result=Read(ref c,ref trace);return trace==12&&result==21?7:0;", methods:"static int Read<T>(ref T c,ref int trace)where T:I=>c[col:Mark(ref trace,1),row:Mark(ref trace,2)];");
        yield return Case("interface_extra_overload", "interface I{int this[short key]{get;}}struct C:I{public int this[int key]=>0;public int this[short renamed]=>7;}", "C c=new();return Read(ref c);", methods:"static int Read<T>(ref T c)where T:I=>c[1];");
        yield return Case("generic_interface_collision", "interface I<K>{int this[K key]{get;}int this[int key]{get;}}struct C<K>:I<K>where K:unmanaged{public int this[int renamed]=>0;public int this[K renamed]=>7;}", "C<int> c=new();return Read<C<int>,int>(ref c,1);", methods:"static int Read<T,K>(ref T c,K key)where T:I<K>where K:unmanaged=>c[key];");
        yield return Case("list_shape", "struct C{public int Length=>1;public int this[bool key]=>0;public int this[int row,int col]=>0;public int this[int key]=>7;}", "C c=new();return c is [7]?7:0;");
        yield return Case("generic_list_shape", "struct C<K>where K:unmanaged{public int Length=>1;public int this[K key]=>0;public int this[int key]=>7;public bool Matches()=>this is [7];}", "C<int> c=new();return c.Matches()?7:0;");
        yield return Case("interface_list_shape", "interface I{int Length{get;}int this[bool key]{get;}int this[int key]{get;}}struct C:I{public int Length=>1;public int this[int renamed]=>7;public int this[bool renamed]=>0;}", "C c=new();return Matches(ref c)?7:0;", methods:"static bool Matches<T>(ref T c)where T:I=>c is [7];");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Overloads_match_csharp_and_preserve_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct C{public int this[int key]{set{}}public int this[short key]=>7;}", "C c=new();return c[1];", "SHP3003")]
    [InlineData("struct C{public int this[int key]=>7;public int this[short key]{set{}}}", "C c=new();c[1]=7;return 0;", "SHP3004")]
    [InlineData("struct C{public int this[int key]{get=>0;private set{}}public int this[short key]{get=>0;set{}}}", "C c=new();c[1]=7;return 0;", "SHP1006")]
    [InlineData("struct C{public int this[int key]{init{}}public int this[short key]{set{}}}", "C c=new();c[1]=7;return 0;", "SHP3051")]
    [InlineData("struct C{public int this[int key]{set{}}public int this[short key]{get=>0;set{}}}", "C c=new();c[1]+=7;return 0;", "SHP3003")]
    [InlineData("struct C{public int this[int key]=>0;public int this[short key]{set{}}}", "C c=new(){[1]=7};return 0;", "SHP0002")]
    [InlineData("struct C{public int this[int key]{set{}}public bool this[short key]{set{}}}", "C c=new();c[1]=true;return 0;", "SHP1004")]
    [InlineData("struct C{public int this[int a,short b]=>0;public int this[short a,int b]=>0;}", "C c=new();return c[1,2];", "SHP3063")]
    [InlineData("struct C{public int this[bool key]=>0;public int this[Leaf key]=>0;}", "C c=new();return c[1];", "SHP1004")]
    [InlineData("struct C{public int Length=>0;public int this[int row,int col]=>0;public int this[bool key]=>0;}", "C c=new();return c is []?7:0;", "SHP3055")]
    [InlineData("struct C{public int this[bool key]=>0;public ReadOnlySpan<int> this[ReadOnlySpan<int> key]=>key;}", "C c=new();int[] data={7};ReadOnlySpan<int> view=c[data];data=new int[]{0};return view[0];", "OWN2002")]
    [InlineData("struct C{public int this[bool key]=>0;public ReadOnlySpan<int> this[ReadOnlySpan<int> key]=>key;}", "C c=new();ReadOnlySpan<int> view=c[new int[]{7}];return view[0];", "SHP3010")]
    [InlineData("struct C{public int this[bool flag]{get=>0;set{}}public int this[Leaf key]{get=>0;set{}}}", "C c=new();c[new Leaf()]+=7;return 0;", "SHP3014")]
    [InlineData("class C{public int Stored;public ref readonly int this[int key]=>ref Stored;public int this[short key]{set{}}}", "C c=new();c[1]=7;return 0;", "SHP3006")]
    public void Selection_does_not_fall_back_to_another_accessor(string types, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct C{public int this[int key]=>0;public short this[int renamed]=>0;}")]
    [InlineData("struct C{public int this[int key]{get=>0;}public int this[int renamed]{set{}}}")]
    [InlineData("struct C{public int this[(int A,int B) key]=>0;public int this[(int X,int Y) renamed]=>0;}")]
    [InlineData("struct C<T>{public int this[T key]=>0;public int this[T renamed]=>0;}")]
    [InlineData("interface I{int this[int key]{get;}int this[int renamed]{get;}}")]
    [InlineData("struct C{public int Item=>0;public int this[int key]=>0;}")]
    [InlineData("struct C{public int this[int key]=>0;public int Item=>0;}")]
    [InlineData("struct C{public int Item(){return 0;}public int this[int key]=>0;}")]
    public void Duplicate_signatures_and_item_conflicts_are_rejected(string types)
    {
        var compilation = FrontendTests.Compile(Source(types, "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP1003");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_overloads_preserve_updates_and_failure(bool panic)
    {
        var source = Source(Counter, panic ? "C c=new();c[col:1,row:2]+=Crash();return 1;"
            : "C c=new(){Stored=1};int trace=0;int result=c[col:Mark(ref trace,1),row:Mark(ref trace,2)]+=Mark(ref trace,3);return trace==123&&result==25&&c.Stored==4&&c.Calls==89?7:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "overloads.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
