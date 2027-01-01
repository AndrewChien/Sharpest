using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UInt32Tests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;"+types+"static class Program{static int Main(){"+body+"}"+members+"}";

    [Theory]
    [InlineData("const uint high=uint.MaxValue;uint value=0x80000000u;return high==4294967295U&&value==2147483648&&default(uint)==0?7:1;")]
    [InlineData("uint x=0x80000000u,y=3;return x/y==715827882u&&x%y==2u&&x>2147483647?7:1;")]
    [InlineData("uint x=0x80000000;int n=-1;return (x>>n)==1u&&(x>>>n)==1u&&(~x)==2147483647u&&(+x)==x?7:1;")]
    [InlineData("uint x=uint.MaxValue;x++;if(x!=0)return 1;x--;x+=2;x*=3;x>>=1;return x==1u?7:2;")]
    [InlineData("uint x=2147483648;byte b=2;ushort s=3;char c='A';return x+b+s+c==2147483718u&&checked(x+1)==2147483649?7:1;")]
    [InlineData("int minus=-1;uint x=unchecked((uint)minus);return unchecked((int)x)==-1&&unchecked((sbyte)x)==-1&&unchecked((ushort)x)==65535?7:1;")]
    [InlineData("uint x=uint.MaxValue;return x is >2147483647u and <=uint.MaxValue ? x switch{<2147483648u=>1,uint.MaxValue=>7,_=>2}:3;")]
    [InlineData("uint? x=uint.MaxValue;uint? y=x>>31;x--;return y==1u&&x==4294967294u&&((uint?)null+1u)==null?7:1;")]
    [InlineData("uint x=uint.MaxValue;string text=$\"{x}:{2147483648u}:{0u}\";return text==\"4294967295:2147483648:0\"?7:1;")]
    [InlineData("uint[] data={0u,2147483648u,uint.MaxValue};Span<uint> view=data;view.Reverse();List<uint> values=new(3);values.Add(data[0]);values.Add(data[1]);values.Add(data[2]);return values.Contains(uint.MaxValue)&&values.IndexOf(2147483648u)==1&&data[2]==0?7:1;")]
    [InlineData("uint x=Pick((ushort)7);return x==1u?7:1;", "static uint Pick(int x)=>1;static uint Pick(uint x)=>2;")]
    [InlineData("Cell<uint> cell=new(){Value=uint.MaxValue};ref uint item=ref cell.Value;Fill(out item);return Read(in cell.Value)==2147483648u&&Id(cell.Value)==cell.Value?7:1;", "static void Fill(out uint value){value=2147483648u;}static uint Read(in uint value)=>value;static T Id<T>(T value)where T:unmanaged=>value;", "struct Cell<T>{public T Value;}")]
    [InlineData("Flag flag=Flag.High;flag++;return flag==Flag.Next&&Flag.All>Flag.High&&unchecked((uint)(flag-Flag.High))==1u?7:1;", "", "enum Flag:uint{High=2147483648,Next,All=uint.MaxValue}")]
    [InlineData("const uint high=true?uint.MaxValue:0;var data=new[]{high,(byte)1};ReadOnlySpan<uint> view=[high,0u];Span<uint> stack=stackalloc[]{high,(byte)1};return data[0]==high&&view[1]==0&&stack[0]==high?7:1;")]
    [InlineData("uint count=3,index=2;uint[] data=new uint[count];data[index]=uint.MaxValue;return data[2]==uint.MaxValue?7:1;")]
    [InlineData("uint x=uint.MaxValue;var pair=Math.DivRem(x,3u);return Math.Min(x,2147483648u)==2147483648u&&Math.Max(x,1u)==x&&pair.Quotient==1431655765u&&pair.Remainder==0u?7:1;")]
    [InlineData("return Pick((byte)7)==1?7:1;", "static int Pick(short value)=>1;static int Pick(uint value)=>2;")]
    [InlineData("Number number=new(){Value=uint.MaxValue};return ~number==0u&&number+1==0u?7:1;", "", "struct Number{public uint Value;public static implicit operator uint(Number value)=>value.Value;}")]
    [InlineData("Value a=new(uint.MaxValue),b=new(uint.MaxValue);return a==b&&a.GetHashCode()==b.GetHashCode()?7:1;", "", "readonly record struct Value(uint Item);")]
    public void Shared_unsigned_programs_match_csharp(string body, string members = "", string types = "")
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
    [InlineData("uint x=uint.MaxValue;checked{x++;}return 0;")]
    [InlineData("uint x=0;return (int)checked(x-1u);")]
    [InlineData("uint x=65536;return (int)checked(x*x);")]
    [InlineData("uint x=uint.MaxValue;return checked((int)x);")]
    [InlineData("uint x=uint.MaxValue;return checked((sbyte)x);")]
    [InlineData("int x=-1;uint y=checked((uint)x);return 0;")]
    [InlineData("uint x=2147483648u,y=0;return (int)(x/y);")]
    [InlineData("uint[] data={7u};uint index=uint.MaxValue;return (int)data[index];")]
    public void Runtime_overflow_and_zero_divisors_panic(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("uint x=1;int y=1;var z=x+y;return 0;")]
    [InlineData("uint x=1;short y=1;var z=x+y;return 0;")]
    [InlineData("uint x=1;var z=-x;return 0;")]
    [InlineData("var z=-2147483648u;return 0;")]
    [InlineData("uint x=1;var z=x<<1u;return 0;")]
    [InlineData("uint x=-1;return 0;")]
    [InlineData("uint x=1;int y=x;return 0;")]
    [InlineData("const uint x=uint.MaxValue+1u;return 0;")]
    [InlineData("const int x=(int)uint.MaxValue;return 0;")]
    [InlineData("var data=new[]{uint.MaxValue,1};return 0;")]
    [InlineData("Span<uint> data=stackalloc[]{uint.MaxValue,1};return 0;")]
    public void Invalid_or_unavailable_numeric_operations_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP1004");
    }

    [Fact]
    public void Layout_and_native_ir_use_unboxed_unsigned_i32()
    {
        var compilation = FrontendTests.Compile(Source("return Work(2147483648u,3u)?7:1;",
            "static bool Work(uint x,uint y){uint a=checked(x+y);return a/y>0u&&a%y==2u&&(a>>1)>0u;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var type = compilation.Hir!.Functions.Single(function => function.Symbol.Name == "Work").Symbol.Parameters[0].Type;
        Assert.Equal((4, 4), (TargetLayout.Get(type).Size, TargetLayout.Get(type).Alignment));
        Assert.True(type.IsCopy);
        Assert.Null(TargetLayout.Get(type).Niche);
        var ir = compilation.EmitLlvm();
        Assert.Contains("udiv i32", ir);
        Assert.Contains("urem i32", ir);
        Assert.Contains("lshr i32", ir);
        Assert.Contains("icmp ugt i32", ir);
        Assert.Contains("@llvm.uadd.with.overflow.i32", ir);
    }

    [Theory]
    [InlineData("uint")]
    [InlineData("System.ReadOnlySpan<uint>")]
    public void Internal_uint_support_does_not_expand_the_c_export_contract(string parameter)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("uint-export.sp",
            "public static class Api{public static int Read("+parameter+" value)=>7;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("read", "Api.Read")]));
    }

    [WindowsTheory]
    [InlineData("uint x=2147483648u,y=3u;uint a=checked(x+y);string text=$\"{uint.MaxValue}:{-1}\";uint? b=x>>31;return a/y==715827883u&&a%y==2u&&b==1u&&text==\"4294967295:-1\"&&x is >2147483647u?7:1;", 7)]
    [InlineData("uint x=uint.MaxValue;return checked((sbyte)x);", 70)]
    [InlineData("uint x=uint.MaxValue;checked{x++;}return 0;", 70)]
    public async Task Native_unsigned_execution_matches_required_results(string body, int expected)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "uint32.exe"), optimize:true);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
