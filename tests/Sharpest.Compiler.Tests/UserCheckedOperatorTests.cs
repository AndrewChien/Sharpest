using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UserCheckedOperatorTests
{
    private const string Attributes="namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Add="struct N{public int Value;public static N operator +(N a,int b)=>new(){Value=0};public static N operator checked +(N a,int b)=>new(){Value=a.Value+b};}";
    private const string Convert="struct N{public int Value;public static explicit operator int(N value)=>0;public static explicit operator checked int(N value)=>value.Value;}";
    private const string Increment="struct N{public int Value;public static N operator ++(N value)=>new(){Value=0};public static N operator checked ++(N value)=>new(){Value=value.Value+1};}";
    private const string Contract="interface I<T>where T:I<T>{static abstract T operator +(T a,int b);static abstract T operator checked +(T a,int b);}";
    private const string ConversionContract="interface I<T>where T:I<T>{static abstract explicit operator int(T value);static abstract explicit operator checked int(T value);}";
    private static string Source(string types,string body,string methods="")=>"using System;using Sharpest.CompilerServices;class Leaf{public int Value;}"+types+"static class Program{public static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string types,string body,string methods="",int allocations=0)=>[name,Source(types,body,methods),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("checked_add",Add,"N value=new(){Value=3};return checked(value+4).Value;");
        yield return Case("operator_pair_different_modes",Add.Replace("operator +(N a","operator +(in N a"),"N value=new(){Value=3};return checked(value+4).Value;");
        yield return Case("checked_in_beats_value",Add.Replace("checked +(N a","checked +(in N a"),"N value=new(){Value=3};return checked(value+4).Value;");
        yield return Case("owned_checked_in_pair",Add.Replace("struct N","class N").Replace("checked +(N a","checked +(in N a"),"N value=new(){Value=3};return checked(value+4).Value==7?value.Value+4:0;",allocations:2);
        yield return Case("conversion_pair_different_modes",Convert.Replace("operator int(N value)","operator int(in N value)"),"N value=new(){Value=7};return checked((int)value);");
        yield return Case("owned_checked_in_conversion_pair",Convert.Replace("struct N","class N").Replace("checked int(N value)","checked int(in N value)"),"N value=new(){Value=7};return checked((int)value)==7?value.Value:0;",allocations:1);
        yield return Case("default_add",Add,"N value=new(){Value=3};return (value+4).Value==0?7:0;");
        yield return Case("unchecked_add",Add,"N value=new(){Value=3};checked{return unchecked(value+4).Value==0?7:0;}");
        yield return Case("nearest_checked",Add,"N value=new(){Value=3};unchecked{checked{return (value+4).Value;}}");
        yield return Case("subtract",Add.Replace("operator +","operator -").Replace("checked +","checked -").Replace("a.Value+b","a.Value-b"),"N value=new(){Value=11};return checked(value-4).Value;");
        yield return Case("multiply",Add.Replace("operator +","operator *").Replace("checked +","checked *").Replace("a.Value+b","a.Value*b"),"N value=new(){Value=1};return checked(value*7).Value;");
        yield return Case("divide",Add.Replace("operator +","operator /").Replace("checked +","checked /").Replace("a.Value+b","a.Value/b"),"N value=new(){Value=14};return checked(value/2).Value;");
        yield return Case("negate","struct N{public int Value;public static N operator -(N value)=>new();public static N operator checked -(N value)=>new(){Value=-value.Value};}","N value=new(){Value=-7};return checked(-value).Value;");
        yield return Case("prefix",Increment,"N value=new(){Value=6};return checked(++value).Value;");
        yield return Case("postfix",Increment,"N value=new(){Value=3};N old=checked(value++);return old.Value+value.Value;");
        yield return Case("decrement",Increment.Replace("++","--").Replace("value.Value+1","value.Value-1"),"N value=new(){Value=8};return checked(--value).Value;");
        yield return Case("compound",Add,"N value=new(){Value=3};checked{value+=4;}return value.Value;");
        yield return Case("ordered_compound",Add,"N[] values={new(){Value=3}};int trace=0;checked{At(ref values,ref trace)+=Mark(ref trace);}return trace==12?values[0].Value:0;","static ref N At(ref N[] values,ref int trace){trace=trace*10+1;return ref values[0];}static int Mark(ref int trace){trace=trace*10+2;return 4;}",1);
        yield return Case("body_not_implicit",Add,"N value=new(){Value=2147483647};return checked(value+1).Value==-2147483648?7:0;");
        yield return Case("regular_fallback",Add.Replace("public static N operator +(N a,int b)=>new(){Value=0};","").Replace("operator checked +","operator +"),"N value=new(){Value=3};return checked(value+4).Value;");
        yield return Case("ordinary_exact",Add.Replace("Value=a.Value+b","Value=0").Replace("public int Value;","public int Value;public static N operator +(N a,byte b)=>new(){Value=b};"),"N value=new();byte b=7;return checked(value+b).Value;");
        yield return Case("checked_declared_first","struct N{public int Value;public static N operator checked +(N a,int b)=>new(){Value=a.Value+b};public static N operator +(N a,int b)=>new();}","return checked(new N(){Value=3}+4).Value;");
        yield return Case("conversion_ordinary_exact","struct N{public int Value;public static explicit operator N(byte value)=>new(){Value=7};public static explicit operator N(int value)=>new();public static explicit operator checked N(int value)=>new();}","byte value=1;return checked((N)value).Value;");
        yield return Case("nullable_add",Add,"N? value=new N(){Value=3};int? delta=4;return checked(value+delta).Value.Value;");
        yield return Case("nullable_right_effect",Add,"N? value=null;int trace=0;N? result=checked(value+Mark(ref trace));return !result.HasValue&&trace==1?7:0;","static int Mark(ref int trace){trace++;return 4;}");
        yield return Case("nullable_increment",Increment,"N? value=new N(){Value=6};checked{value++;}return value.Value.Value;");
        yield return Case("nullable_null_increment",Increment,"N? value=null;checked{value++;}return value.HasValue?0:7;");
        yield return Case("nullable_compound",Add,"N? value=new N(){Value=3};checked{value+=4;}return value.Value.Value;");
        yield return Case("declared_nullable","struct N{public int Value;public static N? operator +(N? value,int b)=>null;public static N? operator checked +(N? value,int b)=>new N(){Value=7};}","N? value=null;return checked(value+1).Value.Value;");
        yield return Case("record",Add.Replace("struct N{public int Value;","readonly record struct N(int Value){").Replace("new(){Value=0}","new(0)").Replace("new(){Value=a.Value+b}","new(a.Value+b)"),"N value=new(3);return checked(value+4).Value;");
        yield return Case("generic_owner",Add.Replace("struct N{","struct N<T>{").Replace("N a","N<T> a").Replace("static N operator","static N<T> operator"),"N<bool> value=new(){Value=3};return checked(value+4).Value;");
        yield return Case("generic_regular_frozen","struct N<V>{public int Value;public static N<V> operator +(N<V> value,int delta)=>new();public static N<V> operator checked +(N<V> value,int delta)=>new();public static N<V> operator +(N<V> value,V delta)=>new(){Value=7};}","return Read(new N<int>(),1).Value;","static N<V> Read<V>(N<V> value,V delta)=>checked(value+delta);");
        yield return Case("conversion_generic_collision","struct N<V>{public int Value;public static explicit operator N<V>(int value)=>new();public static explicit operator checked N<V>(int value)=>new();public static explicit operator N<V>(V value)=>new();public static explicit operator checked N<V>(V value)=>new(){Value=7};}","return Read<int>(1).Value;","static N<V> Read<V>(V value)=>checked((N<V>)value);");
        yield return Case("generic_frozen","struct N<V>{public int Value;public static N<V> operator +(N<V> value,int delta)=>new(){Value=0};public static N<V> operator checked +(N<V> value,int delta)=>new(){Value=0};public static N<V> operator +(N<V> value,V delta)=>new(){Value=0};public static N<V> operator checked +(N<V> value,V delta)=>new(){Value=7};}","return Read(new N<int>(),1).Value;","static N<V> Read<V>(N<V> value,V delta)=>checked(value+delta);");
        yield return Case("interface",Contract+Add.Replace("struct N{","struct N:I<N>{"),"return Read(new N(){Value=3},4).Value;","static T Read<T>(T value,int delta)where T:I<T> =>checked(value+delta);");
        yield return Case("interface_fallback_frozen",Contract.Replace("static abstract T operator checked +(T a,int b);","")+Add.Replace("struct N{","struct N:I<N>{").Replace("Value=0","Value=7").Replace("Value=a.Value+b","Value=0"),"N value=new();return Read(value,1).Value==7&&checked(value+1).Value==0?7:0;","static T Read<T>(T value,int delta)where T:I<T> =>checked(value+delta);");
        yield return Case("interface_nullable",Contract.Replace("where T:I<T>","where T:struct,I<T>")+Add.Replace("struct N{","struct N:I<N>{"),"N? value=new N(){Value=3};return Read(value,4).Value.Value;","static T? Read<T>(T? value,int delta)where T:unmanaged,I<T> =>checked(value+delta);");
        yield return Case("interface_inherited",Contract+"interface J<T>:I<T>where T:J<T>{}"+Add.Replace("struct N{","struct N:J<N>{"),"return Read(new N(){Value=3},4).Value;","static T Read<T>(T value,int delta)where T:J<T> =>checked(value+delta);");
        yield return Case("interface_increment","interface I<T>where T:I<T>{static abstract T operator ++(T value);static abstract T operator checked ++(T value);}"+Increment.Replace("struct N{","struct N:I<N>{"),"return Read(new N(){Value=6}).Value;","static T Read<T>(T value)where T:I<T> =>checked(++value);");
        yield return Case("checked_conversion",Convert,"N value=new(){Value=7};return checked((int)value);");
        yield return Case("ordinary_conversion",Convert,"N value=new(){Value=7};return (int)value==0?7:0;");
        yield return Case("conversion_nearest_checked",Convert,"N value=new(){Value=7};return checked((int)unchecked(value));");
        yield return Case("conversion_nearest_unchecked",Convert,"N value=new(){Value=7};return unchecked((int)checked(value))==0?7:0;");
        yield return Case("conversion_body_default","struct N{public static explicit operator int(N value)=>0;public static explicit operator checked int(N value){int maximum=2147483647;return maximum+1;}}","return checked((int)new N())==-2147483648?7:0;");
        yield return Case("conversion_regular_fallback",Convert.Replace("public static explicit operator int(N value)=>0;","").Replace("operator checked int","operator int"),"N value=new(){Value=7};return checked((int)value);");
        yield return Case("nullable_conversion",Convert,"N? value=new N(){Value=7};return checked((int?)value).Value;");
        yield return Case("nullable_conversion_null",Convert,"N? value=null;return checked((int?)value).HasValue?0:7;");
        yield return Case("implicit_in_checked","struct N{public static implicit operator int(N value)=>7;}","int result=checked(new N());return result;");
        yield return Case("conversion_pre_widen","struct N{public int Value;public static explicit operator N(int value)=>new();public static explicit operator checked N(int value)=>new(){Value=value};}","byte value=7;return checked((N)value).Value;");
        yield return Case("conversion_post_narrow","struct N{public static explicit operator int(N value)=>0;public static explicit operator checked int(N value)=>7;}","N value=new();return checked((byte)value);");
        yield return Case("conversion_generic_frozen","struct N<V>{public static explicit operator int(N<V> value)=>0;public static explicit operator checked int(N<V> value)=>7;}","return Read(new N<int>());","static int Read<V>(N<V> value)=>checked((int)value);");
        yield return Case("interface_conversion",ConversionContract+Convert.Replace("struct N{","struct N:I<N>{"),"return Read(new N(){Value=7});","static int Read<T>(T value)where T:I<T> =>checked((int)value);");
        yield return Case("interface_conversion_frozen",ConversionContract.Replace("static abstract explicit operator checked int(T value);","")+Convert.Replace("struct N{","struct N:I<N>{").Replace("=>0","=>7").Replace("=>value.Value","=>0"),"N value=new();return Read(value)==7&&checked((int)value)==0?7:0;","static int Read<T>(T value)where T:I<T> =>checked((int)value);");
        yield return Case("local_lambda",Add,"checked{static N Read(N value)=>value+4;Func<N,N> add=static value=>value+4;return Read(new(){Value=3}).Value==7?add(new(){Value=3}).Value:0;}");
        yield return Case("owned_binary",Add.Replace("struct N","class N"),"N value=new(){Value=3};return checked(value+4).Value;",allocations:2);
        yield return Case("owned_postfix",Increment.Replace("struct N","class N").Replace("++(N value)","++(in N value)"),"N value=new(){Value=3};N old=checked(value++);return old.Value+value.Value;",allocations:2);
        yield return Case("owned_conversion",Convert.Replace("struct N","class N"),"N value=new(){Value=7};return checked((int)value);",allocations:1);
        yield return Case("in_conversion",Convert.Replace("struct N","class N").Replace("int(N value)","int(in N value)"),"N value=new(){Value=7};return checked((int)value)==7?value.Value:0;",allocations:1);
        yield return Case("borrow_result","class N{public int[] Values;public static ReadOnlySpan<int> operator +(in N value,int ignored)=>ReadOnlySpan<int>.Empty;public static ReadOnlySpan<int> operator checked +(in N value,int ignored)=>value.Values;}","N value=new(){Values=new[]{7}};ReadOnlySpan<int> result=checked(value+1);return result[0];",allocations:2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Checked_declarations_match_csharp_hir_and_llvm(string name,string source,int allocations)
    {
        _=name;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source,Attributes));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        compilation.EmitLlvm();
    }

    [Fact]
    public void Direct_and_interface_checked_calls_share_one_implementation()
    {
        var source=Source(Contract+Add.Replace("struct N{","struct N:I<N>{"),
            "return checked(new N(){Value=1}+2).Value+Read(new N(){Value=1},3).Value;",
            "static T Read<T>(T value,int delta)where T:I<T> =>checked(value+delta);");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var target=Assert.Single(compilation.Lir!.Functions,function=>function.Symbol.Container=="N"&&function.Symbol.SourceName.EndsWith(":checked>",StringComparison.Ordinal));
        Assert.Equal(2,compilation.Lir.Functions.SelectMany(function=>function.Blocks).SelectMany(block=>block.Instructions)
            .OfType<LirCall>().Count(call=>ReferenceEquals(call.Function,target.Symbol)));
        Assert.DoesNotContain(".with.overflow.",compilation.EmitLlvm());
        Assert.Equal(7,compilation.Interpret());
    }

    public static IEnumerable<object[]> Invalid()
    {
        yield return ["struct N{public static N operator checked +(N a,N b)=>a;}","SHP3064"];
        yield return ["struct N{public static int operator +(N a,int b)=>0;public static N operator checked +(N a,int b)=>a;}","SHP3064"];
        yield return ["struct N{public static N operator %(N a,int b)=>a;public static N operator checked %(N a,int b)=>a;}","SHP3064"];
        yield return ["struct N{public static N operator +(N a)=>a;public static N operator checked +(N a)=>a;}","SHP3064"];
        yield return [Add.Replace("public int Value;","public int Value;public static N operator checked +(N a,int b)=>a;"),"SHP1003"];
        yield return ["struct N{public static explicit operator checked int(N value)=>7;}","SHP3065"];
        yield return ["struct N{public static implicit operator checked int(N value)=>7;}","SHP3065"];
        yield return ["struct N{public static implicit operator int(N value)=>7;public static explicit operator checked int(N value)=>7;}","SHP1003"];
        yield return [Convert.Replace("public int Value;","public int Value;public static explicit operator checked int(N value)=>7;"),"SHP1003"];
        yield return [Contract+Add.Replace("struct N{","struct N:I<N>{").Replace("public static N operator checked +(N a,int b)=>new(){Value=a.Value+b};",""),"SHP3041"];
        yield return [ConversionContract+Convert.Replace("struct N{","struct N:I<N>{").Replace("public static explicit operator checked int(N value)=>value.Value;",""),"SHP3041"];
        yield return ["interface I<T>where T:I<T>{static abstract T operator checked +(T a,int b);}","SHP3064"];
        yield return ["interface I<T>where T:I<T>{static abstract explicit operator checked int(T value);}","SHP3065"];
        yield return [Contract.Replace("checked +(T a","checked +(in T a")+Add.Replace("struct N{","struct N:I<N>{"),"SHP3041"];
    }

    [Theory] [MemberData(nameof(Invalid))]
    public void Invalid_checked_declarations_are_rejected(string types,string code)
    {
        var source=Source(types,"return 0;");
        var reference=CSharpCompilation.Create("InvalidChecked",[CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp12)),
            CSharpSyntaxTree.ParseText(Attributes,new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(),diagnostic=>diagnostic.Severity==DiagnosticSeverity.Error);
        Reject(source,code);
    }

    [Theory]
    [InlineData("class N{public int Value;public static N operator +(N a,int b)=>a;public static N operator checked +(N a,int b)=>a;}","N value=new();N result=checked(value+1);return value.Value;","OWN2001")]
    [InlineData("class N{public int[] Values;public static ReadOnlySpan<int> operator +(in N value,int b)=>value.Values;public static ReadOnlySpan<int> operator checked +(in N value,int b)=>value.Values;}","N value=new(){Values=new[]{7}};var result=checked(value+1);value=new(){Values=new[]{0}};return result[0];","OWN2002")]
    [InlineData("class N{public static explicit operator int(N value)=>0;public static explicit operator checked int(N value)=>7;}","N value=new();int result=checked((int)value);return (int)value;","OWN2001")]
    public void Ownership_remains_enforced(string types,string body,string code)=>Reject(Source(types,body),code);

    private static void Reject(string source,string code)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Panics()
    {
        yield return ["body_checked",Source(Add.Replace("Value=a.Value+b","Value=checked(a.Value+b)"),"N value=new(){Value=2147483647};return checked(value+1).Value;")];
        yield return ["pre_narrow",Source("struct N{public static explicit operator N(byte value)=>new();public static explicit operator checked N(byte value)=>new();}","int value=256;N result=checked((N)value);return 0;")];
        yield return ["post_narrow",Source(Convert.Replace("=>value.Value","=>256"),"N value=new();return checked((byte)value);")];
    }

    [Theory] [MemberData(nameof(Panics))]
    public void Explicit_body_and_standard_conversion_overflows_panic(string name,string source)
    {
        _=name;
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source,Attributes));
        Assert.IsType<OverflowException>(error is TargetInvocationException invocation?invocation.InnerException:error);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native()=>Values().Where(row=>(string)row[0] is "ordered_compound" or "generic_frozen" or "interface" or "owned_postfix" or "borrow_result")
        .Select(row=>new object[]{row[0],row[1],7})
        .Concat(Panics().Where(row=>(string)row[0] is "body_checked" or "pre_narrow").Select(row=>new object[]{row[0],row[1],70}))
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],row[2],optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_checked_user_calls(string name,string source,int expected,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }
}
