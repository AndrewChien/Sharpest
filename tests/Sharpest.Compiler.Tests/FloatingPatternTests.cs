using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FloatingPatternTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;using F=float;" + types +
        "static class Program{" + members + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["nan_constant", "double x=-double.NaN;return x is double.NaN && x is float.NaN && !(x==double.NaN)?7:1;", "", ""];
        yield return ["float_nan", "float x=-float.NaN;return x is float.NaN && x is not 0 && x is not(<0 or >=0)?7:1;", "", ""];
        yield return ["zero", "double x=-0.0;float y=0f;return x is 0 && x is -0.0 && y is -0f && x is >=0 and <=0?7:1;", "", ""];
        yield return ["range", "double x=1.5;return x is >1 and <2 && x is not(<=1 or >=2)?7:1;", "", ""];
        yield return ["complement", "double x=double.NaN;return x is not >=0 && !(x is <0) && x is not double.PositiveInfinity?7:1;", "", ""];
        yield return ["infinity", "double x=double.PositiveInfinity,y=double.NegativeInfinity;return x is >double.MaxValue && x is >=double.PositiveInfinity && y is <double.MinValue && y is <=double.NegativeInfinity?7:1;", "", ""];
        yield return ["subnormal", "double x=double.Epsilon;float y=-float.Epsilon;return x is >0 and <=double.Epsilon && y is <0 and >=-float.Epsilon?7:1;", "", ""];
        yield return ["precision", "float x=16777216f;return x is 16777217 && x is not >16777217 && x is <16777218?7:1;", "", ""];
        yield return ["constant", "const double Limit=1.5;double x=1.5;return x is Limit && x is >=Limit-1 and <=Limit+1?7:1;", "", ""];
        yield return ["capture", "double x=2.5;if(x is >0 and double number)return number==2.5?7:1;return 0;", "", ""];
        yield return ["leading_not", "float x=-float.NaN;if(x is not(float number and float.NaN))return 0;return float.IsNaN(number)?7:1;", "", ""];
        yield return ["var_nan", "double x=double.NaN;if(x is var number)return double.IsNaN(number)?7:1;return 0;", "", ""];
        yield return ["alias", "float x=1.5f;if(x is F number)return number==x?7:1;return 0;", "", ""];
        yield return ["type", "float x=1;double? y=double.NaN;return x is float && !(x is double) && y is double && !(y is float)?7:1;", "", ""];
        yield return ["switch_nan", "double x=-double.NaN;return x switch{<0=>1,0=>2,>0=>3,double.NaN=>7};", "", ""];
        yield return ["switch_float", "float x=-0f;return x switch{float.NaN=>0,<0=>1,0=>7,>0=>2};", "", ""];
        yield return ["switch_complement", "double x=double.NaN;return x switch{>=0=>0,not >=0=>7};", "", ""];
        yield return ["guard_snapshot", "double x=1;int result=x switch{>0 and var n when (x=2)<0=>0,1=>7,_=>0};return result+(x==2?0:1);", "", ""];
        yield return ["once", "int calls=0;int result=Next(ref calls) switch{double.NaN=>7,_=>0};return result+(calls==1?0:1);", "static double Next(ref int calls){calls++;return double.NaN;}", ""];
        yield return ["statement_goto", "double x=double.NaN;switch(x){case double.NaN:goto case -0.0;case 0:return 7;default:return 1;}", "", ""];
        yield return ["statement_rounding", "float x=1;switch(x){case 1:goto case 16777217;case 16777216f:return 7;default:return 1;}", "", ""];
        yield return ["statement_guard", "double x=double.NaN;switch(x){case double n when n>0:return 0;case not(>=0 or <0):return 7;default:return 1;}", "", ""];
        yield return ["nullable", "double? x=double.NaN;return x switch{null=>0,<0=>1,>=0=>2,double.NaN=>7};", "", ""];
        yield return ["nullable_null", "float? x=null;return x switch{float.NaN=>1,<=0=>2,>0=>3,null=>7};", "", ""];
        yield return ["nullable_complement", "double? x=double.NaN,y=null;return x is not >=0 && y is not >=0 && x is double.NaN && !(y is double.NaN)?7:1;", "", ""];
        yield return ["nullable_capture", "float? x=2.5f;return x switch{>0 and var n=>n==2.5f?7:1,_=>0};", "", ""];
        yield return ["nullable_statement", "float? x=float.NaN;switch(x){case null:return 0;case float.NaN:goto case 0;case 0:return 7;default:return 1;}", "", ""];
        yield return ["tuple", "(float,double) x=(float.NaN,-0.0);return x switch{(float.NaN,0)=>7,(_,_)=>1};", "", ""];
        yield return ["tuple_coverage", "(float,bool) x=(float.NaN,true);return x switch{(<0,_)=>0,(>=0,_)=>1,(float.NaN,true)=>7,(float.NaN,false)=>2};", "", ""];
        yield return ["property", "Value x=new(double.NaN,2.5f);return x is {X:double.NaN,Y:>0 and var y} && y==2.5f?7:1;", "", "readonly record struct Value(double X,float Y);"];
        yield return ["generic_field", "Box<float> x=new(){Value=float.NaN};return x is {Value:float.NaN}?7:1;", "", "struct Box<T>{public T Value;}"];
        yield return ["list", "double[] x=[double.NaN,-0.0,2.5];return x is [double.NaN,0,>2 and var last] && last==2.5?7:1;", "", ""];
        yield return ["nullable_property", "Value? x=new(double.NaN,-1f);return x is {X:double.NaN,Y:<0}?7:1;", "", "readonly record struct Value(double X,float Y);"];
        yield return ["borrow", "double[] values=[double.NaN];return Query(in values[0]);", "static int Query(in double x)=>x is double.NaN?7:1;", ""];
        yield return ["captured_zero_sign", "double x=-0.0;return x is 0 and var zero && double.IsNegativeInfinity(1/zero)?7:1;", "", ""];
        yield return ["property_once", "Counter x=new();return x is {Value:double.NaN or >0} && x.Calls==1?7:1;", "", "class Counter{public int Calls;public double Value{get{Calls++;return double.NaN;}}}"];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Floating_patterns_preserve_csharp_values_and_resources(string name, string body, string members, string types)
    {
        _ = name;
        var source = Source(body, members, types);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("double x=double.NaN;return x switch{<0=>1,>=0=>2};", "SHP3021")]
    [InlineData("double? x=null;return x switch{null=>0,<0=>1,>=0=>2};", "SHP3021")]
    [InlineData("(float,bool) x=(0f,true);return x switch{(<0,_)=>0,(>=0,_)=>1};", "SHP3021")]
    [InlineData("double x=1;return x switch{>=double.NegativeInfinity and <=double.PositiveInfinity=>7};", "SHP3021")]
    [InlineData("float x=1;return x switch{16777216f=>0,16777217=>1,_=>2};", "SHP3022")]
    [InlineData("double x=0;return x switch{0=>0,-0.0=>1,_=>2};", "SHP3022")]
    [InlineData("double x=double.NaN;return x switch{double.NaN=>0,-double.NaN=>1,_=>2};", "SHP3022")]
    [InlineData("double x=1;return x switch{>1 and <1.0000000000000002=>0,_=>1};", "SHP3022")]
    [InlineData("float x=1;return x switch{>16777216f and <16777218f=>0,_=>1};", "SHP3022")]
    [InlineData("double x=1;return x is >double.PositiveInfinity?7:1;", "SHP3022")]
    [InlineData("double x=1;return x is <double.NegativeInfinity?7:1;", "SHP3022")]
    [InlineData("double x=1;return x is >double.NaN?7:1;", "SHP3020")]
    [InlineData("float x=1;return x is <=float.NaN?7:1;", "SHP3020")]
    [InlineData("float x=1;return x is 1.0?7:1;", "SHP3020")]
    [InlineData("float x=1;return x is >1.0?7:1;", "SHP3020")]
    [InlineData("int x=1;return x is 1f?7:1;", "SHP3020")]
    [InlineData("double x=1;return x is true?7:1;", "SHP3020")]
    [InlineData("double x=1;return x is (double first or double second)?7:1;", "SHP3020")]
    [InlineData("double x=1;switch(x){case 0: return 0;case -0.0:return 1;default:return 2;}", "SHP3025")]
    public void Coverage_boundaries_and_invalid_patterns_are_diagnosed(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("var x=Option<double>.Some(double.NaN);return x switch{{IsNone:true}=>0,{IsSome:true,Value:<0 or >=0}=>1,{IsSome:true,Value:double.NaN}=>7};")]
    [InlineData("var x=Result<float,double>.Err(double.NaN);return x is {IsErr:true,Error:double.NaN}?7:1;")]
    [InlineData("var x=Option<float>.Some(-1);return x is {IsSome:true,Value:<0 and var n} && n==-1?7:1;")]
    public void Floating_variant_payloads_use_their_own_pattern_domain(string body)
    {
        var compilation = FrontendTests.Compile("using Sharpest;" + Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Pattern_codegen_compares_floats_without_integer_conversion()
    {
        var compilation = FrontendTests.Compile(Source("return Work(1f,2)?7:1;",
            "static bool Work(float x,double y)=>x is float.NaN or >=1 and <2 && y is not >=0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        Assert.Contains("fcmp une float", ir);
        Assert.Contains("fcmp oge float", ir);
        Assert.Contains("fcmp ole float", ir);
        Assert.Contains("fcmp ole double", ir);
        Assert.DoesNotContain("fptosi", ir);
        Assert.DoesNotContain("fptoui", ir);
        Assert.DoesNotContain("fcmp fast", ir);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Pattern_coordinates_merge_nan_payloads_and_zeros_but_preserve_adjacent_values(bool single)
    {
        var type = single ? TypeSymbol.Float : TypeSymbol.Double;
        long infinity = single ? 0x7f800000L : 0x7ff0000000000000L;
        long sign = single ? 0x80000000L : long.MinValue;
        var domain = FloatingPatterns.Domain(type);
        Assert.Equal(domain.Max, FloatingPatterns.Key(infinity + 1, type));
        Assert.Equal(domain.Max, FloatingPatterns.Key((infinity + 17) | sign, type));
        Assert.Equal(FloatingPatterns.Key(0, type), FloatingPatterns.Key(sign, type));
        var ordered = new[] { infinity | sign, (infinity - 1) | sign, 1 | sign, sign, 1L, infinity - 1, infinity };
        Int128 previous = -1;
        foreach (var bits in ordered)
        {
            var key = FloatingPatterns.Key(bits, type);
            Assert.True(key > previous);
            Assert.Equal(NumericTypes.Decode(bits, type), NumericTypes.Decode(FloatingPatterns.Bits(key, type), type));
            previous = key;
        }
        Assert.Equal(FloatingPatterns.Key(0, type) + 1, FloatingPatterns.Key(1, type));
        Assert.Equal(FloatingPatterns.Key(0, type) - 1, FloatingPatterns.Key(1 | sign, type));
    }

    public static IEnumerable<object[]> NativeValues()
    {
        yield return ["classification", "double[] data=[-double.NaN,double.NegativeInfinity,-double.Epsilon,-0.0,0.0,double.Epsilon,double.PositiveInfinity];int total=0;foreach(double x in data)total=total*10+Classify(x);return total==1223345?7:1;",
            "[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static int Classify(double x)=>x switch{double.NaN=>1,<0=>2,0=>3,<double.PositiveInfinity=>4,double.PositiveInfinity=>5};", ""];
        yield return ["float_nullable_tuple", "float? x=float.NaN;int first=x switch{null=>0,<0=>1,>=0=>2,float.NaN=>7};(float,bool) pair=(float.NaN,true);int second=pair switch{(<0,_)=>0,(>=0,_)=>1,(float.NaN,true)=>7,(float.NaN,false)=>2};double[] data=[double.NaN,-0.0,2.5];return first==7&&second==7&&data is [double.NaN,0,>2]?7:1;", "", ""];
        yield return ["statement_variant", "double x=double.NaN;int result=0;switch(x){case double.NaN:goto case 0;case -0.0:result=7;break;default:return 1;}var item=Sharpest.Option<double>.Some(double.NaN);return result==7&&item is {IsSome:true,Value:double.NaN}?7:1;", "", ""];
        yield return ["float_ranges_and_captures", "float[] data=[-float.NaN,float.NegativeInfinity,-float.Epsilon,-0f,0f,float.Epsilon,float.PositiveInfinity];int total=0;foreach(float x in data)total=total*10+Classify(x);double zero=-0.0;return total==1223345&&Inside(16777216f)&&!Inside(16777218f)&&zero is 0 and var saved&&double.IsNegativeInfinity(1/saved)?7:1;",
            "[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static int Classify(float x)=>x switch{float.NaN=>1,<0=>2,0=>3,<float.PositiveInfinity=>4,float.PositiveInfinity=>5};[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static bool Inside(float x)=>x is >=16777217 and <16777218;", ""];
    }

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_floating_patterns_preserve_ieee_values(string name, string body, string members, string types)
    {
        var compilation = FrontendTests.Compile(Source(body, members, types));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize: true);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
