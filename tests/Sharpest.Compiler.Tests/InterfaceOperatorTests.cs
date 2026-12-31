using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InterfaceOperatorTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Addition = "interface I<T>where T:I<T>{static abstract T operator +(T left,T right);}struct N:I<N>{public int Value;public static N operator +(N a,N b)=>new(){Value=a.Value+b.Value};}";
    private const string Add = "static T Add<T>(T a,T b)where T:I<T> =>a+b;";
    private const string View = "interface I<T>where T:I<T>{[return:BorrowedFrom(\"left\")]static abstract ReadOnlySpan<int> operator +(in T left,int ignored);}struct N:I<N>{public int[] Values;public static ReadOnlySpan<int> operator +(in N source,int ignored)=>source.Values;}";
    private static string Source(string types, string methods, string body) =>
        "using System;using Sharpest.CompilerServices;" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string methods, string body, int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("addition", Addition, Add, "return Add(new N(){Value=3},new N(){Value=4}).Value;");
        yield return Case("class_owned", Addition.Replace("struct N", "class N"), Add, "N result=Add(new N(){Value=3},new N(){Value=4});return result.Value;", 3);
        yield return Case("borrowed_inputs", "interface I<T>where T:I<T>{static abstract int operator +(in T left,in T right);}class N:I<N>{public int Value;public static int operator +(in N a,in N b)=>a.Value+b.Value;}", "static int Sum<T>(in T a,in T b)where T:I<T> =>a+b;", "N a=new(){Value=3};N b=new(){Value=4};return Sum(in a,in b)==a.Value+b.Value?7:0;", 2);
        yield return Case("unary", "interface I<T>where T:I<T>{static abstract int operator -(T value);static abstract int operator +(T value);static abstract int operator ~(T value);static abstract bool operator !(T value);}struct N:I<N>{public int Value;public static int operator -(N a)=>-a.Value;public static int operator +(N a)=>a.Value;public static int operator ~(N a)=>~a.Value;public static bool operator !(N a)=>a.Value==0;}", "static int Read<T>(T a)where T:unmanaged,I<T> =>-a==-7&&~a==-8&&!default(T)?+a:0;", "return Read(new N(){Value=7});");
        yield return Case("right_operand", "interface I<T>where T:I<T>{static abstract int operator +(int a,T b);}struct N:I<N>{public int Value;public static int operator +(int a,N b)=>a+b.Value;}", "static int Read<T>(T b)where T:I<T> =>3+b;", "return Read(new N(){Value=4});");
        yield return Case("overload_order", "interface I<T>where T:I<T>{static abstract int operator +(T a,byte b);static abstract int operator +(T a,int b);}struct N:I<N>{public static int operator +(N a,int b)=>b;public static int operator +(N a,byte b)=>0;}", "static int Read<T>(T a)where T:I<T> =>a+7;", "return Read(new N());");
        yield return Case("frozen_contract", "interface I<T>where T:I<T>{static abstract int operator +(T a,byte b);}struct N:I<N>{public static int operator +(N a,int b)=>0;public static int operator +(N a,byte b)=>b;}", "static int Read<T>(T a)where T:I<T> =>a+7;", "return Read(new N());");
        yield return Case("generic_owner", "interface I<T>where T:I<T>{static abstract T operator +(T a,T b);}struct N<V>:I<N<V>>{public V Value;public static N<V> operator +(N<V> a,N<V> b)=>new(){Value=b.Value};}", Add, "return Add(new N<int>(){Value=3},new N<int>(){Value=7}).Value;");
        yield return Case("generic_result", "interface I<T,V>where T:I<T,V>{static abstract V operator +(T a,V b);}struct N<V>:I<N<V>,V>{public static V operator +(N<V> a,V b)=>b;}", "static V Read<T,V>(T a,V b)where T:I<T,V> =>a+b;", "return Read(new N<int>(),7);");
        yield return Case("generic_frozen_contract", "interface I<T,V>where T:I<T,V>{static abstract int operator +(T a,V b);}struct N<V>:I<N<V>,V>{public static int operator +(N<V> a,int b)=>0;public static int operator +(N<V> a,V b)=>7;}", "static int Read<T,V>(T a,V b)where T:I<T,V> =>a+b;", "return Read(new N<int>(),7);");
        yield return Case("inheritance", Addition.Replace("struct N:I<N>", "interface J<T>:I<T>where T:J<T>{}struct N:J<N>"), Add.Replace("where T:I<T>", "where T:J<T>"), "return Add(new N(){Value=3},new N(){Value=4}).Value;");
        yield return Case("diamond", Addition.Replace("struct N:I<N>", "interface A<T>:I<T>where T:I<T>{}interface B<T>:I<T>where T:I<T>{}interface J<T>:A<T>,B<T>where T:I<T>{}struct N:J<N>"), Add.Replace("where T:I<T>", "where T:J<T>"), "return Add(new N(){Value=3},new N(){Value=4}).Value;");
        yield return Case("derived_contract", Addition.Replace("struct N:I<N>", "interface J<T>:I<T>where T:J<T>{static abstract T operator +(T a,T b);}struct N:J<N>"), Add.Replace("where T:I<T>", "where T:J<T>"), "return Add(new N(){Value=3},new N(){Value=4}).Value;");
        yield return Case("owner_method", Addition + "struct Holder<C>where C:I<C>{public C Sum<V>(C a,C b,V ignored)=>a+b;}", "", "Holder<N> holder=new();return holder.Sum(new N(){Value=3},new N(){Value=4},false).Value;");
        yield return Case("partially_specialized_owner", "interface I<T,V>where T:I<T,V>{static abstract int operator +(T a,V b);}struct A:I<A,B>{public static int operator +(A a,B b)=>7;}struct B:I<B,A>{public static int operator +(B a,A b)=>0;}struct Holder<V>{public int Read<T,U>(T a,U b)where T:I<T,U>where U:I<U,T> =>a+b;}", "", "Holder<int> holder=new();return holder.Read(new A(),new B());");
        yield return Case("local", Addition, "static T Sum<T>(T a,T b)where T:I<T>{static T Local(T x,T y)=>x+y;return Local(a,b);}", "return Sum(new N(){Value=3},new N(){Value=4}).Value;");
        yield return Case("generic_local", Addition, "static T Sum<T>(T a,T b)where T:I<T>{static T Local<V>(T x,T y,V ignored)=>x+y;return Local(a,b,false);}", "return Sum(new N(){Value=3},new N(){Value=4}).Value;");
        yield return Case("view_result", View, "static ReadOnlySpan<int> Read<T>(in T value)where T:I<T> =>value+0;", "N value=new(){Values=new[]{7}};var view=Read(in value);return view[0];", 1);
        yield return Case("static_view", "interface I<T>where T:I<T>{[return:BorrowedFrom]static abstract ReadOnlySpan<int> operator +(T a,int b);}struct N:I<N>{public static ReadOnlySpan<int> operator +(N a,int b)=>ReadOnlySpan<int>.Empty;}", "static ReadOnlySpan<int> Read<T>(T a)where T:I<T> =>a+0;", "return Read(new N()).Length+7;");
        yield return Case("tuple_paths", "interface I<T>where T:I<T>{static abstract bool operator ==(T a,T b);static abstract bool operator !=(T a,T b);}struct A:I<A>{public static bool operator ==(A a,A b)=>true;public static bool operator !=(A a,A b)=>false;}struct B:I<B>{public static bool operator ==(B a,B b)=>true;public static bool operator !=(B a,B b)=>false;}", "static int Read<T,U>(T a,U b)where T:unmanaged,I<T>where U:unmanaged,I<U> =>((a,0),b)==((a,0),b)?7:0;", "return Read(new A(),new B());");
        yield return Case("tuple_constant", "interface I<T>where T:I<T>{static abstract bool operator ==(T a,byte b);static abstract bool operator !=(T a,byte b);}struct N:I<N>{public static bool operator ==(N a,byte b)=>b==7;public static bool operator !=(N a,byte b)=>b!=7;}", "static int Read<T>(T a)where T:unmanaged,I<T> =>(a,0)==(7,0)?7:0;", "return Read(new N());");
        yield return Case("tuple_borrowed", "interface I<T>where T:I<T>{static abstract bool operator ==(in T a,in T b);static abstract bool operator !=(in T a,in T b);}class N:I<N>{public int Value;public static bool operator ==(in N a,in N b)=>a.Value==b.Value;public static bool operator !=(in N a,in N b)=>a.Value!=b.Value;}", "static bool Equal<T>(in T a,in T b)where T:I<T> =>(a,0)==(b,0);", "N a=new(){Value=7};N b=new(){Value=7};return Equal(in a,in b)?a.Value:0;", 2);
        yield return Case("comparison_result", "struct Answer{public int Value;}interface I<T>where T:I<T>{static abstract Answer operator ==(T a,T b);static abstract Answer operator !=(T a,T b);}struct N:I<N>{public static Answer operator ==(N a,N b)=>new(){Value=7};public static Answer operator !=(N a,N b)=>new(){Value=0};}", "static Answer Read<T>(T a,T b)where T:I<T> =>a==b;", "return Read(new N(),new N()).Value;");
        yield return Case("evaluate_once", Addition, Add + "static N Mark(ref int trace,int tag,int value){trace=trace*10+tag;return new(){Value=value};}static T Sum<T>(T a,T b)where T:I<T> =>a+b;", "int trace=0;N result=Sum(Mark(ref trace,1,3),Mark(ref trace,2,4));return trace==12?result.Value:0;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Contracts_match_csharp_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source + Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.DoesNotContain(compilation.Hir!.Types, type => type.IsInterface);
        Assert.DoesNotContain(compilation.Hir.Functions, function => function.Symbol.Id < 0);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("interface I<T>{static abstract T operator +(T a,T b);}", "SHP3064")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator +(T a,int b);}struct N{}struct Bad:I<N>{}", "SHP3038")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator +(T a,int b);}struct Bad<V>:I<V>{}", "SHP3038")]
    [InlineData("interface I<T>where T:I<T>{static T operator +(T a,T b);}", "SHP3064")]
    [InlineData("interface I<T>where T:I<T>{abstract T operator +(T a,T b);}", "SHP3064")]
    [InlineData("interface I<T>where T:I<T>{static abstract T operator +(T a,T b)=>a;}", "SHP3064")]
    [InlineData("interface I<T>where T:I<T>{private static abstract T operator +(T a,T b);}", "SHP0002")]
    [InlineData("interface I<T>where T:I<T>{static abstract T operator +(ref T a,T b);}", "SHP3064")]
    [InlineData("interface I<T>where T:I<T>{static abstract bool operator ==(T a,T b);}", "SHP3064")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator +(T a,int b);static abstract bool operator +(T a,int b);}", "SHP1003")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator +(T a,int b);}struct N:I<N>{}", "SHP3041")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator +(T a,int b);}struct N:I<N>{public static bool operator +(N a,int b)=>true;}", "SHP3041")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator +(in T a,int b);}struct N:I<N>{public static int operator +(N a,int b)=>b;}", "SHP3041")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator +(T a,int b);}struct N:I<N>{public static int operator -(N a,int b)=>b;}", "SHP3041")]
    [InlineData("interface I<T>where T:I<T>{static abstract ReadOnlySpan<int> operator +(in T a,int b);}", "SHP3040")]
    [InlineData("interface I<T>where T:I<T>{[BorrowedFrom(\"a\")]static abstract ReadOnlySpan<int> operator +(in T a,int b);}", "SHP3043")]
    [InlineData("interface I<T>where T:I<T>{[return:BorrowedFrom(\"this\")]static abstract ReadOnlySpan<int> operator +(in T a,int b);}", "SHP3043")]
    [InlineData("interface I<T>where T:I<T>{[return:BorrowedFrom(\"a\")]static abstract ReadOnlySpan<int> operator +(in T a,in T b);}struct N:I<N>{public int[] Values;public static ReadOnlySpan<int> operator +(in N a,in N b)=>b.Values;}", "SHP3044")]
    public void Invalid_unused_declarations_are_rejected(string types, string code) => Reject(Source(types, "", "return 0;"), code);

    [Theory]
    [InlineData("", "static int Bad<T>(T a)=>a+7;", "return 0;", "SHP1004")]
    [InlineData(Addition, "static T Bad<T>(T a,T b)where T:I<T>{T result=a+b;return a;}", "return 0;", "OWN2001")]
    [InlineData(Addition, "static int Bad<T>(T a,T b)where T:I<T>{a+=b;return 0;}", "return 0;", "SHP0002")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator +(T a,byte b);}", "static int Bad<T>(T a,int b)where T:I<T> =>a+b;", "return 0;", "SHP1004")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator +(T a,int b);}interface J<T>where T:J<T>{static abstract int operator +(T a,int b);}", "static int Bad<T>(T a)where T:I<T>,J<T> =>a+7;", "return 0;", "SHP3042")]
    [InlineData(View, "static ReadOnlySpan<int> Read<T>(in T a)where T:I<T> =>a+0;", "N value=new(){Values=new[]{7}};var view=Read(in value);value=new(){Values=new[]{3}};return view[0];", "OWN2002")]
    [InlineData("interface I<T>where T:I<T>{static abstract int operator ==(T a,T b);static abstract int operator !=(T a,T b);}", "static bool Bad<T>(T a,T b)where T:unmanaged,I<T> =>(a,0)==(b,0);", "return 0;", "SHP1004")]
    public void Invalid_calls_and_open_bodies_are_rejected(string types, string methods, string body, string code) =>
        Reject(Source(types, methods, body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Direct_and_constrained_operators_share_the_implementation()
    {
        var compilation = FrontendTests.Compile(Source(Addition, Add,
            "return (new N(){Value=1}+new N(){Value=2}).Value+Add(new N(){Value=1},new N(){Value=3}).Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var target = Assert.Single(compilation.Lir!.Functions, function => function.Symbol.Container == "N" && function.Symbol.SourceName.Contains("operator:"));
        Assert.Equal(2, compilation.Lir.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .OfType<LirCall>().Count(call => ReferenceEquals(call.Function, target.Symbol)));
        Assert.Equal(7, compilation.Interpret());
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "class_owned" or "view_result" or "tuple_paths")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_contracts(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
