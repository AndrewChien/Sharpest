using System.Reflection;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PropertyUpdateTests
{
    private const string Counter = "struct C{public int Stored;public int Value{get=>Stored;set{Stored=value;value=99;}}}";
    private const string Indexed = "struct C{public int Stored;public int Trace;public int this[int i]{get{Trace=Trace*10+2;return Stored+i;}set{Trace=Trace*10+4;Stored=value-i;}}}";
    private static string Source(string types, string body, string methods = "", string imports = "") =>
        "using System;"+imports+types+"static class Program{"+
        "static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string types, string body, int allocations = 0, string methods = "", string imports = "") =>
        [name, Source(types, body, methods, imports), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("compound", Counter, "C c=new(){Stored=3};int result=(c.Value+=4);return c.Stored==7?result:0;");
        yield return Case("prefix", Counter, "C c=new(){Stored=6};int result=++c.Value;return c.Stored==7?result:0;");
        yield return Case("postfix", Counter, "C c=new(){Stored=7};int result=c.Value++;return c.Stored==8?result:0;");
        yield return Case("decrement", Counter, "C c=new(){Stored=9};int old=c.Value--;int next=--c.Value;return old==9&&c.Stored==7?next:0;");
        yield return Case("class", "class C{public int Stored;public int Value{get=>Stored;set=>Stored=value;}}", "C c=new(){Stored=3};c.Value+=4;return c.Stored;", 1);
        yield return Case("receiver_once", Counter, "C[] data=new C[1];int trace=0;int old=data[Mark(ref trace,1)-1].Value++;return trace==1&&old==0&&data[0].Stored==1?7:0;", 1);
        yield return Case("index_once", Indexed, "C[] data=new C[1];int trace=0;int result=(data[Mark(ref trace,1)-1][Mark(ref trace,3)]+=Mark(ref trace,5));return trace==135&&data[0].Trace==24&&data[0].Stored==5&&result==8?7:0;", 1);
        yield return Case("getter_snapshot", "struct C{public int Stored;public int Value{get{Stored++;return Stored;}set=>Stored=value;}}", "C c=new(){Stored=2};c.Value+=c.Stored+1;return c.Stored;");
        yield return Case("getter_once", "struct C{public int Gets;public int Sets;public int Stored;public int Value{get{Gets++;return Stored;}set{Sets++;Stored=value;}}}", "C c=new(){Stored=3};int result=(c.Value+=4);return c.Gets==1&&c.Sets==1&&c.Stored==7?result:0;");
        yield return Case("static", "static class C{public static int Value{get=>3;set{if(value!=7){int zero=value-value;_=1/zero;}}}}", "return C.Value+=4;");
        yield return Case("static_import", "static class C{public static int Value{get=>6;set{value=99;}}}", "return ++Value;", imports: "using static C;");
        yield return Case("generic_copy", "struct C<T> where T:unmanaged{public T Stored;public T Value{get=>Stored;set=>Stored=value;}}", "C<int> c=new(){Stored=3};c.Value+=4;return c.Stored;");
        yield return Case("generic_private", "struct C<T>{public int Stored;int Value{get=>Stored;set=>Stored=value;}public void Add(ref C<int> other){other.Value+=4;}}", "C<int> c=new(){Stored=3};C<bool> other=new();other.Add(ref c);return c.Stored;");
        yield return Case("generic_body", "struct C<T> where T:unmanaged{public int Stored;public int Value{get=>Stored;set=>Stored=value;}}", "return Add(0);", methods: "static int Add<T>(T unused)where T:unmanaged{C<T> c=new(){Stored=3};c.Value+=4;return c.Stored;}");
        yield return Case("conditional_rhs", Counter, "C c=new(){Stored=3};int trace=0;bool flag=c.Stored==3;c.Value+=flag?Mark(ref trace,4):Mark(ref trace,1);return trace==4?c.Stored:0;");
        yield return Case("narrow", "struct C{public byte Stored;public byte Value{get=>Stored;set=>Stored=value;}}", "C c=new(){Stored=255};int old=c.Value++;c.Value+=7;return old==255&&c.Stored==7?7:0;");
        yield return Case("shift", Counter, "C c=new(){Stored=-1};c.Value>>>=30;c.Value<<=1;c.Value|=1;return c.Stored;");
        yield return Case("enum", "enum E:byte{Zero=0,Seven=7}struct C{public E Stored;public E Value{get=>Stored;set=>Stored=value;}}", "C c=new();c.Value+=6;E old=c.Value++;return old==(E)6?(int)c.Stored:0;");
        yield return Case("nullable", "struct C{public int? Stored;public int? Value{get=>Stored;set=>Stored=value;}}", "C c=new(){Stored=3};int? before=c.Value++;int? after=(c.Value+=3);return before==3&&after==7?(c.Stored??0):0;");
        yield return Case("nullable_empty_rhs", "struct C{public int? Stored;public int? Value{get=>Stored;set=>Stored=value;}}", "C c=new();int trace=0;int? saved=(c.Value+=Mark(ref trace,7));return !saved.HasValue&&!c.Stored.HasValue?trace:0;");
        yield return Case("user_operators", "struct N{public int Number;public static N operator +(N a,int b)=>new(){Number=a.Number+b};public static N operator ++(N a)=>new(){Number=a.Number+1};}struct C{public N Stored;public N Value{get=>Stored;set=>Stored=value;}}", "C c=new(){Stored=new(){Number=2}};N sum=(c.Value+=4);N old=c.Value++;N next=++c.Value;return sum.Number==6&&old.Number==6&&next.Number==8?old.Number+1:0;");
        yield return Case("for_discard", Counter, "C c=new();for(c.Value=0;c.Stored<7;c.Value++){}_=c.Value+=0;return c.Stored;");
        yield return Case("ref_receiver", Counter, "C c=new(){Stored=3};Add(ref c);return c.Stored;", methods: "static void Add(ref C c)=>c.Value+=4;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Updates_match_csharp_order_snapshots_and_resources(string name, string source, int allocations)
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
    [InlineData("struct C{public int Value{set{}}}", "C c=new();c.Value+=1;return 0;", "", "SHP3003")]
    [InlineData("struct C{public int Value{set{}}}", "C c=new();c.Value++;return 0;", "", "SHP3003")]
    [InlineData("struct C{public int Value{get=>0;private set{}}}", "C c=new();c.Value+=1;return 0;", "", "SHP1006")]
    [InlineData(Counter, "C c=new();Add(in c);return 0;", "static void Add(in C c){c.Value++;}", "SHP3006")]
    [InlineData("class C{public int Value{get=>1;set{}}}", "C c=new();c.Value+=Replace(ref c);return 0;", "static int Replace(ref C c){c=new();return 1;}", "OWN2002")]
    [InlineData(Counter, "C[] data=new C[1];data[0].Value+=Replace(ref data);return 0;", "static int Replace(ref C[] data){data=new C[1];return 1;}", "OWN2002")]
    [InlineData(Counter, "C c=new(){Stored=1};c.Value+=c.Value;return 0;", "", "OWN2002")]
    [InlineData("struct C{public string Value{get=>\"a\";set{}}}", "C c=new();c.Value+=\"b\";return 0;", "", "SHP0002")]
    public void Updates_preserve_access_and_address_protection(string types, string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory] [InlineData("Value+=1")] [InlineData("Value++")]
    public void Missing_instance_receiver_is_a_diagnostic(string update)
    {
        var source = "struct C{public int Value{get=>0;set{}}public static int Bad(){"+update+";return 0;}}static class Program{static int Main()=>0;}";
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP1004");
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Checked_overflow_and_division_by_zero_preserve_failure_boundaries(bool increment)
    {
        var source = Source(Counter, increment ? "C c=new(){Stored=2147483647};checked{c.Value++;}return 1;"
            : "C c=new(){Stored=7};int zero=0;c.Value/=zero;return 1;");
        var error = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.True(error.InnerException is DivideByZeroException or OverflowException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_updates_keep_results_and_panic(bool panic)
    {
        var source = panic ? Source(Counter, "C c=new(){Stored=2147483647};checked{c.Value++;}return 1;")
            : Source(Counter+"struct Box{public int Stored;public int this[int index]{get=>Stored+index;set=>Stored=value-index;}}",
                "C c=new(){Stored=3};int sum=(c.Value+=4);int old=c.Value++;Box[] data=new Box[1];int trace=0;"+
                "int result=(data[Mark(ref trace,1)-1][Mark(ref trace,2)]+=Mark(ref trace,3));"+
                "return sum==7&&old==7&&c.Stored==8&&trace==123&&result==5&&data[0].Stored==3?7:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "update.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
