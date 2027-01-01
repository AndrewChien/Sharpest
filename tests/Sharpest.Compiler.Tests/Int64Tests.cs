using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class Int64Tests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;"+types+"static class Program{static int Main(){"+body+"}"+members+"}";

    [Theory]
    [InlineData("const long max=9223372036854775807L,min=-9223372036854775808;return max==long.MaxValue&&min==long.MinValue&&sizeof(long)==8&&default(long)==0?7:1;")]
    [InlineData("long x=0x123456789abcdefL,y=0b1_0000_0000_0000_0000_0000_0000_0000_0000;return x/y==19088743L&&x%y==2309737967L?7:1;")]
    [InlineData("uint x=uint.MaxValue;int y=-2;short z=-1;long a=x+y,b=x+z,c=-x;return a==4294967293L&&b==4294967294L&&c==-4294967295L&&-2147483648u==-2147483648L?7:1;")]
    [InlineData("long x=long.MaxValue;x++;if(x!=long.MinValue)return 1;x--;x+=2L;x*=3;x>>=1;return x==-4611686018427387903L?7:2;")]
    [InlineData("long x=long.MinValue;int n=-1;return (x>>n)==-1L&&(x>>>n)==1L&&(1L<<n)==x&&(x>>64)==x&&~x==long.MaxValue?7:1;")]
    [InlineData("long x=4294967295L;return unchecked((int)x)==-1&&unchecked((uint)-1L)==uint.MaxValue&&unchecked((sbyte)x)==-1&&unchecked((ushort)x)==65535?7:1;")]
    [InlineData("uint u=uint.MaxValue;long x=u;int i=-1;long y=i;return checked(x)==4294967295L&&y==-1L&&checked((uint)x)==u&&checked((int)y)==-1?7:1;")]
    [InlineData("long x=-9223372036854775808L,y=9223372036854775807L;return x is <=long.MinValue && y is >=long.MaxValue && (x is not long.MaxValue) && (y is not long.MinValue)?7:1;")]
    [InlineData("long x=long.MaxValue;return x switch{long.MinValue=>1,>long.MinValue and <long.MaxValue=>2,long.MaxValue=>7};")]
    [InlineData("long x=long.MaxValue;switch(x){case long.MinValue:return 1;case long.MaxValue:goto case 4294967295L;case 4294967295L:return 7;default:return 2;}")]
    [InlineData("long x=uint.MaxValue;return x switch{uint.MaxValue=>7,_=>1};")]
    [InlineData("long? x=long.MaxValue;long? y=x>>63;x--;return y==0L&&x==long.MaxValue-1&&((long?)null+1L)==null?7:1;")]
    [InlineData("long x=long.MinValue;string text=$\"{x}:{long.MaxValue}:{0L}:{uint.MaxValue}:{-1}\";return text==\"-9223372036854775808:9223372036854775807:0:4294967295:-1\"?7:1;")]
    [InlineData("var data=new[]{4294967296L,uint.MaxValue,-1};Span<long> view=data;view.Reverse();List<long> list=new(3);list.Add(view[0]);list.Add(view[1]);return list.Contains(-1L)&&list[1]==4294967295L&&data[2]==4294967296L?7:1;")]
    [InlineData("ReadOnlySpan<long> view=[long.MinValue,long.MaxValue];Span<long> stack=stackalloc[]{uint.MaxValue,0L};return view[0]==long.MinValue&&view[1]==long.MaxValue&&stack[0]==4294967295L?7:1;")]
    [InlineData("Cell<long> c=new(){Value=long.MaxValue};ref long v=ref c.Value;Fill(out v);long saved=Id(v);return Read(in c.Value)==long.MinValue&&c.Value==saved?7:1;", "static void Fill(out long x){x=long.MinValue;}static long Read(in long x)=>x;static T Id<T>(T x)where T:unmanaged=>x;", "struct Cell<T>{public T Value;}")]
    [InlineData("Flag f=Flag.High;f++;f+=1L;return f==Flag.Last&&~Flag.Low==Flag.Last&&Flag.Last-Flag.High==2L?7:1;", "", "enum Flag:long{Low=long.MinValue,High=long.MaxValue-2,Next,Last}")]
    [InlineData("Value a=new(4294967296L),b=new(4294967296L),c=new(0L);return a==b&&a.GetHashCode()==b.GetHashCode()&&a.GetHashCode()!=c.GetHashCode()?7:1;", "", "readonly record struct Value(long Item);")]
    [InlineData("long x=-4294967297L;var pair=Math.DivRem(x,3L);long q=Math.DivRem(x,3L,out long r);return pair.Quotient==q&&pair.Remainder==r&&q==-1431655765L&&r==-2L&&Math.Abs(x)==4294967297L&&Math.Sign(x)==-1&&Math.Min(x,0L)==x&&Math.Max(x,0L)==0L?7:1;")]
    [InlineData("return Pick(1)==1&&Pick(uint.MaxValue)==2&&Pick(1L)==3&&Optional()==long.MaxValue?7:1;", "static int Pick(int x)=>1;static int Pick(uint x)=>2;static int Pick(long x)=>3;static long Optional(long x=long.MaxValue)=>x;")]
    [InlineData("Number n=new(){Value=4294967296L};return n+1==4294967297L&&-n==-4294967296L?7:1;", "", "struct Number{public long Value;public static implicit operator long(Number x)=>x.Value;}")]
    [InlineData("const long x=(long)uint.MaxValue;const long y=unchecked(long.MaxValue+1L);const long z=true?uint.MaxValue:0L;return x==4294967295L&&y==long.MinValue&&z==4294967295L?7:1;")]
    [InlineData("const long x=uint.MaxValue;ReadOnlySpan<long> v=[uint.MaxValue,unchecked(-int.MinValue)];return x==4294967295L&&v[0]==x&&v[1]==int.MinValue&&Default()==x?7:1;", "static long Default(long x=uint.MaxValue)=>x;")]
    [InlineData("const long x=uint.MaxValue;long? n=x;return n is x&&n is not long.MinValue?7:1;")]
    [InlineData("Flag a=Flag.High;return Flag.Sum==Flag.High+uint.MaxValue&&a+uint.MaxValue==Flag.Sum&&a is >Flag.Low?7:1;", "", "enum Flag:long{Low=long.MinValue,High=uint.MaxValue,Sum=High+uint.MaxValue}")]
    [InlineData("return Wide==4294967295L&&Pick(uint.MaxValue)==2?7:1;", "const long Wide=uint.MaxValue;static int Pick(long x)=>2;static int Pick(string x)=>1;")]
    [InlineData("int x=int.MaxValue;x++;uint y=uint.MaxValue;y++;return x==int.MinValue&&y==0u&&unchecked(-int.MinValue)==int.MinValue?7:1;")]
    public void Shared_signed64_programs_match_csharp(string body, string members = "", string types = "")
    {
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
    [InlineData("long x=long.MaxValue;checked{x++;}return 0;")]
    [InlineData("long x=long.MinValue;return (int)checked(-x);")]
    [InlineData("long x=long.MaxValue;return (int)checked(x*2L);")]
    [InlineData("long x=long.MinValue;return (int)checked(x-1L);")]
    [InlineData("long x=4294967296L;return checked((int)x);")]
    [InlineData("long x=4294967296L;uint y=checked((uint)x);return 0;")]
    [InlineData("long x=-1L;uint y=checked((uint)x);return 0;")]
    [InlineData("long x=4294967296L;return checked((sbyte)x);")]
    [InlineData("long x=long.MinValue,y=-1L;return (int)(x/y);")]
    [InlineData("long x=1L,y=0L;return (int)(x%y);")]
    [InlineData("long x=long.MinValue;return (int)Math.Abs(x);")]
    public void Invalid_runtime_values_panic(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("long x=1L;int y=x;return 0;")]
    [InlineData("long x=1L;var y=x<<1L;return 0;")]
    [InlineData("const long x=long.MaxValue+1L;return 0;")]
    [InlineData("const int x=(int)4294967296L;return 0;")]
    [InlineData("var x=-0x8000000000000000L;return 0;")]
    [InlineData("var x=-9223372036854775808u;return 0;")]
    [InlineData("var x=-9223372036854775808UL;return 0;")]
    [InlineData("return 0;", "", "enum Flag:long{Max=long.MaxValue,Overflow}")]
    public void Invalid_signed64_programs_are_rejected(string body, string members = "", string types = "") =>
        Assert.False(FrontendTests.Compile(Source(body, members, types)).Success);

    [Fact]
    public void Native_ir_and_layout_use_signed_i64()
    {
        var compilation = FrontendTests.Compile(Source("return Work(long.MaxValue,3L,63)?7:1;",
            "static bool Work(long x,long y,int n){long a=checked(x-y);return a/y>0L&&a%y==0L&&(a>>n)==0L; }"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var layout = TargetLayout.Get(TypeSymbol.Long);
        Assert.Equal((8, 8), (layout.Size, layout.Alignment));
        Assert.True(TypeSymbol.Long.IsCopy);
        Assert.Null(layout.Niche);
        var ir = compilation.EmitLlvm();
        Assert.Contains("sdiv i64", ir);
        Assert.Contains("srem i64", ir);
        Assert.Contains("ashr i64", ir);
        Assert.Contains("@llvm.ssub.with.overflow.i64", ir);
        Assert.Contains("and i32", ir);
    }

    [Theory]
    [InlineData("System.ReadOnlySpan<long>")]
    public void Long_buffers_use_the_numeric_C_ABI(string parameter)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("long-export.sp", "public static class Api{public static int Read("+parameter+" value)=>7;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("define i32 @sharpest_export_read(ptr %a0_data, i32 %a0_length)", compilation.EmitLibraryLlvm([new("read", "Api.Read")]));
    }

    [WindowsTheory]
    [InlineData("long x=long.MinValue;uint u=uint.MaxValue;long y=u;int n=63;long? z=y;ReadOnlySpan<long> data=[long.MinValue,long.MaxValue];string text=$\"{x}:{long.MaxValue}:{0L}:{u}\";return (x>>>n)==1L&&z==4294967295L&&data[0]==x&&data[1]==long.MaxValue&&text==\"-9223372036854775808:9223372036854775807:0:4294967295\"&&y is not long.MinValue?7:1;", 7)]
    [InlineData("long x=4294967296L;return checked((sbyte)x);", 70)]
    [InlineData("long x=long.MaxValue;checked{x++;}return 0;", 70)]
    [InlineData("long x=4294967295L,y=-3L;long sum=checked(x+1L);long product=checked(sum*2L);long q=Math.DivRem(x,y,out long r);long? n=x;ReadOnlySpan<long> data=[uint.MaxValue];return product==8589934592L&&q==-1431655765L&&r==0L&&checked((uint)x)==uint.MaxValue&&unchecked((int)x)==-1&&n is >2147483647L&&data[0]==x?7:1;", 7)]
    public async Task Native_signed64_execution_matches_required_results(string body, int expected)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "int64.exe"), optimize:true);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
