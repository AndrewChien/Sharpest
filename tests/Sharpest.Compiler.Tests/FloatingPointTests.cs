using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FloatingPointTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;"+types+"static class Program{static int Main(){"+body+"}"+members+"}";

    [Theory]
    [InlineData("float x=1.5f,y=2.25F;double z=1.5d;return x+y==3.75f&&z*2D==3&&sizeof(float)==4&&sizeof(double)==8&&default(float)==0&&new double()==0?7:1;")]
    [InlineData("const float x=1.5f;const double y=x*2+1;return x==1.5f&&y==4&&Optional()==2.5?7:1;", "static double Optional(double x=2.5)=>x;")]
    [InlineData("const int x=unchecked((int)double.PositiveInfinity);const byte y=unchecked((byte)(-1.9));return x==0&&y==0&&unchecked((uint)(-1.0))==0&&unchecked((byte)257.9)==0?7:1;")]
    [InlineData("float? x=1.5f;double? y=x;int? z=(int?)y;return z==1&&((int?)(double?)null)==null?7:1;")]
    [InlineData("float x=16777216f;float y=x+1;double z=x+1.0;return y==x&&z==16777217.0?7:1;")]
    [InlineData("double x=9007199254740992.0;return x+1==x&&x+2>x?7:1;")]
    [InlineData("double x=double.NaN,y=double.NaN;return x!=y&&!(x==y)&&!(x<0)&&!(x>=0)&&double.IsNaN(x)&&!double.IsFinite(x)?7:1;")]
    [InlineData("float x=float.PositiveInfinity,y=float.NegativeInfinity;return float.IsInfinity(x)&&float.IsPositiveInfinity(x)&&float.IsNegativeInfinity(y)&&!float.IsFinite(x)&&float.IsNaN(x+y)?7:1;")]
    [InlineData("double z=-0.0,p=0.0;return z==p&&double.IsNegativeInfinity(1/z)&&double.IsPositiveInfinity(1/p)&&double.IsPositiveInfinity(1/(-z))?7:1;")]
    [InlineData("float x=float.Epsilon;double y=double.Epsilon;return x>0&&x/2==0&&y>0&&y/2==0&&float.MaxValue>0&&double.MinValue<0?7:1;")]
    [InlineData("float x=float.MaxValue;double y=double.MaxValue;checked{x=x*2;y=y*2;}return float.IsInfinity(x)&&double.IsInfinity(y)?7:1;")]
    [InlineData("int a=-3;uint b=uint.MaxValue;long c=long.MinValue;ulong d=ulong.MaxValue;float f=b;double g=d;return (double)a==-3&&f==4294967296f&&(double)c==-9223372036854775808.0&&g==18446744073709551616.0?7:1;")]
    [InlineData("byte b=2;sbyte s=-3;ushort u=4;short h=-5;char c='A';return (float)b==2&&(float)s==-3&&(double)u==4&&(double)h==-5&&(float)c==65?7:1;")]
    [InlineData("nint n=-4;nuint u=nuint.MaxValue;return (double)n==-4&&(double)u==18446744073709551616.0&&checked((nint)(-4.9))==-4?7:1;")]
    [InlineData("double x=3.9,y=-3.9;return checked((int)x)==3&&checked((int)y)==-3&&checked((uint)(-0.9))==0&&checked((byte)255.9)==255&&checked((sbyte)(-128.9))==-128?7:1;")]
    [InlineData("float x=-2147483648f;double y=9223372036854774784.0;return checked((int)x)==int.MinValue&&checked((long)y)==9223372036854774784L?7:1;")]
    [InlineData("double x=double.NaN,y=double.PositiveInfinity,z=double.NegativeInfinity;return unchecked((int)x)==0&&unchecked((int)y)==int.MaxValue&&unchecked((int)z)==int.MinValue&&unchecked((ulong)y)==ulong.MaxValue?7:1;")]
    [InlineData("double x=256.9,y=-1.9,z=double.PositiveInfinity;return unchecked((byte)x)==0&&unchecked((byte)y)==255&&unchecked((byte)z)==255?7:1;")]
    [InlineData("double x=double.MaxValue;float y=checked((float)x);return float.IsPositiveInfinity(y)&&float.IsNaN((float)double.NaN)?7:1;")]
    [InlineData("float x=1.5f;double y=2.5;x++;++y;x*=2;x-=1;return x==4&&y==3.5?7:1;")]
    [InlineData("float? x=1.5f;double? y=2.5;x++;y+=2;return x==2.5f&&y==4.5&&((double?)null+1)==null&&!(y<double.NaN)?7:1;")]
    [InlineData("double? x=1;float? y=2;double? z=y;return x==1&&z==2&&x+y==3?7:1;")]
    [InlineData("int[] a=[1,-2];float[] b=[1.5f,2.5f];double[] c=[0,..a,..b];ReadOnlySpan<double> s=[1,2.5];return c[1]==1&&c[2]==-2&&c[3]==1.5&&s[0]==1?7:1;")]
    [InlineData("return Optional()==1.5?7:1;", "const double Amount=1.5;static double Optional(double x=Amount)=>x;")]
    [InlineData("Number x=new(){Value=1.5f};return x+1==2.5f&&-x==-1.5f?7:1;", "", "struct Number{public float Value;public static implicit operator float(Number x)=>x.Value;}")]
    [InlineData("var a=new[]{1f,2,3.5};Span<double> s=a;s.Reverse();Span<float> b=stackalloc[]{1f,2};ReadOnlySpan<double> c=[1.5,-0.0,double.NaN];return a[0]==3.5&&b[1]==2&&double.IsNaN(c[2])&&double.IsNegativeInfinity(1/c[1])?7:1;")]
    [InlineData("List<double> data=new(2);data.Add(1.5);data.Add(2.5);return data[0]+data[1]==4?7:1;")]
    [InlineData("Box<float> b=new(){Value=1.5f};ref float r=ref b.Value;Fill(out r);float saved=Id(r);return Read(in b.Value)==2.5f&&saved==b.Value?7:1;", "static void Fill(out float x){x=2.5f;}static float Read(in float x)=>x;static T Id<T>(T x)where T:unmanaged=>x;", "struct Box<T>{public T Value;}")]
    [InlineData("return Pick(1f)==1&&Pick(1.0)==2&&Pick(1)==1?7:1;", "static int Pick(float x)=>1;static int Pick(double x)=>2;")]
    [InlineData("Value a=new(double.NaN,-0.0f),b=new(double.NaN,0.0f);return a==b&&a.Equals(b)&&a.GetHashCode()==b.GetHashCode()?7:1;", "", "readonly record struct Value(double X,float Y);")]
    [InlineData("double x=-5.5,y=2;float a=5.5f,b=-2f;return x%y==-1.5&&a%b==1.5f&&double.IsNaN(x%0)&&double.IsNaN(double.PositiveInfinity%y)&&x%double.PositiveInfinity==x?7:1;")]
    [InlineData("double x=-4,y=2;return double.IsNegativeInfinity(1/(x%y))&&double.Epsilon%1==double.Epsilon&&1%double.Epsilon==0?7:1;")]
    [InlineData("double x=double.MaxValue;return x%3==2&&x%double.Epsilon==0&&float.MaxValue%3f==0?7:1;")]
    [InlineData("double x=true?1.5f:2.5;const double y=true?1.5f:2.5;return x==1.5&&y==1.5?7:1;")]
    public void Floating_programs_match_fixed_csharp(string body, string members = "", string types = "")
    {
        var source=Source(body,members,types);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(result.AllocationCount,result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("double x=double.NaN;return checked((int)x);")]
    [InlineData("double x=double.PositiveInfinity;return checked((int)x);")]
    [InlineData("double x=2147483648.0;return checked((int)x);")]
    [InlineData("double x=9223372036854775808.0;return (int)checked((long)x);")]
    [InlineData("double x=18446744073709551616.0;return (int)checked((ulong)x);")]
    [InlineData("double x=-1.0;return (int)checked((uint)x);")]
    [InlineData("double x=256.0;return checked((byte)x);")]
    public void Checked_float_to_integer_failures_panic(string body)
    {
        var compilation=FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("double x=1;float y=x;return 0;")]
    [InlineData("float x=1;int y=x;return 0;")]
    [InlineData("float x=1;var y=~x;return 0;")]
    [InlineData("float x=1;var y=x<<1;return 0;")]
    [InlineData("float x=1;var y=x&1;return 0;")]
    [InlineData("float x=1;var y=x&&true;return 0;")]
    [InlineData("const int x=(int)double.NaN;return 0;")]
    [InlineData("const byte x=checked((byte)256.0);return 0;")]
    [InlineData("double x=1;return x is >0?7:1;")]
    [InlineData("double x=1;return x switch{1=>7,_=>1};")]
    public void Invalid_or_not_yet_supported_floating_programs_are_rejected(string body) =>
        Assert.False(FrontendTests.Compile(Source(body)).Success);

    [Fact]
    public void Floating_layout_and_codegen_keep_strict_unboxed_scalars()
    {
        Assert.Equal((4,4),(TargetLayout.Get(TypeSymbol.Float).Size,TargetLayout.Get(TypeSymbol.Float).Alignment));
        Assert.Equal((8,8),(TargetLayout.Get(TypeSymbol.Double).Size,TargetLayout.Get(TypeSymbol.Double).Alignment));
        Assert.Null(TargetLayout.Get(TypeSymbol.Float).Niche);
        Assert.Null(TargetLayout.Get(TypeSymbol.Double).Niche);
        var compilation=FrontendTests.Compile(Source("return Work(1f,2.0)?7:1;", "static bool Work(float x,double y){float a=checked(x+1);double b=(double)a*y;int c=checked((int)b);return c>0&&b/y>0&&b!=double.NaN;}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        Assert.Contains("fadd float",ir);
        Assert.Contains("fpext float",ir);
        Assert.Contains("fmul double",ir);
        Assert.Contains("fcmp une double",ir);
        Assert.Contains("@llvm.fptosi.sat.i32.f64",ir);
        Assert.DoesNotContain("fadd fast",ir);
        Assert.DoesNotContain("fmul contract",ir);
    }

    [WindowsTheory]
    [InlineData(464)]
    public async Task Native_remainders_match_seeded_ieee_inputs(int seed)
    {
        var random=new Random(seed);
        var body=new System.Text.StringBuilder();
        var pairs=new List<(double X,double Y)>
        {
            (double.MaxValue,double.Epsilon), (double.Epsilon,double.MaxValue), (-4,2), (1,0),
            (double.PositiveInfinity,2), (1,double.PositiveInfinity), (double.NaN,2), (2,double.NaN)
        };
        for(int i=0;i<32;i++)
        {
            var bytes=new byte[16];random.NextBytes(bytes);
            pairs.Add((BitConverter.ToDouble(bytes,0),BitConverter.ToDouble(bytes,8)));
        }
        for(int i=0;i<pairs.Count;i++)
        {
            var (x,y)=pairs[i];
            var expected=x%y;
            var call=$"Work({Literal(x)},{Literal(y)})";
            var condition=double.IsNaN(expected)?$"double.IsNaN({call})":expected==0
                ?$"{call}==0&&double.IsNegativeInfinity(1/{call})=={(double.IsNegativeInfinity(1/expected)?"true":"false")}":$"{call}=={Literal(expected)}";
            body.Append($"if(!({condition}))return {100+i};");
            float fx=(float)x,fy=(float)y;
            var floatExpected=fx%fy;
            var floatCall=$"WorkF({FloatLiteral(fx)},{FloatLiteral(fy)})";
            var floatCondition=float.IsNaN(floatExpected)?$"float.IsNaN({floatCall})":floatExpected==0
                ?$"{floatCall}==0&&float.IsNegativeInfinity(1/{floatCall})=={(float.IsNegativeInfinity(1/floatExpected)?"true":"false")}":$"{floatCall}=={FloatLiteral(floatExpected)}";
            body.Append($"if(!({floatCondition}))return {150+i};");
        }
        body.Append("return 7;");
        var compilation=FrontendTests.Compile(Source(body.ToString(),
            "[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static double Work(double x,double y)=>x%y;[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static float WorkF(float x,float y)=>x%y;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"remainder-inputs.exe"),optimize:true);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);

        static string FloatLiteral(float value) => float.IsNaN(value)?"float.NaN":float.IsPositiveInfinity(value)?"float.PositiveInfinity"
            :float.IsNegativeInfinity(value)?"float.NegativeInfinity":value.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"f";
        static string Literal(double value) => double.IsNaN(value)?"double.NaN":double.IsPositiveInfinity(value)?"double.PositiveInfinity"
            :double.IsNegativeInfinity(value)?"double.NegativeInfinity":value.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"d";
    }

    [WindowsTheory]
    [InlineData("return Work(-5.5,2.0)==-1.5&&Work(double.MaxValue,3)==2&&Work(double.Epsilon,1)==double.Epsilon&&double.IsNaN(Work(1,0))?7:1;", "static double Work(double x,double y)=>x%y;",7)]
    [InlineData("float x=-2147483648f;double y=double.PositiveInfinity;float z=-0.0f;return checked((int)x)==int.MinValue&&unchecked((int)y)==int.MaxValue&&float.IsNegativeInfinity(1/z)&&float.IsNaN(0f/z)?7:1;", "",7)]
    [InlineData("double x=double.NaN;return checked((int)x);", "",70)]
    [InlineData("float x=1.5f;double y=2;x++;double? z=x*y;ReadOnlySpan<double> data=[1,2.5];Value a=new(double.NaN,-0.0f),b=new(double.NaN,0.0f);return x==2.5f&&z==5&&data[0]==1&&a==b&&a.GetHashCode()==b.GetHashCode()?7:1;", "",7,"readonly record struct Value(double X,float Y);")]
    [InlineData("double x=18446744073709551616.0;return (int)checked((ulong)x);", "",70)]
    [InlineData("double a=255.9,b=-128.9,c=-0.9,d=257.9,e=65535.9;return checked((byte)a)==255&&checked((sbyte)b)==-128&&checked((uint)c)==0&&checked((ushort)e)==65535&&checked((char)e)==65535&&unchecked((byte)d)==1&&unchecked((byte)257.9)==0?7:1;", "",7)]
    public async Task Native_floating_execution_matches_expected_results(string body,string members,int expected,string types="")
    {
        var compilation=FrontendTests.Compile(Source(body,members,types));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"floating.exe"),optimize:true);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
