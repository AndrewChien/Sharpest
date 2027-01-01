using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UInt64Tests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;"+types+"static class Program{static int Main(){"+body+"}"+members+"}";

    [Theory]
    [InlineData("const ulong max=18_446_744_073_709_551_615uL;ulong x=18446744073709551615,y=0xffffffffffffffff;return max==ulong.MaxValue&&x==y&&max==x&&sizeof(ulong)==8&&default(ulong)==0?7:1;")]
    [InlineData("ulong x=9223372036854775808u,y=9223372036854775808L;return x==y&&x==0x8000000000000000UL&&x>long.MaxValue?7:1;")]
    [InlineData("ulong x=ulong.MaxValue,y=3;return x/y==6148914691236517205UL&&x%y==0UL&&x>9223372036854775807L?7:1;")]
    [InlineData("ulong x=1UL<<63;int n=-1;return (x>>n)==1UL&&(x>>>n)==1UL&&(+x)==x&&~x==9223372036854775807UL&&(x<<64)==x?7:1;")]
    [InlineData("ulong x=ulong.MaxValue;x++;if(x!=0)return 1;x--;x+=2UL;x*=3;x>>=1;return x==1UL?7:2;")]
    [InlineData("uint u=uint.MaxValue;byte b=2;ushort s=3;char c='A';ulong x=u;return x==4294967295UL&&x+b+s+c==4294967365UL&&x+1==4294967296UL&&x+1L==4294967296UL?7:1;")]
    [InlineData("long x=-1;int y=-1;ulong a=unchecked((ulong)x),b=unchecked((ulong)y);return a==ulong.MaxValue&&b==a&&unchecked((long)a)==-1L&&unchecked((uint)a)==uint.MaxValue&&unchecked((sbyte)a)==-1?7:1;")]
    [InlineData("ulong x=long.MaxValue;long y=checked((long)x);ulong z=checked((ulong)y);return y==long.MaxValue&&z==x&&checked((int)2147483647UL)==int.MaxValue&&checked((uint)4294967295UL)==uint.MaxValue?7:1;")]
    [InlineData("const ulong x=long.MaxValue;const ulong y=uint.MaxValue;const ulong z=unchecked(ulong.MaxValue+1UL);return x==9223372036854775807UL&&y==4294967295UL&&z==0UL&&Optional()==ulong.MaxValue?7:1;", "static ulong Optional(ulong x=ulong.MaxValue)=>x;")]
    [InlineData("ulong x=ulong.MaxValue;return x is >9223372036854775807UL and <=ulong.MaxValue && x is not 0UL?7:1;")]
    [InlineData("ulong x=ulong.MaxValue;return x switch{0UL=>1,>0UL and <ulong.MaxValue=>2,ulong.MaxValue=>7};")]
    [InlineData("ulong x=1UL<<63;return x switch{>=9223372036854775808UL=>7,<9223372036854775808UL=>1};")]
    [InlineData("ulong x=ulong.MaxValue;switch(x){case ulong.MaxValue:goto case 9223372036854775808UL;case 9223372036854775808UL:return 7;default:return 1;}")]
    [InlineData("ulong? x=ulong.MaxValue;ulong? y=x>>63;x--;return y==1UL&&x==ulong.MaxValue-1UL&&((ulong?)null+1UL)==null?7:1;")]
    [InlineData("const ulong high=ulong.MaxValue;ulong? x=high;return x is high&&x is not 0UL?7:1;")]
    [InlineData("ulong x=ulong.MaxValue;long y=long.MinValue;string text=$\"{x}:{9223372036854775808UL}:{0UL}:{y}:{uint.MaxValue}\";return text==\"18446744073709551615:9223372036854775808:0:-9223372036854775808:4294967295\"?7:1;")]
    [InlineData("var data=new[]{ulong.MaxValue,uint.MaxValue,(byte)1};Span<ulong> view=data;view.Reverse();List<ulong> list=new(3);list.Add(view[0]);list.Add(view[2]);return list[0]==1UL&&list.Contains(ulong.MaxValue)&&data[1]==4294967295UL?7:1;")]
    [InlineData("ReadOnlySpan<ulong> view=[ulong.MaxValue,uint.MaxValue,long.MaxValue];Span<ulong> stack=stackalloc[]{ulong.MaxValue,uint.MaxValue};return view[0]==ulong.MaxValue&&view[1]==4294967295UL&&view[2]==9223372036854775807UL&&stack[1]==4294967295UL?7:1;")]
    [InlineData("Cell<ulong> c=new(){Value=0};ref ulong v=ref c.Value;Fill(out v);ulong saved=Id(v);return Read(in c.Value)==ulong.MaxValue&&saved==c.Value?7:1;", "static void Fill(out ulong x){x=ulong.MaxValue;}static ulong Read(in ulong x)=>x;static T Id<T>(T x)where T:unmanaged=>x;", "struct Cell<T>{public T Value;}")]
    [InlineData("Flag f=Flag.High;f++;f+=1UL;return f==Flag.Last&&~Flag.Zero==Flag.Last&&Flag.Last>Flag.High&&Flag.Last-Flag.High==2UL?7:1;", "", "enum Flag:ulong{Zero,High=ulong.MaxValue-2UL,Next,Last}")]
    [InlineData("Value a=new(ulong.MaxValue),b=new(ulong.MaxValue),c=new(1UL);return a==b&&a.GetHashCode()==b.GetHashCode()&&a.GetHashCode()!=c.GetHashCode()?7:1;", "", "readonly record struct Value(ulong Item);")]
    [InlineData("ulong x=ulong.MaxValue;return (x,1) switch{(>=9223372036854775808UL,1)=>7,(_,_)=>1};")]
    [InlineData("ulong x=ulong.MaxValue;var pair=Math.DivRem(x,3UL);return Math.Min(x,1UL)==1UL&&Math.Max(x,1UL)==x&&pair.Quotient==6148914691236517205UL&&pair.Remainder==0UL?7:1;")]
    [InlineData("return Pick((byte)1)==1&&Pick(1L)==1&&Pick(1UL)==2&&Only()==ulong.MaxValue?7:1;", "static int Pick(long x)=>1;static int Pick(ulong x)=>2;static ulong Only(ulong x=ulong.MaxValue)=>x;")]
    [InlineData("Number n=new(){Value=ulong.MaxValue};return n+1UL==0UL&&~n==0UL?7:1;", "", "struct Number{public ulong Value;public static implicit operator ulong(Number x)=>x.Value;}")]
    [InlineData("const ulong x=true?ulong.MaxValue:1L;return x==ulong.MaxValue&&Wide==ulong.MaxValue?7:1;", "const ulong Wide=ulong.MaxValue;")]
    public void Shared_unsigned64_programs_match_csharp(string body, string members = "", string types = "")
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
    [InlineData("ulong x=ulong.MaxValue;checked{x++;}return 0;")]
    [InlineData("ulong x=0;return (int)checked(x-1UL);")]
    [InlineData("ulong x=1UL<<63;return (int)checked(x*2UL);")]
    [InlineData("ulong x=ulong.MaxValue;return (int)checked((long)x);")]
    [InlineData("ulong x=ulong.MaxValue;return checked((int)x);")]
    [InlineData("ulong x=4294967296UL;uint y=checked((uint)x);return 0;")]
    [InlineData("ulong x=1UL<<63;return checked((sbyte)x);")]
    [InlineData("int x=-1;ulong y=checked((ulong)x);return 0;")]
    [InlineData("long x=-1L;ulong y=checked((ulong)x);return 0;")]
    [InlineData("ulong x=1UL<<63,y=0UL;return (int)(x/y);")]
    public void Runtime_overflow_and_zero_divisors_panic(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("ulong x=1;long y=x;return 0;")]
    [InlineData("long x=1;ulong y=x;return 0;")]
    [InlineData("ulong x=1;int y=1;var z=x+y;return 0;")]
    [InlineData("ulong x=1;long y=1L;var z=x+y;return 0;")]
    [InlineData("ulong x=1;sbyte y=1;var z=x+y;return 0;")]
    [InlineData("ulong x=1;var y=-x;return 0;")]
    [InlineData("var x=-18446744073709551615UL;return 0;")]
    [InlineData("ulong x=1;var y=x<<1UL;return 0;")]
    [InlineData("const ulong x=ulong.MaxValue+1UL;return 0;")]
    [InlineData("const long x=(long)ulong.MaxValue;return 0;")]
    [InlineData("var x=new[]{ulong.MaxValue,1L};return 0;")]
    [InlineData("Span<ulong> x=stackalloc[]{ulong.MaxValue,1};return 0;")]
    [InlineData("return 0;", "enum Flag:ulong{Max=ulong.MaxValue,Overflow}")]
    public void Invalid_unsigned64_programs_are_rejected(string body, string types = "")
    {
        var compilation = FrontendTests.Compile(Source(body, types:types));
        Assert.False(compilation.Success);
    }

    [Fact]
    public void Layout_and_native_ir_use_unboxed_unsigned_i64()
    {
        var compilation = FrontendTests.Compile(Source("return Work(9223372036854775808UL,3UL)?7:1;",
            "static bool Work(ulong x,ulong y){ulong a=checked(x+y);return a/y>0UL&&a%y==2UL&&(a>>1)>0UL;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal((8, 8), (TargetLayout.Get(TypeSymbol.ULong).Size, TargetLayout.Get(TypeSymbol.ULong).Alignment));
        Assert.True(TypeSymbol.ULong.IsCopy);
        Assert.Null(TargetLayout.Get(TypeSymbol.ULong).Niche);
        var ir = compilation.EmitLlvm();
        Assert.Contains("udiv i64", ir);
        Assert.Contains("urem i64", ir);
        Assert.Contains("lshr i64", ir);
        Assert.Contains("icmp ugt i64", ir);
        Assert.Contains("@llvm.uadd.with.overflow.i64", ir);
        Assert.DoesNotContain("i128", ir);
    }

    [Theory]
    [InlineData("System.ReadOnlySpan<ulong>")]
    public void Ulong_buffers_use_the_numeric_C_ABI(string parameter)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("ulong-export.sp", "public static class Api{public static int Read("+parameter+" value)=>7;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("define i32 @sharpest_export_read(ptr %a0_data, i32 %a0_length)", compilation.EmitLibraryLlvm([new("read", "Api.Read")]));
    }

    [WindowsTheory]
    [InlineData("ulong x=ulong.MaxValue,y=3UL;var pair=Math.DivRem(x,y);ulong? n=x>>63;ReadOnlySpan<ulong> data=[ulong.MaxValue,uint.MaxValue];string text=$\"{x}:{long.MinValue}:{uint.MaxValue}:{0UL}\";return pair.Quotient==6148914691236517205UL&&pair.Remainder==0UL&&n==1UL&&data[0]==x&&data[1]==4294967295UL&&x is >9223372036854775807UL&&text==\"18446744073709551615:-9223372036854775808:4294967295:0\"?7:1;", 7)]
    [InlineData("ulong x=ulong.MaxValue;return (int)checked((long)x);", 70)]
    [InlineData("ulong x=ulong.MaxValue;checked{x++;}return 0;", 70)]
    [InlineData("long x=-1L;ulong y=checked((ulong)x);return 0;", 70)]
    public async Task Native_unsigned64_execution_matches_required_results(string body, int expected)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "uint64.exe"), optimize:true);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
