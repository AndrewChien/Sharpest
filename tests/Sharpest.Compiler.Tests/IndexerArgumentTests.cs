using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class IndexerArgumentTests
{
    private const string Counter = "struct C{public int Stored;public int Calls;public int this[int row,int col]{get{Calls=Calls*10+8;return Stored+row*10+col;}set{Calls=Calls*10+9;Stored=value-row*10-col;value=99;}}}";
    private const string Nullable = "struct C{public int Reads;public int Writes;public int? Stored;public int? this[int row,bool flag]{get{Reads++;return Stored;}set{Writes++;Stored=value;}}}";
    private const string Attributes = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    private static string Source(string types, string body, string methods = "") =>
        "using System;class Leaf{public int Number;}"+types+"static class Program{"+
        "static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+
        "static int Crash(){int zero=0;return 1/zero;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string types, string body, int allocations = 0, string methods = "") =>
        [name, Source(types, body, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("multiple_get", "struct C{public int this[int row,int col]=>row*2+col;}", "C c=new();return c[3,1];");
        yield return Case("named_get_order", "struct C{public int this[int row,int col]=>row*10+col;}", "C c=new();int trace=0;int result=c[col:Mark(ref trace,1),row:Mark(ref trace,2)];return trace==12&&result==21?7:0;");
        yield return Case("named_single", "struct C{public int this[int index]=>index;}", "C c=new();return c[index:7];");
        yield return Case("byte", "struct C{public int this[byte index]=>index;}", "C c=new();return c[7];");
        yield return Case("boolean", "struct C{public int this[bool flag]=>flag?7:0;}", "C c=new();return c[true];");
        yield return Case("enum", "enum E{Seven=7}struct C{public int this[E key]=> (int)key;}", "C c=new();return c[E.Seven];");
        yield return Case("struct_key", "struct Key{public int Number;}struct C{public int this[Key key]=>key.Number;}", "C c=new();return c[new(){Number=7}];");
        yield return Case("tuple_key", "struct C{public int this[(int A,int B) key]=>key.A+key.B;}", "C c=new();return c[(3,4)];");
        yield return Case("owned_get", "struct C{public int this[Leaf key,int extra]=>key.Number+extra;}", "C c=new();return c[new Leaf{Number=3},4];", 1);
        yield return Case("borrowed_key", "struct C{public int this[ReadOnlySpan<int> key,bool flag]=>flag?key[0]:0;}", "C c=new();int[] data={7};return c[data,true];", 1);
        yield return Case("owned_set", "struct C{public Leaf? Stored;public Leaf this[Leaf key,int extra]{set=>Stored=value;}}", "C c=new();c[new Leaf(),1]=new Leaf{Number=7};return ((Leaf)c.Stored).Number;", 2);
        yield return Case("key_view_return", "struct C{public ReadOnlySpan<int> this[ReadOnlySpan<int> key,bool flag]=>key;}", "C c=new();int[] data={7};ReadOnlySpan<int> view=c[flag:true,key:data];return view[0];", 1);
        yield return Case("named_set_snapshot", "struct C{public int Stored;public int this[bool flag,byte key]{set{Stored=flag?value+key:0;value=99;}}}", "C c=new();int result=(c[key:1,flag:true]=7);return c.Stored==8?result:0;");
        yield return Case("compound_order", Counter, "C[] data=new C[1];data[0].Stored=1;int trace=0;int result=data[Mark(ref trace,1)-1][col:Mark(ref trace,2),row:Mark(ref trace,3)]+=Mark(ref trace,4);return trace==1234&&data[0].Calls==89&&data[0].Stored==5&&result==37?7:0;", 1);
        yield return Case("postfix", Counter, "C c=new(){Stored=1};int trace=0;int old=c[col:Mark(ref trace,1),row:Mark(ref trace,2)]++;return trace==12&&old==22&&c.Stored==2&&c.Calls==89?7:0;");
        yield return Case("prefix", Counter, "C c=new(){Stored=1};int result=++c[row:2,col:1];return result==23&&c.Stored==2&&c.Calls==89?7:0;");
        yield return Case("coalesce_missing", Nullable, "C c=new();int trace=0;int result=c[flag:Mark(ref trace,1)==1,row:Mark(ref trace,2)]??=Mark(ref trace,7);return trace==127&&c.Reads==1&&c.Writes==1?result:0;");
        yield return Case("coalesce_present", Nullable, "C c=new(){Stored=7};int trace=0;int result=c[flag:Mark(ref trace,1)==1,row:Mark(ref trace,2)]??=Crash();return trace==12&&c.Reads==1&&c.Writes==0?result:0;");
        yield return Case("coalesce_owner", "struct C{public Leaf? Stored;public Leaf? this[int row,bool flag]{get=>null;set=>Stored=value;}}", "C c=new();c[flag:true,row:2]??=new Leaf{Number=7};return ((Leaf)c.Stored).Number;", 1);
        yield return Case("initializer_order", "struct C{public int Stored;public int this[int row,int col]{set=>Stored=row*100+col*10+value;}}", "int trace=0;C c=new(){[col:Mark(ref trace,1),row:Mark(ref trace,2)]=Mark(ref trace,3)};return trace==123&&c.Stored==213?7:0;");
        yield return Case("init_readonly", "readonly struct C{public readonly int Stored;public int this[int row,int col]{init=>Stored=row+col+value;}}", "C c=new(){[col:2,row:1]=4};return c.Stored;");
        yield return Case("constructor_init", "struct C{public readonly int Stored;public int this[int row,int col]{init=>Stored=row+col+value;}public C(){this[col:2,row:1]=4;}}", "C c=new();return c.Stored;");
        yield return Case("generic_keys", "struct C<T>where T:unmanaged{public int Stored;public int this[T key,bool flag]{get=>flag?Stored:0;set=>Stored=value;}}", "C<int> c=new();c[flag:true,key:1]+=7;return c[flag:true,key:2];");
        yield return Case("generic_private", "struct C<T>{public int Stored;int this[int row,bool flag]{init=>Stored=value;}public static C<int> Make()=>new(){[flag:true,row:1]=7};}", "C<int> c=C<bool>.Make();return c.Stored;");
        yield return Case("interface_names", "interface I{int this[int first,int second]{get;}}struct C:I{public int this[int x,int y]=>x*10+y;}", "C c=new();int trace=0;int result=Read(ref c,ref trace);return trace==12&&result==21?7:0;", methods: "static int Read<T>(ref T c,ref int trace)where T:I=>c[second:Mark(ref trace,1),first:Mark(ref trace,2)];");
        yield return Case("generic_interface", "interface I<K>{int this[K key,int number]{get;}}struct C<K>:I<K>where K:unmanaged{public int this[K renamed,int value]=>value;}", "C<int> c=new();return Read<C<int>,int>(ref c,1);", methods: "static int Read<T,K>(ref T c,K key)where T:I<K>where K:unmanaged=>c[number:7,key:key];");
        yield return Case("ref_getter", "class C{public int Stored;public ref int this[int row,int col]=>ref Stored;}", "C c=new();ref int alias=ref c[col:2,row:1];alias=7;return c.Stored;", 1);
        yield return Case("readonly_ref_getter", "class C{public int Stored;[Sharpest.CompilerServices.ReadOnlyReceiver]public ref readonly int this[int row,int col]=>ref Stored;}", "C c=new(){Stored=7};ref readonly int alias=ref c[col:2,row:1];return alias;", 1);
        yield return Case("view_getter", "class C{public int[] Data;public Span<int> this[int start,int length]=>Data.AsSpan(start,length);}", "C c=new(){Data=new int[]{0}};Span<int> view=c[length:1,start:0];view[0]=7;return c.Data[0];", 2);
        yield return Case("conditional", "struct C{public readonly int this[int row,int col]=>row+col;}", "C? c=new C();return c?[3,4]??0;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Arguments_preserve_csharp_order_ownership_and_results(string name, string source, int allocations)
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
    [InlineData(Counter, "C c=new();return c[1];", "", "SHP1004")]
    [InlineData(Counter, "C c=new();c[1,2,3]=7;return 0;", "", "SHP1004")]
    [InlineData(Counter, "C c=new();return c[row:1,row:2];", "", "SHP3049")]
    [InlineData(Counter, "C c=new();return c[unknown:1,col:2];", "", "SHP3049")]
    [InlineData(Counter, "C c=new();return c[col:1,2];", "", "SHP3049")]
    [InlineData(Counter, "C c=new();return c[true,2];", "", "SHP1004")]
    [InlineData(Counter, "C c=new();int key=1;return c[ref key,2];", "", "SHP1004")]
    [InlineData(Counter, "return 0;", "static int Bad(in C c)=>c[row:1,col:2];", "SHP3006")]
    [InlineData(Counter, "C c=new();c[row:1,col:Replace(ref c)]=7;return 0;", "static int Replace(ref C c){c=new();return 0;}", "OWN2002")]
    [InlineData(Counter, "C[] data=new C[1];data[0][row:1,col:2]+=Replace(ref data);return 0;", "static int Replace(ref C[] data){data=new C[1];return 0;}", "OWN2002")]
    [InlineData("struct C{public int this[Leaf key,int row]{get=>0;set{}}}", "C c=new();c[new Leaf(),1]+=7;return 0;", "", "SHP3014")]
    [InlineData("struct C{public int? this[Leaf key,int row]{get=>null;set{}}}", "C c=new();c[new Leaf(),1]??=7;return 0;", "", "SHP3014")]
    [InlineData("struct C{public int this[ReadOnlySpan<int> key,bool flag]{get=>0;set{}}}", "C c=new();int[] data={7};c[data,true]++;return 0;", "", "SHP3014")]
    [InlineData("struct C{public int this[int row,bool flag]{init{}}}", "C c=new();c[1,true]=7;return 0;", "", "SHP3051")]
    [InlineData("struct C{public int this[Leaf key,int row]=>key.Number;}", "C c=new();Leaf key=new();_=c[key,1];return key.Number;", "", "OWN2001")]
    [InlineData("struct C{public ref int this[Leaf key,int row]=>ref key.Number;}", "return 0;", "", "SHP3010")]
    [InlineData("struct C{public ReadOnlySpan<int> this[ReadOnlySpan<int> key,bool flag]=>key;}", "C c=new();ReadOnlySpan<int> view=c[flag:true,key:new int[]{7}];return view[0];", "", "SHP3010")]
    [InlineData("struct C{public ReadOnlySpan<int> this[ReadOnlySpan<int> key,bool flag]=>key;}", "C c=new();int[] data={7};ReadOnlySpan<int> view=c[flag:true,key:data];data=new int[]{0};return view[0];", "", "OWN2002")]
    [InlineData("struct C{public int Length=>0;public int this[int row,int col]=>7;}", "C c=new();return c is []?7:0;", "", "SHP3055")]
    [InlineData("struct C{public int Length=>1;public int this[bool key]=>7;}", "C c=new();return c is [7]?7:0;", "", "SHP3055")]
    public void Invalid_arguments_and_updates_preserve_existing_boundaries(string types, string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct C{public int this[int a,int a]=>0;}", "SHP1003")]
    [InlineData("struct C{public int this[int a,int value]{set{}}}", "SHP0002")]
    [InlineData("struct C{public int this[int a,int b=0]=>0;}", "SHP0002")]
    [InlineData("struct C{public int this[params int[] indices]=>0;}", "SHP0002")]
    [InlineData("struct C{public int this[int a,int b]=>0;public int this[int x,int y]=>0;}", "SHP1003")]
    public void Invalid_declarations_are_diagnosed_when_unused(string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_indexers_preserve_source_order_and_failure(bool panic)
    {
        var source = panic ? Source(Counter, "C c=new();c[col:1,row:2]+=Crash();return 1;")
            : Source(Counter+"readonly struct I{public readonly int Stored;public int this[int row,int col]{init=>Stored=row+col+value;}}",
                "C c=new(){Stored=1};int trace=0;int result=c[col:Mark(ref trace,1),row:Mark(ref trace,2)]+=Mark(ref trace,3);I indexed=new(){[col:2,row:1]=4};return trace==123&&result==25&&c.Stored==4&&c.Calls==89?indexed.Stored:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "indexer.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
