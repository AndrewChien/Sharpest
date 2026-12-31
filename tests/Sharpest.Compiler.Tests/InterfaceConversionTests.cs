using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InterfaceConversionTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string From = "interface I<T>where T:I<T>{static abstract implicit operator T(int value);}struct N:I<N>{public int Value;public static implicit operator N(int value)=>new(){Value=value};}";
    private const string Make = "static T Make<T>(int value)where T:I<T> =>value;";
    private const string View = "interface I<T>where T:I<T>{[return:BorrowedFrom(\"value\")]static abstract implicit operator ReadOnlySpan<int>(in T value);}struct N:I<N>{public int[] Values;public static implicit operator ReadOnlySpan<int>(in N source)=>source.Values;}";
    private static string Source(string types, string methods, string body) =>
        "using System;using Sharpest.CompilerServices;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string methods, string body, int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        const string Scalar = "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;public static implicit operator bool(N value)=>true;public static int operator +(N value,int right)=>0;public static int operator checked +(N value,int right)=>0;public static int operator >>(N value,int right)=>0;public static bool operator ==(N value,int right)=>false;public static bool operator !=(N value,int right)=>true;}";
        yield return Case("predefined_add_frozen", Scalar, "static int Read<T>(T value)where T:I<T> =>value+0;", "return Read(new N());");
        yield return Case("predefined_checked_frozen", Scalar, "static int Read<T>(T value)where T:I<T> =>checked(value+0);", "return Read(new N());");
        yield return Case("predefined_shift_frozen", Scalar, "static int Read<T>(T value)where T:I<T> =>value>>0;", "return Read(new N());");
        yield return Case("predefined_equality_frozen", Scalar, "static int Read<T>(T value)where T:I<T> =>value==7?7:0;", "return Read(new N());");
        yield return Case("predefined_bitwise_type_frozen", Scalar, "static int Read<T>(T a,T b)where T:I<T> =>a&b;", "return Read(new N(),new N());");
        const string Mixed = Scalar + "interface J<T>where T:J<T>{static abstract bool operator ==(T value,int right);static abstract bool operator !=(T value,int right);}struct M:J<M>{public static bool operator ==(M value,int right)=>true;public static bool operator !=(M value,int right)=>false;}";
        yield return Case("predefined_tuple_then_user", Mixed, "static int Read<T,U>(T a,U b)where T:unmanaged,I<T>where U:unmanaged,J<U> =>(a,b)==(7,7)?7:0;", "return Read(new N(),new M());");
        yield return Case("predefined_tuple_after_user", Mixed, "static int Read<T,U>(T a,U b)where T:unmanaged,I<T>where U:unmanaged,J<U> =>(b,a)==(7,7)?7:0;", "return Read(new N(),new M());");
        yield return Case("predefined_nested_nullable_tuple", Mixed, "static int Read<T,U>(T a,U b)where T:unmanaged,I<T>where U:unmanaged,J<U> =>((a,(int?)7),b)==((7,7),7)?7:0;", "return Read(new N(),new M());");
        yield return Case("implicit_target", From, Make, "return Make<N>(7).Value;");
        yield return Case("method_argument", From, "static T Make<T>(int value)where T:I<T> =>Take<T>(value);static V Take<V>(V value)=>value;", "return Make<N>(7).Value;");
        yield return Case("constructor_argument", From + "struct Box<T>{public T Value;public Box(T value){Value=value;}}", "static Box<T> Make<T>(int value)where T:I<T> =>new(value);", "return Make<N>(7).Value.Value;");
        yield return Case("class_candidates_first", "interface I<T>where T:I<T>{static abstract implicit operator Box<T>(T value);}struct N:I<N>{public static implicit operator Box<N>(N value)=>new(){Value=0};}struct Box<T>{public int Value;public static implicit operator Box<T>(T value)=>new(){Value=7};}", "static Box<T> Make<T>(T value)where T:I<T> =>value;", "return Make(new N()).Value;");
        yield return Case("frozen_identity_target", "interface I<T,V>where T:I<T,V>{static abstract implicit operator T(V value);}struct N<V>:I<N<V>,N<int>>{public int Value;public static implicit operator N<V>(N<int> value)=>new(){Value=7};}", "static T Make<T,V>(V value)where T:I<T,V> =>value;", "return Make<N<int>,N<int>>(new(){Value=0}).Value;");
        yield return Case("frozen_identity_source", "interface I<T>where T:I<T>{static abstract implicit operator N<int>(T value);}struct N<V>:I<N<V>>{public int Value;public static implicit operator N<int>(N<V> value)=>new(){Value=7};}", "static N<int> Read<T>(T value)where T:I<T> =>value;", "return Read(new N<int>(){Value=0}).Value;");
        yield return Case("partially_specialized_owner", "interface I<T,V>where T:I<T,V>{static abstract implicit operator T(V value);}struct A:I<A,B>{public int Value;public static implicit operator A(B value)=>new(){Value=7};}struct B:I<B,A>{public static implicit operator B(A value)=>new();}struct Holder<V>{public T Read<T,U>(U value)where T:I<T,U>where U:I<U,T> =>value;}", "", "Holder<int> holder=new();return holder.Read<A,B>(new()).Value;");
        yield return Case("inherited_source", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}interface J<T>:I<T>where T:J<T>{}struct N:J<N>{public static implicit operator int(N value)=>7;}", "static int Read<T>(T value)where T:J<T> =>value;", "return Read(new N());");
        yield return Case("derived_candidates", "interface I<T>where T:I<T>{static abstract implicit operator T(int value);}interface J<T>:I<T>where T:J<T>{static abstract implicit operator T(byte value);}struct N:J<N>{public int Value;public static implicit operator N(int value)=>new(){Value=0};public static implicit operator N(byte value)=>new(){Value=value};}", "static T Make<T>(byte value)where T:J<T> =>value;", "return Make<N>(7).Value;");
        yield return Case("nullable_declared", "interface I<T>where T:struct,I<T>{static abstract implicit operator int(T? value);}struct N:I<N>{public static implicit operator int(N? value)=>7;}", "static int Read<T>(T? value)where T:struct,I<T> =>value;", "return Read<N>(null);");
        yield return Case("tuple_existing_paths", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct A:I<A>{public static implicit operator int(A value)=>3;}struct B:I<B>{public static implicit operator int(B value)=>4;}", "static int Read<T,U>((T,U) values)where T:I<T>where U:I<U>{(int,int) pair=values;return pair.Item1+pair.Item2;}", "return Read((new A(),new B()));");
        yield return Case("deconstruct_assignment", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct A:I<A>{public static implicit operator int(A value)=>3;}struct B:I<B>{public static implicit operator int(B value)=>4;}", "static int Read<T,U>((T,U) values)where T:I<T>where U:I<U>{int first=0;int second=0;(first,second)=values;return first+second;}", "return Read((new A(),new B()));");
        yield return Case("explicit_implicit", From, Make.Replace("=>value", "=>(T)value"), "return Make<N>(7).Value;");
        yield return Case("explicit_target", From.Replace("implicit", "explicit"), Make.Replace("=>value", "=>(T)value"), "return Make<N>(7).Value;");
        yield return Case("implicit_source", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public int Value;public static implicit operator int(N value)=>value.Value;}", "static int Read<T>(T value)where T:I<T> =>value;", "return Read(new N(){Value=7});");
        yield return Case("explicit_source", "interface I<T>where T:I<T>{static abstract explicit operator int(T value);}struct N:I<N>{public int Value;public static explicit operator int(N value)=>value.Value;}", "static int Read<T>(T value)where T:I<T> =>(int)value;", "return Read(new N(){Value=7});");
        yield return Case("readonly_record", From.Replace("struct N:I<N>{public int Value;", "readonly record struct N(int Value):I<N>{").Replace("new(){Value=value}", "new(value)"), Make, "return Make<N>(7).Value;");
        yield return Case("class_owned", From.Replace("struct N", "class N"), Make, "return Make<N>(7).Value;", 1);
        yield return Case("owned_input", "interface I<T>where T:I<T>{static abstract explicit operator int(T value);}class N:I<N>{public int Value;public static explicit operator int(N value)=>value.Value;}", "static int Read<T>(T value)where T:I<T> =>(int)value;", "return Read(new N(){Value=7});", 1);
        yield return Case("in_input", "interface I<T>where T:I<T>{static abstract explicit operator int(in T value);}class N:I<N>{public int Value;public static explicit operator int(in N source)=>source.Value;}", "static int Read<T>(in T value)where T:I<T> =>(int)value;", "N value=new(){Value=7};return Read(in value)==7?value.Value:0;", 1);
        yield return Case("pre_widen", From, Make.Replace("int value", "byte value"), "return Make<N>(7).Value;");
        yield return Case("post_widen_frozen", "interface I<T>where T:I<T>{static abstract implicit operator byte(T value);}struct N:I<N>{public static implicit operator int(N value)=>0;public static implicit operator byte(N value)=>7;}", "static int Read<T>(T value)where T:I<T> =>value;", "return Read(new N());");
        yield return Case("explicit_pre_narrow", From.Replace("implicit", "explicit").Replace("int value", "byte value"), Make.Replace("=>value", "=>(T)value"), "return Make<N>(263).Value;");
        yield return Case("explicit_post_narrow", "interface I<T>where T:I<T>{static abstract explicit operator int(T value);}struct N:I<N>{public static explicit operator int(N value)=>263;}", "static int Read<T>(T value)where T:I<T> =>(byte)value;", "return Read(new N());");
        yield return Case("overload_argument", From, Make + "static int Read<T>(T ignored)where T:I<T> =>Pick(7);static int Pick(N value)=>value.Value;static int Pick(bool value)=>0;", "return Read(new N());");
        yield return Case("assignment_argument", From, "static int Read<T>(T ignored)where T:I<T>{T value=0;value=7;return Pick(value);}static int Pick<T>(T value)where T:I<T> =>7;", "return Read(new N());");
        yield return Case("generic_owner", "interface I<T,V>where T:I<T,V>{static abstract implicit operator T(V value);}struct N<V>:I<N<V>,V>{public V Value;public static implicit operator N<V>(V value)=>new(){Value=value};}", "static T Make<T,V>(V value)where T:I<T,V> =>value;", "return Make<N<int>,int>(7).Value;");
        yield return Case("generic_owned", "interface I<T,V>where T:I<T,V>{static abstract implicit operator T(V value);}struct N<V>:I<N<V>,V>{public V Value;public static implicit operator N<V>(V value)=>new(){Value=value};}", "static T Make<T,V>(V value)where T:I<T,V> =>value;", "N<Leaf> value=Make<N<Leaf>,Leaf>(new(){Value=7});return value.Value.Value;", 1);
        yield return Case("generic_frozen_contract", "interface I<T,V>where T:I<T,V>{static abstract implicit operator T(V value);}struct N<V>:I<N<V>,V>{public int Value;public static implicit operator N<V>(int value)=>new(){Value=0};public static implicit operator N<V>(V value)=>new(){Value=7};}", "static T Make<T,V>(V value)where T:I<T,V> =>value;", "return Make<N<int>,int>(7).Value;");
        yield return Case("inheritance", From.Replace("struct N:I<N>", "interface J<T>:I<T>where T:J<T>{}struct N:J<N>"), Make.Replace("where T:I<T>", "where T:J<T>").Replace("=>value", "=>(T)value"), "return Make<N>(7).Value;");
        yield return Case("diamond", From.Replace("struct N:I<N>", "interface A<T>:I<T>where T:I<T>{}interface B<T>:I<T>where T:I<T>{}interface J<T>:A<T>,B<T>where T:I<T>{}struct N:J<N>"), Make.Replace("where T:I<T>", "where T:J<T>").Replace("=>value", "=>(T)value"), "return Make<N>(7).Value;");
        yield return Case("unrelated_applicable", From.Replace("struct N:I<N>", "struct N:I<N>,J<N>").Replace("public int Value;", "public int Value;public static implicit operator N(bool value)=>new(){Value=0};") + "interface J<T>where T:J<T>{static abstract implicit operator T(bool value);}", "static T Make<T>(int value)where T:I<T>,J<T> =>value;", "return Make<N>(7).Value;");
        yield return Case("same_interface_instances", "interface I<T,V>where T:I<T,V>{static abstract implicit operator T(V value);}struct N:I<N,int>,I<N,bool>{public int Value;public static implicit operator N(int value)=>new(){Value=value};public static implicit operator N(bool value)=>new(){Value=0};}struct Holder<V>{public T Make<T>(int value)where T:I<T,int>,I<T,bool> =>value;}", "", "Holder<int> holder=new();return holder.Make<N>(7).Value;");
        yield return Case("condition", "interface I<T>where T:I<T>{static abstract implicit operator bool(T value);}struct N:I<N>{public static implicit operator bool(N value)=>true;}", "static int Read<T>(T value)where T:I<T>{if(value)return 7;return 0;}", "return Read(new N());");
        yield return Case("owner_method", From + "struct Holder<C>where C:I<C>{public C Make<V>(int value,V ignored)=>value;}", "", "Holder<N> holder=new();return holder.Make(7,false).Value;");
        yield return Case("local", From, "static T Make<T>(int value)where T:I<T>{static T Local(int input)=>input;return Local(value);}", "return Make<N>(7).Value;");
        yield return Case("generic_local", From, "static T Make<T>(int value)where T:I<T>{static T Local<V>(int input,V ignored)=>input;return Local(value,false);}", "return Make<N>(7).Value;");
        yield return Case("lifted_present", From.Replace("where T:I<T>", "where T:struct,I<T>"), "static T? Make<T>(int? value)where T:struct,I<T> =>value;", "return Make<N>(7).Value.Value;");
        yield return Case("lifted_null", From.Replace("where T:I<T>", "where T:struct,I<T>"), "static T? Make<T>(int? value)where T:struct,I<T> =>value;", "return Make<N>(null).HasValue?0:7;");
        yield return Case("lifted_owned_result", "interface I<T>where T:struct,I<T>{static abstract implicit operator T(int value);}struct N:I<N>{public Leaf Value;public static implicit operator N(int value)=>new(){Value=new(){Value=value}};}", "static T? Make<T>(int? value)where T:struct,I<T> =>value;", "N? result=Make<N>(7);N value=(N)result;return value.Value.Value;", 1);
        yield return Case("view_result", View, "static ReadOnlySpan<int> Read<T>(in T value)where T:I<T> =>value;", "N value=new(){Values=new[]{7}};var view=Read(in value);return view[0];", 1);
        yield return Case("static_view", "interface I<T>where T:I<T>{[return:BorrowedFrom]static abstract implicit operator ReadOnlySpan<int>(T value);}struct N:I<N>{public static implicit operator ReadOnlySpan<int>(N value)=>ReadOnlySpan<int>.Empty;}", "static ReadOnlySpan<int> Read<T>(T value)where T:I<T> =>value;", "return Read(new N()).Length+7;");
        yield return Case("tuple_paths", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct A:I<A>{public static implicit operator int(A value)=>3;}struct B:I<B>{public static implicit operator int(B value)=>4;}", "static int Read<T,U>(T a,U b)where T:I<T>where U:I<U>{(int,int) pair=(a,b);return pair.Item1+pair.Item2;}", "return Read(new A(),new B());");
        yield return Case("deconstruct_paths", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct A:I<A>{public static implicit operator int(A value)=>3;}struct B:I<B>{public static implicit operator int(B value)=>4;}", "static int Read<T,U>(T a,U b)where T:I<T>where U:I<U>{(int first,int second)=(a,b);return first+second;}", "return Read(new A(),new B());");
        yield return Case("evaluate_once", From, Make + "static int Next(ref int count){count+=1;return 7;}", "int count=0;N value=Make<N>(Next(ref count));return count==1?value.Value:0;");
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
    [InlineData("interface I<T>{static abstract implicit operator T(int value);}", "SHP3065")]
    [InlineData("interface I<T>where T:I<T>{static implicit operator T(int value);}", "SHP3065")]
    [InlineData("interface I<T>where T:I<T>{abstract implicit operator T(int value);}", "SHP3065")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator T(int value)=>default;}", "SHP3065")]
    [InlineData("interface I<T>where T:I<T>{private static abstract implicit operator T(int value);}", "SHP0002")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator T(ref int value);}", "SHP3065")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator T(int value);static abstract explicit operator T(int other);}", "SHP1003")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator T(T value);}", "SHP3065")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator T(int value);}struct N:I<N>{}", "SHP3041")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator T(int value);}struct N:I<N>{public static explicit operator N(int value)=>new();}", "SHP3041")]
    [InlineData("interface I<T>where T:I<T>{static abstract explicit operator int(in T value);}struct N:I<N>{public static explicit operator int(N value)=>7;}", "SHP3041")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator ReadOnlySpan<int>(in T value);}", "SHP3040")]
    [InlineData("interface I<T>where T:I<T>{[BorrowedFrom(\"value\")]static abstract implicit operator ReadOnlySpan<int>(in T value);}", "SHP3043")]
    [InlineData("interface I<T>where T:I<T>{[return:BorrowedFrom(\"this\")]static abstract implicit operator ReadOnlySpan<int>(in T value);}", "SHP3043")]
    [InlineData("interface I<T>where T:I<T>{[return:BorrowedFrom]static abstract implicit operator ReadOnlySpan<int>(in T value);}struct N:I<N>{public int[] Values;public static implicit operator ReadOnlySpan<int>(in N source)=>source.Values;}", "SHP3044")]
    public void Invalid_unused_declarations_are_rejected(string types, string code) => Reject(Source(types, "", "return 0;"), code);

    [Theory]
    [InlineData("", "static int Bad<T>(T value)=>(int)value;", "return 0;", "SHP1004")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator T(int value);}interface J<T>:I<T>where T:J<T>{}", "static T Bad<T>(int value)where T:J<T> =>value;", "return 0;", "SHP1004")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;}", "static int Read<T>(T value)where T:I<T> =>Take(in value);static int Take(in int value)=>value;", "return Read(new N());", "SHP1004")]
    [InlineData("interface I<T>where T:struct,I<T>{static abstract implicit operator int(T value);}interface J<T>where T:struct,J<T>{static abstract implicit operator T(int value);}", "static U Bad<T,U>(T value)where T:struct,I<T>where U:struct,J<U> =>value;", "return 0;", "SHP1004")]
    [InlineData("interface I<T>where T:I<T>{static abstract explicit operator T(int value);}", Make, "return 0;", "SHP1004")]
    [InlineData(From, "static T Bad<T>(int value)=>value;", "return 0;", "SHP1004")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator int(T value);}", "static int Bad<T>(T value)where T:I<T>{int first=value;int second=value;return first+second;}", "return 0;", "OWN2001")]
    [InlineData(View, "static ReadOnlySpan<int> Read<T>(in T value)where T:I<T> =>value;", "N value=new(){Values=new[]{7}};var view=Read(in value);value=new(){Values=new[]{3}};return view[0];", "OWN2002")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator int(T value);}interface J<T>where T:J<T>{static abstract implicit operator int(T value);}", "static int Bad<T>(T value)where T:I<T>,J<T> =>value;", "return 0;", "SHP3066")]
    public void Invalid_calls_and_open_bodies_are_rejected(string types, string methods, string body, string code) => Reject(Source(types, methods, body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Direct_and_constrained_conversions_share_the_implementation()
    {
        var compilation = FrontendTests.Compile(Source(From, Make, "N first=3;N second=Make<N>(4);return first.Value+second.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var target = Assert.Single(compilation.Lir!.Functions, function => function.Symbol.Container == "N" && function.Symbol.SourceName.Contains("conversion:"));
        Assert.Equal(2, compilation.Lir.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .OfType<LirCall>().Count(call => ReferenceEquals(call.Function, target.Symbol)));
        Assert.Equal(7, compilation.Interpret());
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "generic_owned" or "view_result" or "lifted_owned_result")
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
