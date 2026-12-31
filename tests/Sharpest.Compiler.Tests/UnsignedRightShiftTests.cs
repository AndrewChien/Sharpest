using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UnsignedRightShiftTests
{
    private static string Source(string body,string methods="",string types="")=>
        "using System;"+types+"static class Program{public static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,string methods="",string types="",int allocations=0)=>[name,Source(body,methods,types),allocations];
    private static string Number(int value)=>value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static IEnumerable<object[]> Boundaries()
    {
        foreach(var value in new[]{int.MinValue,int.MinValue+1,-123456789,-1,0,1,123456789,int.MaxValue})
        foreach(var count in new[]{int.MinValue,-65,-33,-32,-31,-1,0,1,7,30,31,32,33,63,64,int.MaxValue})
        {
            var bits=unchecked((uint)value);
            var expected=unchecked((int)(bits>>(count&31)));
            yield return [value,count,expected];
        }
    }

    [Theory] [MemberData(nameof(Boundaries))]
    public void Full_width_values_and_masked_counts_match_csharp(int value,int count,int expected)
    {
        var source=Source($"int value={Number(value)},count={Number(count)};return value>>>count;");
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(expected,compilation.Interpret());
        var llvm=compilation.EmitLlvm();
        Assert.Contains("lshr i32",llvm);
        Assert.Contains(", 31",llvm);
    }

    public static IEnumerable<object[]> Values()
    {
        yield return Case("distinguish_signed","int value=-1,count=1;return (value>>>count)==2147483647&&(value>>count)==-1?7:0;");
        yield return Case("sign_bit_only","int value=-2147483648;return (value>>>31)==1?7:0;");
        yield return Case("checked_ignores_shift","int value=-1;return checked(value>>>1)==2147483647?7:0;");
        yield return Case("unchecked_context","int value=-1;return unchecked(value>>>32)==-1?7:0;");
        yield return Case("zero_count_negative","int value=-1;return (value>>>0)<0&&(value>>>32)<0?7:0;");
        yield return Case("result_is_int","int value=-1;return Read(value>>>31);","static int Read(int value)=>value+6;");
        yield return Case("byte_promotion","byte value=255;int count=31;return ((value>>>count)==0)&&Read(value>>>5)==7?7:0;","static int Read(int value)=>value;");
        yield return Case("char_promotion","char value='\uffff';return (value>>>13)==7?7:0;");
        yield return Case("byte_count","int value=-1;byte count=31;return (value>>>count)==1?7:0;");
        yield return Case("char_count","int value=-1;char count=(char)31;return (value>>>count)==1?7:0;");
        yield return Case("int_compound","int value=-1,count=29;var result=(value>>>=count);return value==7&&result==7?7:0;");
        yield return Case("byte_compound_int_count","byte value=255;int count=5;byte result=(value>>>=count);return value==7?result:0;");
        yield return Case("char_compound_int_count","char value='\uffff';int count=13;char result=(value>>>=count);return value==(char)7?result:0;");
        yield return Case("checked_byte_compound","byte value=255;int count=5;checked{value>>>=count;}return value;");
        yield return Case("checked_char_compound","char value='\uffff';int count=13;checked{value>>>=count;}return value;");
        yield return Case("ordered_target","int[] values={-1};int trace=0;int result=(At(ref values,ref trace)>>>=Mark(ref trace));return trace==12&&values[0]==7?result:0;","static ref int At(ref int[] values,ref int trace){trace=trace*10+1;return ref values[0];}static int Mark(ref int trace){trace=trace*10+2;return 29;}",allocations:1);
        yield return Case("old_value_snapshot","int value=-1;value>>>=(value=29);return value;");
        yield return Case("ordered_binary","int trace=0;int result=Left(ref trace)>>>Right(ref trace);return trace==12?result:0;","static int Left(ref int trace){trace=trace*10+1;return -1;}static int Right(ref int trace){trace=trace*10+2;return 29;}");
        yield return Case("nullable_values","int? value=-1,count=29;return (value>>>count).Value;");
        yield return Case("nullable_left","int? value=null;int trace=0;int? result=value>>>Mark(ref trace);return !result.HasValue&&trace==1?7:0;","static int Mark(ref int trace){trace++;return 31;}");
        yield return Case("nullable_count","int value=-1;int? count=null;return (value>>>count).HasValue?0:7;");
        yield return Case("null_literal_count","byte? value=255;return (value>>>null).HasValue?0:7;");
        yield return Case("nullable_char_count","int? value=-1;char? count=(char)29;return (value>>>count).Value;");
        yield return Case("nullable_byte_result_int","byte? value=255;int? count=5;int? result=value>>>count;return result.Value;");
        yield return Case("nullable_char_result_int","char? value='\uffff';int? count=13;int? result=value>>>count;return result.Value;");
        yield return Case("nullable_compound","int? value=-1,count=29;var result=(value>>>=count);return value.Value==7?result.Value:0;");
        yield return Case("nullable_byte_compound","byte? value=255;int? count=5;byte? result=(value>>>=count);return value.Value==7?result.Value:0;");
        yield return Case("nullable_char_compound","char? value='\uffff';int? count=13;char? result=(value>>>=count);return value.Value==(char)7?result.Value:0;");
        yield return Case("nullable_compound_null","byte? value=255;int? count=null;value>>>=count;return value.HasValue?0:7;");
        yield return Case("checked_nullable_byte","byte? value=255;int? count=5;checked{value>>>=count;}return value.Value;");
        yield return Case("nullable_rhs_effect","int? value=null;int trace=0;value>>>=Mark(ref trace);return !value.HasValue&&trace==1?7:0;","static int Mark(ref int trace){trace++;return 29;}");
        yield return Case("nullable_owned_rhs","int? value=null;int? result=value>>>Count(new Leaf(){Value=29});return result.HasValue?0:7;","static int Count(Leaf value)=>value.Value;","class Leaf{public int Value;}",1);
        yield return Case("member_constant","return Numbers.Shift;",types:"static class Numbers{public const int Shift=-1>>>29;}");
        yield return Case("local_constant","const int result=-1>>>29;return result;");
        yield return Case("constant_default","return Pick();","static int Pick(int value=-1>>>29)=>value;");
        yield return Case("constant_pattern","int value=7;return value switch{ -1>>>29=>7,_=>0};");
        yield return Case("constant_byte_narrow","byte value=255>>>5;return value;");
        yield return Case("constant_array_length","byte[] values=new byte[-1>>>29];return values.Length;",allocations:1);
        yield return Case("static_data","ReadOnlySpan<int> values=[-1>>>29];return values[0];");
        yield return Case("generic_owner","return Read<int>(-1,29);","static int Read<T>(int value,int count)=>value>>>count;");
        yield return Case("local_lambda","static int Shift(int value,int count)=>value>>>count;Func<int,int,int> shift=static (value,count)=>value>>>count;return Shift(-1,29)==7?shift(-1,29):0;");
        yield return Case("implicit_operand","N value=new(){Value=-1};return value>>>29;",types:"struct N{public int Value;public static implicit operator int(N value)=>value.Value;}");
        yield return Case("user_operator","N value=new();return value>>>true;",types:"struct N{public static int operator >>>(N value,bool count)=>7;}");
        yield return Case("user_compound","N value=new();value>>>=true;return value.Value;",types:"struct N{public int Value;public static N operator >>>(N value,bool count)=>new(){Value=7};}");
        yield return Case("generic_interface_conversion","return Read(new N(),29);","static int Read<T>(T value,int count)where T:I<T> =>value>>>count;","interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>-1;}");
        yield return Case("generic_builtin_frozen","return Read(new N(),29);","static int Read<T>(T value,int count)where T:I<T> =>value>>>count;","interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>-1;public static int operator >>>(N value,int count)=>0;}");
        yield return Case("generic_user_operator","return Read(new N(){Value=-1},29).Value;","static T Read<T>(T value,int count)where T:I<T> =>value>>>count;","interface I<T>where T:I<T>{static abstract T operator >>>(T value,int count);}struct N:I<N>{public int Value;public static N operator >>>(N value,int count)=>new(){Value=value.Value>>>count};}");
        yield return Case("generic_nullable_user_operator","N? value=new N(){Value=-1};return Read(value,29).Value.Value;","static T? Read<T>(T? value,int count)where T:unmanaged,I<T> =>value>>>count;","interface I<T>where T:struct,I<T>{static abstract T operator >>>(T value,int count);}struct N:I<N>{public int Value;public static N operator >>>(N value,int count)=>new(){Value=value.Value>>>count};}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Promotions_updates_constants_and_calls_match_csharp(string name,string source,int allocations)
    {
        _=name;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return true>>>1;")]
    [InlineData("return 1>>>false;")]
    [InlineData("E value=E.Value;return (int)(value>>>1);")]
    [InlineData("int value=1;E count=E.Value;return value>>>count;")]
    [InlineData("byte value=255;byte result=value>>>5;return result;")]
    [InlineData("int value;value>>>=1;return value;")]
    [InlineData("byte? value=255;byte result=(value>>>5).Value;return result;")]
    public void Invalid_predefined_shifts_are_rejected(string body)
    {
        var source=Source(body,types:"enum E{Value=1}");
        var reference=CSharpCompilation.Create("InvalidShift",[CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(),diagnostic=>diagnostic.Severity==DiagnosticSeverity.Error);
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int count=32;return -1>>>count;",-1)]
    [InlineData("int count=-32;return -1>>>count;",-1)]
    [InlineData("int count=1;return -1>>count;",-1)]
    [InlineData("int value=-1;value>>>=32;return value;",-1)]
    public void Signed_remainder_after_shifts_keeps_conservative_semantics(string body,int expected)
    {
        var source=Source("return Shift()%31;","static int Shift(){"+body+"}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(expected,compilation.Interpret());
        Assert.Contains("srem i32",compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native()=>Values().Where(row=>(string)row[0] is "distinguish_signed" or "ordered_target" or "nullable_byte_compound" or "nullable_owned_rhs" or "generic_interface_conversion" or "generic_builtin_frozen" or "zero_count_negative")
        .Select(row=>new object[]{row[0],row[1],7})
        .Concat(new[]{
            new object[]{"mask_32",Source("int value=-1,count=32;return (value>>>count)==-1?7:0;"),7},
            new object[]{"mask_negative",Source("int value=-2147483648,count=-1;return (value>>>count)==1?7:0;"),7}})
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],row[2],optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_unsigned_shift(string name,string source,int expected,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }
}
