using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PropertyCoalesceAssignmentTests
{
    private const string Counter = "struct C{public int Reads;public int Writes;public int? Stored;public int? Value{get{Reads++;return Stored;}set{Writes++;Stored=value;value=null;}}}";
    private const string Indexed = "struct I{public int Trace;public int? Stored;public int? this[int index]{get{Trace=Trace*10+2;return Stored;}set{Trace=Trace*10+4;Stored=value+index;}}}";
    private const string Owner = "class Leaf{public int Value;}struct C{public int Reads;public int Writes;public bool Present;public Leaf? Stored;public Leaf? Value{get{Reads++;return Present?new Leaf{Value=7}:null;}set{Writes++;Stored=value;}}}";
    private static string Source(string types, string body, string methods = "", string imports = "") =>
        "using System;"+imports+types+"static class Program{"+
        "static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+
        "static int Crash(){int zero=0;return 1/zero;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string types, string body, int allocations = 0, string methods = "", string imports = "") =>
        [name, Source(types, body, methods, imports), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("missing", Counter, "C c=new();int result=c.Value??=7;return c.Reads==1&&c.Writes==1&&c.Stored==7?result:0;");
        yield return Case("present_lazy", Counter, "C c=new(){Stored=7};int result=c.Value??=Crash();return c.Reads==1&&c.Writes==0?result:0;");
        yield return Case("nullable_rhs", Counter, "C c=new();int? rhs=7;var result=c.Value??=rhs;return c.Reads==1&&c.Writes==1?result??0:0;");
        yield return Case("nullable_present", Counter, "C c=new(){Stored=7};int? rhs=null;var result=c.Value??=rhs;return c.Reads==1&&c.Writes==0?result??0:0;");
        yield return Case("null_rhs", Counter, "C c=new();var result=c.Value??=null;return c.Reads==1&&c.Writes==1&&result is null&&c.Stored is null?7:0;");
        yield return Case("default_rhs", Counter, "C c=new();int result=c.Value??=default;return result==0&&c.Stored==0&&c.Writes==1?7:0;");
        yield return Case("setter_snapshot", "struct C{public int? Stored;public int? Value{get=>Stored;set{Stored=99;value=null;}}}", "C c=new();int result=c.Value??=7;return c.Stored==99?result:0;");
        yield return Case("receiver_index_order", Indexed, "I[] data=new I[1];int trace=0;int result=data[Mark(ref trace,1)-1][Mark(ref trace,3)]??=Mark(ref trace,5);return trace==135&&data[0].Trace==24&&data[0].Stored==8&&result==5?7:0;", 1);
        yield return Case("present_index_order", Indexed, "I[] data=new I[]{new(){Stored=7}};int trace=0;int result=data[Mark(ref trace,1)-1][Mark(ref trace,3)]??=Crash();return trace==13&&data[0].Trace==2&&data[0].Stored==7?result:0;", 1);
        yield return Case("class", "class C{public int? Stored;public int? Value{get=>Stored;set=>Stored=value;}}", "C c=new();return c.Value??=7;", 1);
        yield return Case("static", "static class C{public static int? Value{get=>null;set{if(value!=7){int zero=0;_=1/zero;}}}}", "return C.Value??=7;");
        yield return Case("static_import", "static class C{public static int? Value{get=>7;set{int zero=0;_=1/zero;}}}", "return Value??=Crash();", imports: "using static C;");
        yield return Case("generic_copy", "struct C<T> where T:unmanaged{public T? Stored;public T? Value{get=>Stored;set=>Stored=value;}}", "C<int> c=new();return c.Value??=7;");
        yield return Case("generic_private", "struct C<T>{public int? Stored;int? Value{get=>Stored;set=>Stored=value;}public void Fill(ref C<int> other){other.Value??=7;}}", "C<int> c=new();C<bool> helper=new();helper.Fill(ref c);return c.Stored??0;");
        yield return Case("generic_body", "struct C<T> where T:unmanaged{public int? Stored;public int? Value{get=>Stored;set=>Stored=value;}}", "return Fill(0);", methods: "static int Fill<T>(T unused)where T:unmanaged{C<T> c=new();return c.Value??=7;}");
        yield return Case("byte", "struct C{public byte? Stored;public byte? Value{get=>Stored;set=>Stored=value;}}", "C c=new();byte result=c.Value??=7;return result;");
        yield return Case("enum", "enum E:byte{Seven=7}struct C{public E? Stored;public E? Value{get=>Stored;set=>Stored=value;}}", "C c=new();E result=c.Value??=E.Seven;return (int)result;");
        yield return Case("copy_struct", "struct N{public int Number;}struct C{public N? Stored;public N? Value{get=>Stored;set=>Stored=value;}}", "C c=new();N result=c.Value??=new N{Number=7};return result.Number;");
        yield return Case("conditional_rhs", Counter, "C c=new();int trace=0;bool choose=c.Reads==0;int result=c.Value??=(choose?Mark(ref trace,7):Crash());return trace==7?result:0;");
        yield return Case("out_rhs", Counter, "C c=new();int x;int result=c.Value??=Fill(out x);return result;", methods: "static int Fill(out int x){x=7;return x;}");
        yield return Case("owner_missing", Owner, "C c=new();c.Value??=new Leaf{Value=7};return c.Reads==1&&c.Writes==1?((Leaf)c.Stored).Value:0;", 1);
        yield return Case("owner_present", Owner, "C c=new(){Present=true};c.Value??=Make();return c.Reads==1&&c.Writes==0&&c.Stored is null?7:0;", 1, "static Leaf Make(){_=Crash();return new Leaf();}");
        yield return Case("owner_move", Owner, "C c=new();Leaf rhs=new(){Value=7};c.Value??=rhs;return ((Leaf)c.Stored).Value;", 1);
        yield return Case("owner_nullable_rhs", Owner, "C c=new();Leaf? rhs=new Leaf{Value=7};c.Value??=rhs;return ((Leaf)c.Stored).Value;", 1);
        yield return Case("owner_null_rhs", Owner, "C c=new();c.Value??=null;return c.Reads==1&&c.Writes==1&&c.Stored is null?7:0;");
        yield return Case("owner_discard", Owner, "C c=new();_=(c.Value??=new Leaf{Value=7});return ((Leaf)c.Stored).Value;", 1);
        yield return Case("owner_void_arrow", Owner, "C c=new();Fill(ref c,new Leaf{Value=7});return ((Leaf)c.Stored).Value;", 1, "static void Fill(ref C c,Leaf item)=>c.Value??=item;");
        yield return Case("owner_setter_drop", "class Leaf{public int Value;}struct C{public int Writes;public Leaf? Value{get=>null;set{Writes++;}}}", "C c=new();c.Value??=new Leaf();return c.Writes==1?7:0;", 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Coalescing_matches_csharp_and_releases_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct C{public int? Value{set{}}}", "C c=new();c.Value??=7;return 0;", "", "SHP3003")]
    [InlineData("struct C{public int? Value{get=>null;private set{}}}", "C c=new();c.Value??=7;return 0;", "", "SHP1006")]
    [InlineData("struct C{public int Value{get=>0;set{}}}", "C c=new();c.Value??=7;return 0;", "", "SHP3029")]
    [InlineData(Counter, "C c=new();Fill(in c);return 0;", "static void Fill(in C c){c.Value??=7;}", "SHP3006")]
    [InlineData(Counter, "C c=new(){Stored=7};c.Value??=true;return 0;", "", "SHP1004")]
    [InlineData(Counter, "C c=new();int x;c.Value??=Fill(out x);return x;", "static int Fill(out int x){x=7;return x;}", "SHP2001")]
    [InlineData(Owner, "C c=new();Leaf value=c.Value??=new Leaf();return 0;", "", "SHP3014")]
    [InlineData(Owner, "C c=new();return (c.Value??=new Leaf()).Value;", "", "SHP3014")]
    [InlineData(Owner, "C c=new();return Read(c.Value??=new Leaf());", "static int Read(in Leaf item)=>item.Value;", "SHP3014")]
    [InlineData(Owner, "C c=new(){Present=true};Leaf rhs=new();c.Value??=rhs;return rhs.Value;", "", "OWN2001")]
    [InlineData("class C{public int? Value{get=>null;set{}}}", "C c=new();c.Value??=Replace(ref c);return 0;", "static int Replace(ref C c){c=new();return 7;}", "OWN2002")]
    [InlineData(Counter, "C[] data=new C[1];data[0].Value??=Replace(ref data);return 0;", "static int Replace(ref C[] data){data=new C[1];return 7;}", "OWN2002")]
    [InlineData(Counter, "C c=new();c.Value??=c.Value;return 0;", "", "OWN2002")]
    public void Invalid_updates_preserve_type_access_and_ownership_checks(string types, string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Missing_instance_receiver_is_diagnosed_in_unused_code()
    {
        var compilation = FrontendTests.Compile("struct C{public int? Value{get=>null;set{}}public static int Bad(){Value??=7;return 0;}}static class Program{static int Main()=>0;}");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP1004");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_coalescing_preserves_lazy_effects_and_failure(bool panic)
    {
        var source = panic ? Source(Counter, "C c=new();c.Value??=Crash();return 1;")
            : Source(Owner+Indexed, "C c=new();c.Value??=new Leaf{Value=7};C present=new(){Present=true};present.Value??=Make();"+
                "I indexed=new();int trace=0;int result=indexed[Mark(ref trace,1)]??=Mark(ref trace,2);"+
                "return c.Reads==1&&c.Writes==1&&present.Reads==1&&present.Writes==0&&indexed.Trace==24&&trace==12&&result==2&&indexed.Stored==3?((Leaf)c.Stored).Value:0;",
                "static Leaf Make(){_=Crash();return new Leaf();}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "coalesce.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
