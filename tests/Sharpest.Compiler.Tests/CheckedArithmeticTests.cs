using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CheckedArithmeticTests
{
    private static string Source(string body,string methods="",string types="")=>
        "using System;enum E{Zero=0,Six=6,Max=2147483647}enum B:byte{Zero=0,Six=6,Max=255}"+types+"static class Program{public static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string body,string methods="",string types="")=>[name,Source(body,methods,types)];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("add","int a=3,b=4;return checked(a+b);");
        yield return Case("subtract","int a=11,b=4;checked{return a-b;}");
        yield return Case("multiply","int a=-1,b=-7;return checked(a*b);");
        yield return Case("all_instructions","int a=7,b=3;int sum=checked(a+b);int diff=checked(sum-b);int negative=checked(-diff);return checked(negative*-1);");
        yield return Case("negate","int a=-7;return checked(-a);");
        yield return Case("boundaries","int a=2147483647,b=-2147483648;return checked(a+0)==a&&checked(b*1)==b&&checked(b-0)==b?7:0;");
        yield return Case("byte_cast","int value=7;return checked((byte)value);");
        yield return Case("char_cast","int value=7;return checked((char)value);");
        yield return Case("enum_cast","int value=7;return (int)checked((B)value);");
        yield return Case("byte_to_char","byte value=7;return checked((char)value);");
        yield return Case("char_to_byte","char value=(char)7;return checked((byte)value);");
        yield return Case("byte_increment","byte value=6;checked{++value;}return value;");
        yield return Case("char_decrement","char value=(char)8;return checked(--value);");
        yield return Case("enum_increment","E value=E.Six;checked{value++;}return (int)value;");
        yield return Case("enum_byte_increment","B value=B.Six;return (int)checked(++value);");
        yield return Case("postfix","int value=6;int old=checked(value++);return old==6?value:0;");
        yield return Case("compound","int value=3;checked{value+=4;}return value;");
        yield return Case("byte_compound","byte value=3;checked{value+=4;}return value;");
        yield return Case("char_compound","char value=(char)3;checked{value+=(char)4;}return value;");
        yield return Case("enum_compound","B value=B.Six;checked{value+=1;}return (int)value;");
        yield return Case("byte_shift_safe","byte value=1;checked{value<<=2;}return value==4?7:0;");
        yield return Case("shift_wrap","int value=2147483647;return checked(value<<1)==-2&&checked(value<<32)==value?7:0;");
        yield return Case("bitwise","int value=-1;return checked(~value)==0&&checked(value&7)==7?7:0;");
        yield return Case("nullable_add","int? a=3,b=4;return checked(a+b).Value;");
        yield return Case("nullable_null","int? a=null;int b=2147483647;return checked(a+b).HasValue?0:7;");
        yield return Case("nullable_negate","int? value=-7;return checked(-value).Value;");
        yield return Case("nullable_byte_increment","byte? value=6;checked{value++;}return value.Value;");
        yield return Case("nullable_enum_increment","B? value=B.Six;return (int)checked(++value).Value;");
        yield return Case("nullable_compound","byte? value=3;checked{value+=4;}return value.Value;");
        yield return Case("nullable_empty_update","byte? value=null;checked{value++;value+=255;}return value.HasValue?0:7;");
        yield return Case("nullable_cast","int? value=7;return checked((byte?)value).Value;");
        yield return Case("nullable_cast_null","int? value=null;return checked((byte?)value).HasValue?0:7;");
        yield return Case("nearest_unchecked","int value=2147483647;checked{unchecked{return value+1==-2147483648?7:0;}}");
        yield return Case("nearest_checked","int value=3;unchecked{checked{return value+4;}}");
        yield return Case("unchecked_cast_context","int value=256;return unchecked((byte)checked(value))==0?7:0;");
        yield return Case("checked_cast_context","int value=7;return checked((byte)unchecked(value));");
        yield return Case("checked_borrow_place","byte value=7;return Read(in checked(value));","static byte Read(in byte value)=>value;");
        yield return Case("unchecked_borrow_place","byte value=7;return Read(in unchecked(value));","static byte Read(in byte value)=>value;");
        yield return Case("unchecked_constant","return unchecked(2147483647+1)==-2147483648?7:0;");
        yield return Case("nested_constant","return checked(unchecked(2147483647+1)+1)==-2147483647?7:0;");
        yield return Case("constant_cast","return unchecked((byte)-1)==255?7:0;");
        yield return Case("short_circuit_skips_cast","int value=256;return false&&checked((byte)value)==0?0:7;");
        yield return Case("static_view_constants","checked{ReadOnlySpan<byte> values=[(byte)7,unchecked((byte)256)];return values[0]+values[1];}");
        yield return Case("checked_array_loop","checked{int[] values=new int[3];for(int i=0;i<values.Length;i++)values[i]=i;return values[0]+values[1]+values[2]+4;}");
        yield return Case("nested_unchecked_byte","byte value=255;checked{unchecked{value++;}}return value==0?7:0;");
        yield return Case("call_boundary","int value=2147483647;return checked(Add(value))==-2147483648?7:0;","static int Add(int value)=>value+1;");
        yield return Case("local_unchecked","checked{static int Add(int value)=>unchecked(value+1);return Add(2147483647)==-2147483648?7:0;}");
        yield return Case("lambda_unchecked","checked{Func<int,int> add=static value=>unchecked(value+1);return add(2147483647)==-2147483648?7:0;}");
        yield return Case("generic","return Add(3,4,false);","static int Add<T>(int a,int b,T ignored)=>checked(a+b);");
        yield return Case("ordered_update","int[] values={3};int trace=0;checked{At(ref values,ref trace)+=Mark(ref trace);}return trace==12?values[0]:0;","static ref int At(ref int[] values,ref int trace){trace=trace*10+1;return ref values[0];}static int Mark(ref int trace){trace=trace*10+2;return 4;}");
        yield return Case("enum_add","B value=B.Six;return (int)checked(value+1);");
        yield return Case("enum_difference","B value=B.Six;return checked(value-B.Zero)+1;");
        yield return Case("user_call_boundary","N value=new(){Value=2147483647};return checked(value+1).Value==-2147483648?7:0;",types:"struct N{public int Value;public static N operator +(N value,int delta)=>new(){Value=value.Value+delta};}");
    }

    public static IEnumerable<object[]> Panics()
    {
        yield return Case("add_positive","int a=2147483647,b=1;return checked(a+b);");
        yield return Case("add_negative","int a=-2147483648,b=-1;return checked(a+b);");
        yield return Case("subtract_negative","int a=-2147483648,b=1;return checked(a-b);");
        yield return Case("subtract_positive","int a=2147483647,b=-1;return checked(a-b);");
        yield return Case("multiply","int a=2147483647,b=2;return checked(a*b);");
        yield return Case("multiply_minimum","int a=-2147483648,b=-1;return checked(a*b);");
        yield return Case("negate","int value=-2147483648;return checked(-value);");
        yield return Case("byte_negative","int value=-1;return checked((byte)value);");
        yield return Case("byte_positive","int value=256;return checked((byte)value);");
        yield return Case("char_negative","int value=-1;return checked((char)value);");
        yield return Case("char_positive","int value=65536;return checked((char)value);");
        yield return Case("enum_cast","int value=256;return (int)checked((B)value);");
        yield return Case("nullable_cast","int? value=256;return checked((byte?)value).Value;");
        yield return Case("increment","int value=2147483647;checked{value++;}return value;");
        yield return Case("decrement","int value=-2147483648;return checked(--value);");
        yield return Case("byte_increment","byte value=255;return checked(value++);");
        yield return Case("char_decrement","char value='\0';return checked(--value);");
        yield return Case("enum_increment","B value=B.Max;checked{value++;}return (int)value;");
        yield return Case("enum_int_increment","E value=E.Max;return (int)checked(++value);");
        yield return Case("nullable_increment","int? value=2147483647;return checked(value++).Value;");
        yield return Case("nullable_byte_increment","byte? value=255;checked{value++;}return value.Value;");
        yield return Case("compound","int value=2147483647;checked{value+=1;}return value;");
        yield return Case("byte_compound","byte value=255;checked{value+=1;}return value;");
        yield return Case("char_compound","char value='\0';checked{value-=(char)1;}return value;");
        yield return Case("byte_shift","byte value=128;checked{value<<=1;}return value;");
        yield return Case("nullable_byte_shift","byte? value=128;checked{value<<=1;}return value.Value;");
        yield return Case("enum_add","B value=B.Max;return (int)checked(value+1);");
        yield return Case("enum_difference","B value=B.Zero;return checked(value-B.Six);");
        yield return Case("enum_compound","B value=B.Max;checked{value+=1;}return (int)value;");
        yield return Case("nullable_compound","byte? value=255;checked{value+=1;}return value.Value;");
        yield return Case("nested_checked","int value=2147483647;unchecked{checked{return value+1;}}");
        yield return Case("narrow_byte_cast_context","int value=256;return checked((byte)unchecked(value));");
        yield return Case("local_checked","checked{static int Add(int value)=>value+1;return Add(2147483647);}");
        yield return Case("lambda_checked","checked{Func<int,int> add=static value=>value+1;return add(2147483647);}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Checked_values_match_csharp_and_llvm(string name,string source)
    {
        _=name;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory] [MemberData(nameof(Panics))]
    public void Overflow_matches_csharp_failure_and_panics(string name,string source)
    {
        _=name;
        var error=Assert.ThrowsAny<Exception>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<OverflowException>(error is TargetInvocationException invocation?invocation.InnerException:error);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return checked(2147483647+1);")]
    [InlineData("unchecked{return checked(2147483647+1);}")]
    [InlineData("return checked(-(-2147483648));")]
    [InlineData("return checked((byte)256);")]
    [InlineData("return checked((char)-1);")]
    [InlineData("return (byte)256;")]
    [InlineData("return 2147483647+1;")]
    [InlineData("unchecked{return checked((byte)256);}")]
    [InlineData("checked{ReadOnlySpan<byte> values=[(byte)256];return values[0];}")]
    public void Constant_overflow_is_rejected(string body)
    {
        var compilation=FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP1004");
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("(byte)value")]
    [InlineData("checked((byte)value)")]
    [InlineData("((byte)value)")]
    [InlineData("unchecked((byte)checked(value))")]
    public void Explicit_casts_do_not_become_borrow_places(string expression)
    {
        var source=Source("byte value=7;return Read(in "+expression+");","static byte Read(in byte value)=>value;");
        var reference=CSharpCompilation.Create("InvalidCast",[CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(),diagnostic=>diagnostic.Id=="CS8156");
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code=="SHP3004");
    }

    [Fact]
    public void Checked_intrinsics_are_explicit_and_unchecked_arithmetic_stays_wrapping()
    {
        var compilation=FrontendTests.Compile(Source("int x=1,y=2;int sum=checked(x+y);int diff=checked(sum-y);int product=checked(diff*7);return unchecked(product+0);"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var llvm=compilation.EmitLlvm();
        Assert.Contains("@llvm.sadd.with.overflow.i32",llvm);
        Assert.Contains("@llvm.ssub.with.overflow.i32",llvm);
        Assert.Contains("@llvm.smul.with.overflow.i32",llvm);
        Assert.DoesNotContain("add nsw",llvm);
        Assert.Equal(7,compilation.Interpret());
        var wrapping=FrontendTests.Compile(Source("int value=2147483647;return value+1;"));
        Assert.True(wrapping.Success,string.Join("\n",wrapping.Diagnostics));
        Assert.DoesNotContain(".with.overflow.",wrapping.EmitLlvm());
        Assert.Equal(int.MinValue,wrapping.Interpret());
    }

    public static IEnumerable<object[]> Native()=>Values().Where(row=>(string)row[0] is "ordered_update" or "nullable_add" or "all_instructions")
        .Select(row=>new object[]{row[0],row[1],7})
        .Concat(Panics().Where(row=>(string)row[0] is "multiply" or "narrow_byte_cast_context" or "nullable_increment" or "byte_shift")
            .Select(row=>new object[]{row[0],row[1],70}))
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],row[2],optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_checked_arithmetic(string name,string source,int expected,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }
}
