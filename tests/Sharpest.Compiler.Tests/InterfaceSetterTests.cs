using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InterfaceSetterTests
{
    private const string Attributes = """
        namespace Sharpest.CompilerServices {
            public sealed class ReadOnlyReceiverAttribute:System.Attribute {}
            public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute {}
        }
        """;
    private const string Counter = "interface I{int Value{get;set;}}struct C:I{public int Stored;public int Calls;public int Value{get{Calls=Calls*10+8;return Stored;}set{Calls=Calls*10+9;Stored=value;value=99;}}}";
    private const string Indexed = "interface I{int this[bool flag]{get;set;}int this[int row,int col]{get;set;}}struct C:I{public int Stored;public int Calls;public int this[int x,int y]{get{Calls=Calls*10+8;return Stored+x*10+y;}set{Calls=Calls*10+9;Stored=value-x*10-y;}}public int this[bool renamed]{get=>0;set=>Stored=0;}}";
    private static string Source(string types, string methods, string body) =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Number;}"+types+"static class Program{"+
        "static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+
        "static int Crash(){int zero=0;return 1/zero;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string types, string methods, string body, int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("computed", Counter, "static int Write<T>(ref T c)where T:I=>c.Value=7;", "C c=new();int result=Write(ref c);return result==7&&c.Calls==9?c.Stored:0;");
        yield return Case("compound", Counter, "static int Add<T>(ref T c)where T:I=>c.Value+=4;", "C c=new(){Stored=3};int result=Add(ref c);return result==7&&c.Calls==89?c.Stored:0;");
        yield return Case("postfix", Counter, "static int Next<T>(ref T c)where T:I=>c.Value++;", "C c=new(){Stored=7};int result=Next(ref c);return c.Stored==8&&c.Calls==89?result:0;");
        yield return Case("prefix", Counter, "static int Next<T>(ref T c)where T:I=>++c.Value;", "C c=new(){Stored=6};int result=Next(ref c);return c.Stored==7&&c.Calls==89?result:0;");
        yield return Case("class_auto", "interface I{int Value{get;set;}}class C:I{public int Value{get;set;}}", "static int Add<T>(ref T c)where T:I=>c.Value+=4;", "C c=new(){Value=3};return Add(ref c)==7?c.Value:0;", 1);
        yield return Case("struct_auto", "interface I{int Value{get;set;}}struct C:I{public int Value{get;set;}}", "static int Add<T>(ref T c)where T:I=>c.Value+=4;", "C c=new(){Value=3};return Add(ref c)==7?c.Value:0;");
        yield return Case("set_only", "interface I{int Value{set;}}struct C:I{public int Stored;public int Value{set=>Stored=value;}}", "static void Write<T>(ref T c)where T:I{c.Value=7;}", "C c=new();Write(ref c);return c.Stored;");
        yield return Case("set_only_auto", "interface I{int Value{set;}}struct C:I{public int Value{get;set;}}", "static void Write<T>(ref T c)where T:I{c.Value=7;}", "C c=new();Write(ref c);return c.Value;");
        yield return Case("owned_setter", "interface I{Leaf Value{set;}}struct C:I{public Leaf? Stored;public Leaf Value{set=>Stored=value;}}", "static void Write<T>(ref T c,Leaf value)where T:I{c.Value=value;}", "C c=new();Write(ref c,new Leaf{Number=7});return ((Leaf)c.Stored).Number;", 1);
        yield return Case("owned_auto_overwrite", "interface I{Leaf Value{set;}}class C:I{public Leaf Value{get;set;}}", "static void Write<T>(ref T c,Leaf value)where T:I{c.Value=value;}", "C c=new(){Value=new Leaf()};Write(ref c,new Leaf{Number=7});return c.Value.Number;", 3);
        yield return Case("generic_auto", "interface I<V>{V Value{get;set;}}struct C<V>:I<V>where V:unmanaged{public V Value{get;set;}}", "static V Write<T,V>(ref T c,V value)where T:I<V>where V:unmanaged=>c.Value=value;", "C<int> c=new();return Write<C<int>,int>(ref c,7)==7?c.Value:0;");
        yield return Case("generic_owned_auto", "interface I<V>{V Value{set;}}class C<V>:I<V>{public V Value{get;set;}}", "static void Write<T,V>(ref T c,V value)where T:I<V>{c.Value=value;}", "C<Leaf> c=new(){Value=new Leaf()};Write<C<Leaf>,Leaf>(ref c,new Leaf{Number=7});return c.Value.Number;", 3);
        yield return Case("generic_computed", "interface I<V>{V Value{get;set;}}struct C<V>:I<V>where V:unmanaged{public V Stored;public V Value{get=>Stored;set=>Stored=value;}}", "static V Write<T,V>(ref T c,V value)where T:I<V>where V:unmanaged=>c.Value=value;", "C<int> c=new();return Write<C<int>,int>(ref c,7)==7?c.Stored:0;");
        yield return Case("generic_owner", Counter+"struct Box<T>where T:I{public T Item;public void Write(){Item.Value=7;}}", "", "Box<C> box=new();box.Write();return box.Item.Stored;");
        yield return Case("diamond", "interface I{int Value{get;set;}}interface A:I{}interface B:I{}interface J:A,B{}struct C:J{public int Value{get;set;}}", "static void Write<T>(ref T c)where T:J{c.Value=7;}", "C c=new();Write(ref c);return c.Value;");
        yield return Case("derived_setter", "interface I{int Value{get;}}interface J:I{new int Value{get;set;}}struct C:J{public int Value{get;set;}}", "static int Write<T>(ref T c)where T:J=>c.Value=7;", "C c=new();return Write(ref c);");
        yield return Case("coalesce_present", "interface I{int? Value{get;set;}}struct C:I{public int Calls;public int? Value{get{Calls++;return 7;}set=>Calls=0;}}", "static int Read<T>(ref T c)where T:I=>c.Value??=Crash();", "C c=new();int result=Read(ref c);return c.Calls==1?result:0;");
        yield return Case("coalesce_missing", "interface I{int? Value{get;set;}}struct C:I{public int Calls;public int? Stored;public int? Value{get{Calls=Calls*10+8;return Stored;}set{Calls=Calls*10+9;Stored=value;}}}", "static int Read<T>(ref T c)where T:I=>c.Value??=7;", "C c=new();int result=Read(ref c);return c.Calls==89&&c.Stored==7?result:0;");
        yield return Case("coalesce_auto", "interface I{int? Value{get;set;}}struct C:I{public int? Value{get;set;}}", "static int Read<T>(ref T c)where T:I=>c.Value??=7;", "C c=new();return Read(ref c);");
        yield return Case("coalesce_owned", "interface I{Leaf? Value{get;set;}}struct C:I{public Leaf? Stored;public Leaf? Value{get=>null;set=>Stored=value;}}", "static void Write<T>(ref T c)where T:I{c.Value??=new Leaf{Number=7};}", "C c=new();Write(ref c);return ((Leaf)c.Stored).Number;", 1);
        yield return Case("indexed_source_order", Indexed, "static int Add<T>(ref T c,ref int trace)where T:I=>c[col:Mark(ref trace,1),row:Mark(ref trace,2)]+=Mark(ref trace,3);", "C c=new(){Stored=1};int trace=0;int result=Add(ref c,ref trace);return trace==123&&result==25&&c.Calls==89&&c.Stored==4?7:0;");
        yield return Case("indexed_write", Indexed, "static int Write<T>(ref T c,ref int trace)where T:I=>c[col:Mark(ref trace,1),row:Mark(ref trace,2)]=Mark(ref trace,7);", "C c=new();int trace=0;int result=Write(ref c,ref trace);return trace==127&&result==7&&c.Calls==9?7:0;");
        yield return Case("indexed_set_only", "interface I{int this[int key]{set;}int this[bool flag]{get;}}struct C:I{public int Stored;public int this[bool flag]=>0;public int this[int renamed]{set=>Stored=value;}}", "static void Write<T>(ref T c)where T:I{c[1]=7;}", "C c=new();Write(ref c);return c.Stored;");
        yield return Case("indexed_owned_keys", "interface I{Leaf this[Leaf key]{set;}}struct C:I{public Leaf? Stored;public Leaf this[Leaf renamed]{set=>Stored=value;}}", "static void Write<T>(ref T c)where T:I{c[new Leaf()]=new Leaf{Number=7};}", "C c=new();Write(ref c);return ((Leaf)c.Stored).Number;", 2);
        yield return Case("indexed_extra_overload", "interface I{int this[short key]{get;set;}}struct C:I{public int Stored;public int this[int key]{get=>0;set=>Stored=0;}public int this[short renamed]{get=>Stored;set=>Stored=value;}}", "static int Add<T>(ref T c)where T:I=>c[1]+=7;", "C c=new();return Add(ref c)==7?c.Stored:0;");
        yield return Case("indexed_generic_collision", "interface I<K>{int this[K key]{get;set;}int this[int key]{get;set;}}struct C<K>:I<K>where K:unmanaged{public int Stored;public int this[int renamed]{get=>0;set=>Stored=0;}public int this[K renamed]{get=>Stored;set=>Stored=value;}}", "static int Add<T,K>(ref T c,K key)where T:I<K>where K:unmanaged=>c[key]+=7;", "C<int> c=new();return Add<C<int>,int>(ref c,1)==7?c.Stored:0;");
        yield return Case("array_receiver_once", Counter, "static int Add<T>(ref T[] data,ref int trace)where T:I=>data[Mark(ref trace,1)-1].Value+=Mark(ref trace,7);", "C[] data=new C[1];int trace=0;int result=Add(ref data,ref trace);return trace==17&&data[0].Stored==7&&data[0].Calls==89?result:0;", 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Interface_writes_match_csharp_and_release_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.DoesNotContain(compilation.Hir!.Functions, function => function.Symbol.Id < 0);
        Assert.DoesNotContain(compilation.Hir.Types, type => type.IsInterface);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("interface I{int Value{set;}}struct C:I{public int Value;}", "SHP3041")]
    [InlineData("interface I{int Value{set;}}struct C:I{public int Value=>0;}", "SHP3041")]
    [InlineData("interface I{int Value{set;}}struct C:I{public int Value{get;init;}}", "SHP3041")]
    [InlineData("interface I{int Value{set;}}struct C:I{public int Value{get;private set;}}", "SHP3041")]
    [InlineData("interface I{int Value{set;}}struct C:I{public int Value{get;internal set;}}", "SHP3041")]
    [InlineData("interface I{int Value{set;}}struct C:I{public int Value{get=>0;private set{}}}", "SHP3041")]
    [InlineData("interface I{int Value{set;}}struct C:I{public int Value{get=>0;internal set{}}}", "SHP3041")]
    [InlineData("interface I{int Value{set;}}struct C:I{public int Value{init{}}}", "SHP3041")]
    [InlineData("interface I{int Value{set;}}struct C:I{public bool Value{set{}}}", "SHP3041")]
    [InlineData("interface I{int Value{set;}}struct C:I{public static int Value{set{}}}", "SHP3041")]
    [InlineData("interface I{int this[int key]{set;}}struct C:I{public int this[int key]=>0;}", "SHP3041")]
    [InlineData("interface I{int this[int key]{set;}}struct C:I{public int this[int key]{init{}}}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{get;init;}}", "SHP0002")]
    [InlineData("interface I{static abstract int Value{get;set;}}", "SHP0002")]
    [InlineData("interface I{int Value{get;private set;}}", "SHP0002")]
    [InlineData("interface I{int Value{set{}}}", "SHP0002")]
    [InlineData("interface I{ref int Value{get;set;}}", "SHP0002")]
    [InlineData("interface I{ReadOnlySpan<int> Value{set;}}", "SHP3013")]
    [InlineData("interface I{Leaf Value{get;set;}}class C:I{public Leaf Value{get;set;}}", "SHP3041")]
    [InlineData("interface I{[ReadOnlyReceiver]int Value{get;set;}}", "SHP0002")]
    public void Unused_implementations_require_a_public_matching_setter(string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, "", "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("interface I{int Value{get;set;}}", "static void Bad<T>(in T c)where T:I{c.Value=7;}", "SHP3006")]
    [InlineData("interface I{int Value{set;}}", "static int Bad<T>(ref T c)where T:I=>c.Value;", "SHP3003")]
    [InlineData("interface I{int Value{set;}}", "static int Bad<T>(ref T c)where T:I=>c.Value+=7;", "SHP3003")]
    [InlineData("interface I{int Value{get;}}", "static void Bad<T>(ref T c)where T:I{c.Value=7;}", "SHP3004")]
    [InlineData("interface I{int Value{get;set;}}interface J:I{new int Value{get;}}", "static void Bad<T>(ref T c)where T:J{c.Value=7;}", "SHP3004")]
    [InlineData("interface I{int Value{get;set;}}interface J:I{new int Value{set;}}", "static int Bad<T>(ref T c)where T:J=>c.Value;", "SHP3003")]
    [InlineData("interface I{int Value{get;}}interface J{int Value{set;}}", "static void Bad<T>(ref T c)where T:I,J{c.Value=7;}", "SHP3042")]
    [InlineData("interface I{int this[int key]{get;}int this[short key]{set;}}", "static void Bad<T>(ref T c)where T:I{c[1]=7;}", "SHP3004")]
    [InlineData("interface I{int this[int key]{set;}int this[short key]{get;}}", "static int Bad<T>(ref T c)where T:I=>c[1];", "SHP3003")]
    [InlineData("interface I{int this[int key]{set;}int this[short key]{get;set;}}", "static int Bad<T>(ref T c)where T:I=>c[1]+=7;", "SHP3003")]
    [InlineData("interface I{int this[Leaf key]{get;set;}}", "static void Bad<T>(ref T c)where T:I{c[new Leaf()]+=7;}", "SHP3014")]
    [InlineData("interface I{int this[int row,int col]{get;set;}}", "static void Bad<T>(in T c)where T:I{c[row:1,col:2]=7;}", "SHP3006")]
    [InlineData("interface I{Leaf Value{set;}}", "static void Bad<T>(ref T c,Leaf value)where T:I{c.Value=value;_=value.Number;}", "OWN2001")]
    [InlineData("interface I{Leaf Value{set;}}", "static Leaf Bad<T>(ref T c)where T:I=>c.Value=new Leaf();", "SHP3014")]
    [InlineData("interface I{int Value{get;set;}}", "static void Bad<T>(ref T c)where T:I{c.Value=Replace(ref c);}static int Replace<T>(ref T c)=>7;", "OWN2002")]
    [InlineData("interface I{}", "static void Bad<T>(ref T c)where T:I{c[0]=7;}", "SHP3012")]
    [InlineData("interface I{Leaf? Value{get;set;}}", "static Leaf Bad<T>(ref T c)where T:I=>c.Value??=new Leaf();", "SHP3014")]
    public void Open_bodies_keep_accessor_ownership_and_receiver_boundaries(string types, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, methods, "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_interface_updates_preserve_order_and_failure(bool panic)
    {
        var source = Source(Indexed, "static int Add<T>(ref T c,ref int trace)where T:I=>c[col:Mark(ref trace,1),row:Mark(ref trace,2)]+="+(panic?"Crash()":"Mark(ref trace,3)")+";",
            "C c=new(){Stored=1};int trace=0;int result=Add(ref c,ref trace);return trace==123&&result==25&&c.Stored==4&&c.Calls==89?7:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "interface-setter.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
