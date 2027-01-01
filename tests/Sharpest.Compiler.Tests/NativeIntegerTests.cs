using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NativeIntegerTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;"+types+"static class Program{static int Main(){"+body+"}"+members+"}";

    [Theory]
    [InlineData("nint x=nint.MinValue,y=nint.MaxValue;nuint u=nuint.MaxValue;return (long)x==long.MinValue&&(long)y==long.MaxValue&&(ulong)u==ulong.MaxValue&&nint.Size==8&&nuint.Size==8&&default(nint)==0?7:1;")]
    [InlineData("unsafe{return sizeof(nint)==8&&sizeof(nuint)==8?7:1;}")]
    [InlineData("IntPtr x=1;System.UIntPtr y=2u;global::System.IntPtr z=x;return z+x==2&&y==2u?7:1;")]
    [InlineData("Signed x=2;Unsigned y=3;return x==2&&y==3&&Signed.Size==8?7:1;", "", "using Signed=nint;using Unsigned=global::System.UIntPtr;")]
    [InlineData("int x=-2;byte b=3;char c='A';nint a=x;long result=a+b+c;uint u=uint.MaxValue;nuint n=u;ulong w=n;return result==66&&w==4294967295UL?7:1;")]
    [InlineData("nint a=-1;uint b=uint.MaxValue;var c=a+b;return Pick(c)==2&&c==4294967294L&&Pick(a)==1?7:1;", "static int Pick(nint x)=>1;static int Pick(long x)=>2;")]
    [InlineData("nuint a=1;var b=a+1L;var c=a+1;return Pick(b)==2&&Pick(c)==1?7:1;", "static int Pick(nuint x)=>1;static int Pick(ulong x)=>2;")]
    [InlineData("nint x=nint.MaxValue;x++;if(x!=nint.MinValue)return 1;x--;x-=1;x*=2;return x==-4?7:1;")]
    [InlineData("nuint x=nuint.MaxValue;x++;if(x!=0)return 1;x--;return x/3==6148914691236517205UL&&x%3==0?7:1;")]
    [InlineData("nint x=-1;int n=63;nuint u=nuint.MaxValue;return (x>>n)==-1&&(x>>>n)==1&&(x<<64)==x&&(u>>n)==1&&(+u)==u&&~u==0&&(-x)==1?7:1;")]
    [InlineData("long a=long.MinValue;ulong b=ulong.MaxValue;nint x=checked((nint)a);nuint y=checked((nuint)b);return (long)x==a&&(ulong)y==b&&unchecked((nint)y)==-1&&unchecked((nuint)x)==9223372036854775808UL?7:1;")]
    [InlineData("const nint a=2;const nuint b=uint.MaxValue;const nint c=(nint)2+3;return a==2&&b==4294967295UL&&c==5&&Optional()==5?7:1;", "static nint Optional(nint x=5)=>x;")]
    [InlineData("const nuint a=(nuint)2147483647+1;return a==2147483648UL&&((nuint)1|(nuint)4294967294u)==uint.MaxValue?7:1;")]
    [InlineData("nint a=(nint)1>>32;nuint b=(nuint)1>>32;nint c=(nint)1<<32;return a==1&&b==1&&c==4294967296L?7:1;")]
    [InlineData("nint a=checked((nint)int.MaxValue+1);nuint b=unchecked((nuint)0-1);return a==2147483648L&&b==nuint.MaxValue?7:1;")]
    [InlineData("nint? a=nint.MinValue;nuint? b=nuint.MaxValue;return (a>>>63)==1&&(b>>63)==1&&((nint?)null+1)==null?7:1;")]
        [InlineData("nint x=-2;nuint y=5;return x switch{ -2=>y switch{5=>7,_=>1},_=>1};")]
    [InlineData("nint x=5;return x is >=0 and <=10?7:1;")]
    [InlineData("nuint x=nuint.MaxValue;return (x,1) switch{(>0,1)=>7,(_,_)=>1};")]
    [InlineData("return Pick(~new Number())==2&&Pick(new Number()+1)==2?7:1;", "static int Pick(nint x)=>1;static int Pick(long x)=>2;", "struct Number{public static implicit operator nint(Number x)=>1;}")]
    [InlineData("nint x=1;return Pick(x+new Number())==1?7:1;", "static int Pick(nint x)=>1;static int Pick(long x)=>2;", "struct Number{public static implicit operator nint(Number x)=>1;}")]
    [InlineData("nint x=nint.MinValue;nuint y=nuint.MaxValue;string t=$\"{x}:{y}\";return t==\"-9223372036854775808:18446744073709551615\"?7:1;")]
    [InlineData("var a=new[]{(nint)1,2};Span<nint> s=a;s.Reverse();List<nuint> list=new(1);list.Add(nuint.MaxValue);Span<nuint> stack=stackalloc[]{(nuint)1,2u};return a[0]==2&&list.Contains(nuint.MaxValue)&&stack[1]==2?7:1;")]
    [InlineData("ReadOnlySpan<nuint> data=[1u,4294967295u];return data[1]==4294967295UL?7:1;")]
    [InlineData("Box<nuint> b=new(){Value=1};ref nuint r=ref b.Value;Fill(out r);nuint saved=Id(r);return Read(in b.Value)==nuint.MaxValue&&saved==b.Value?7:1;", "static void Fill(out nuint x){x=nuint.MaxValue;}static nuint Read(in nuint x)=>x;static T Id<T>(T x)where T:unmanaged=>x;", "struct Box<T>{public T Value;}")]
    [InlineData("Value a=new(nint.MinValue,nuint.MaxValue),b=new(nint.MinValue,nuint.MaxValue);return a==b&&a.GetHashCode()==b.GetHashCode()?7:1;", "", "readonly record struct Value(nint Signed,nuint Unsigned);")]
    [InlineData("return Pick((byte)1)==1&&Pick((nint)1)==1&&Pick((nuint)1)==2?7:1;", "static int Pick(nint x)=>1;static int Pick(nuint x)=>2;")]
    [InlineData("Number x=new(){Value=nuint.MaxValue};return (x+1)==0&&~x==0?7:1;", "", "struct Number{public nuint Value;public static implicit operator nuint(Number x)=>x.Value;}")]
    public void Native_integer_values_match_csharp_on_x64(string body, string members = "", string types = "")
    {
        var source = Source(body, members, types);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, allowUnsafe:true));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("nint x=nint.MaxValue;checked{x++;}return 0;")]
    [InlineData("nuint x=nuint.MaxValue;checked{x++;}return 0;")]
    [InlineData("nint x=-1;nuint y=checked((nuint)x);return 0;")]
    [InlineData("nuint x=nuint.MaxValue;nint y=checked((nint)x);return 0;")]
    [InlineData("nuint x=nuint.MaxValue;return checked((int)x);")]
    [InlineData("nint x=nint.MinValue,y=-1;return (int)(x/y);")]
    [InlineData("nuint x=1,y=0;return (int)(x/y);")]
    public void Native_integer_failures_panic(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("long x=1;nint y=x;return 0;")]
    [InlineData("uint x=1;nint y=x;return 0;")]
    [InlineData("ulong x=1;nuint y=x;return 0;")]
    [InlineData("nuint x=1;long y=x;return 0;")]
    [InlineData("nint x=1;nuint y=x;return 0;")]
    [InlineData("nint x=1;nuint y=1;var z=x+y;return 0;")]
    [InlineData("nint x=1;var z=x+1UL;return 0;")]
    [InlineData("nuint x=1;long y=1;var z=x+y;return 0;")]
    [InlineData("nuint x=1;var z=-x;return 0;")]
    [InlineData("const nint x=(nint)2147483648L;return 0;")]
    [InlineData("const nuint x=unchecked((nuint)(-1));return 0;")]
    [InlineData("const nint x=nint.MaxValue;return 0;")]
    [InlineData("const int x=nint.Size;return 0;")]
    [InlineData("nuint x=1;var y=x+nint.Size;return 0;")]
    [InlineData("unsafe{nuint x=1;var y=x+sizeof(nint);return 0;}")]
    [InlineData("unsafe{const int x=sizeof(nint);return 0;}")]
    [InlineData("var x=new[]{(nint)1,1u};return 0;")]
    [InlineData("return sizeof(nuint);")]
    [InlineData("return 0;", "enum Invalid:nint{One}")]
    public void Invalid_native_integer_programs_are_rejected(string body, string types = "") =>
        Assert.False(FrontendTests.Compile(Source(body, types:types)).Success);

    [Fact]
    public void Native_integer_layout_and_ir_follow_the_x64_target()
    {
        foreach(var type in new[]{TypeSymbol.NInt,TypeSymbol.NUInt})
        {
            Assert.Equal((8,8), (TargetLayout.Get(type).Size, TargetLayout.Get(type).Alignment));
            Assert.True(type.IsCopy);
            Assert.Null(TargetLayout.Get(type).Niche);
        }
        Assert.NotSame(TypeSymbol.Long, TypeSymbol.NInt);
        Assert.NotSame(TypeSymbol.ULong, TypeSymbol.NUInt);
        var compilation=FrontendTests.Compile(Source("return Work(9,2)?7:1;", "static bool Work(nint x,nuint y){nint a=checked(x+1);nuint b=checked(y+1);return a/2>0&&b/2>0&&(b>>1)>0&&a>0;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        Assert.Contains("sdiv i64",ir);
        Assert.Contains("udiv i64",ir);
        Assert.Contains("lshr i64",ir);
        Assert.Contains("@llvm.sadd.with.overflow.i64",ir);
        Assert.Contains("@llvm.uadd.with.overflow.i64",ir);
    }

    [Theory]
    [InlineData("System.ReadOnlySpan<nuint>")]
    public void Native_integer_buffers_use_the_numeric_C_ABI(string type)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("native-export.sp","public static class Api{public static int Read("+type+" value)=>7;}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("define i32 @sharpest_export_read(ptr %a0_data, i32 %a0_length)", compilation.EmitLibraryLlvm([new("read", "Api.Read")]));
    }

    [WindowsTheory]
    [InlineData("nint x=nint.MinValue;nuint y=nuint.MaxValue;ReadOnlySpan<nuint> a=[1u,4294967295u];nint? z=x;string t=$\"{x}:{y}\";return (x>>>63)==1&&y/3==6148914691236517205UL&&a[1]==4294967295UL&&z==x&&t==\"-9223372036854775808:18446744073709551615\"&&((nint)1>>32)==1?7:1;",7)]
    [InlineData("nint x=-1;nuint y=checked((nuint)x);return 0;",70)]
    [InlineData("nuint x=nuint.MaxValue;checked{x++;}return 0;",70)]
    public async Task Native_integer_release_execution_matches_expected_results(string body,int expected)
    {
        var compilation=FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"native-integer.exe"),optimize:true);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[],timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
