using System.Text.RegularExpressions;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MethodImplTests
{
    [Theory]
    [InlineData("using System.Runtime.CompilerServices;", "MethodImpl(MethodImplOptions.NoInlining)")]
    [InlineData("using System.Runtime.CompilerServices;", "MethodImplAttribute(MethodImplOptions.NoInlining)")]
    [InlineData("", "System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)")]
    [InlineData("", "global::System.Runtime.CompilerServices.MethodImplAttribute(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)")]
    public void Standard_names_bind_to_method_metadata(string imports,string attribute)
    {
        var source=imports+"static class Program{["+attribute+"] static int Add(int n)=>n+1;static int Main()=>Add(6);}";
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));Assert.Equal(7,c.Interpret());
        var method=Assert.Single(c.Hir!.Functions,f=>f.Symbol.Name=="Add").Symbol;
        Assert.True(method.NoInlining);Assert.False(c.Hir!.EntryPoint!.NoInlining);
        Assert.Contains($"@s{method.Id}(i32 %a0) noinline {{",c.EmitLlvm());
    }

    private const string Source="""
        using System;using System.Runtime.CompilerServices;using Sharpest.CompilerServices;
        struct Counter{
            public int X;
            [MethodImpl(MethodImplOptions.NoInlining)] public int Add(int x){X+=x;return X;}
            [ReadOnlyReceiver,MethodImpl(MethodImplOptions.NoInlining)] public int Read()=>X;
        }
        class Node{public int X;}
        static class Program{
            [MethodImpl(MethodImplOptions.NoInlining)] static int Work(ref int x,int n){x=x*10+n;return x;}
            [MethodImpl(MethodImplOptions.NoInlining)] static Node Pass(Node n)=>n;
            [MethodImpl(MethodImplOptions.NoInlining)] static ref readonly int Pick(in int x)=>ref x;
            [MethodImpl(MethodImplOptions.NoInlining)] static int Recursive(int n)=>n==0?0:Recursive(n-1)+1;
            static int Main(){
                int x=0;int a=Work(ref x,2);int b=Work(ref x,3);
                Counter c=new(){X=4};int d=c.Add(3);int e=c.Read();
                Node value=Pass(new(){X=7});ref readonly int r=ref Pick(in value.X);
                return a==2&&b==23&&x==23&&d==7&&e==7&&r==7&&Recursive(5)==5?0:1;
            }
        }
        """;

    [Fact]
    public void Calls_keep_reference_effects_ownership_and_evaluation_order()
    {
        var c=FrontendTests.Compile(Source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(Source,InstanceMethodTests.AttributeSupport));
        var value=c.InterpretWithResources();Assert.Equal(0,value.ExitCode);Assert.Equal(value.AllocationCount,value.DropCount);
        Assert.Equal(6,c.Hir!.Functions.Count(f=>f.Symbol.NoInlining));
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_calls_and_actual_function_attributes_are_preserved(bool optimize)
    {
        var c=FrontendTests.Compile(Source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,"noinline.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        var ir=File.ReadAllText(Path.ChangeExtension(build.ExecutablePath,".codegen.ll"));
        var work=c.Hir!.Functions.Single(f=>f.Symbol.Name=="Work").Symbol;
        var definition=Regex.Match(ir,@"(?m)^define[^\n]*@s"+work.Id+@"\([^\n]*");
        Assert.True(definition.Success,ir);
        var group=Regex.Match(definition.Value,@"#(\d+)");Assert.True(group.Success,definition.Value);
        Assert.Matches(@"(?m)^attributes #"+group.Groups[1].Value+@" = \{[^\n]*\bnoinline\b",ir);
        Assert.Matches(@"call[^\n]*@s"+work.Id+@"\(",ir);
    }

    [Theory]
    [InlineData("MethodImpl()")]
    [InlineData("MethodImpl(MethodImplOptions.AggressiveInlining)")]
    [InlineData("MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)")]
    [InlineData("MethodImpl(8)")]
    [InlineData("MethodImpl(methodImplOptions:MethodImplOptions.NoInlining)")]
    [InlineData("MethodImpl(Value=MethodImplOptions.NoInlining)")]
    [InlineData("MethodImpl(MethodImplOptions.NoInlining,MethodImplOptions.NoInlining)")]
    [InlineData("MethodImpl(MethodImplOptions.NoInlining),MethodImpl(MethodImplOptions.NoInlining)")]
    [InlineData("return:MethodImpl(MethodImplOptions.NoInlining)")]
    [InlineData("method:MethodImpl(MethodImplOptions.NoInlining)")]
    [InlineData("Other.MethodImpl(MethodImplOptions.NoInlining)")]
    [InlineData("MethodImpl(Other.MethodImplOptions.NoInlining)")]
    [InlineData("MethodImpl(MethodImplOptions.NoInlining<int>)")]
    [InlineData("MethodImpl(Options)")]
    public void Unsupported_forms_are_checked_on_unused_methods(string attribute)
    {
        var c=FrontendTests.Compile("using System.Runtime.CompilerServices;static class Program{["+attribute+"] static int Unused()=>0;static int Main()=>0;}");
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP0002");Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Theory]
    [InlineData("enum MethodImplOptions{NoInlining}","MethodImpl(MethodImplOptions.NoInlining)")]
    [InlineData("class MethodImplAttribute{}","MethodImpl(MethodImplOptions.NoInlining)")]
    [InlineData("class MethodImpl{}","MethodImpl(MethodImplOptions.NoInlining)")]
    [InlineData("","MethodImpl(MethodImplOptions.NoInlining)")]
    public void Shadowed_or_unimported_BCL_names_are_rejected(string declaration,string attribute)
    {
        var imports=declaration.Length==0?"":"using System.Runtime.CompilerServices;";
        var c=FrontendTests.Compile(imports+"namespace N{"+declaration+"static class Program{["+attribute+"] static int Add()=>7;static int Main()=>Add();}}");
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP0002");
    }

    [Fact]
    public void Namespace_import_and_fully_qualified_escape_from_shadowing_work()
    {
        var c=FrontendTests.Compile("namespace N{using System.Runtime.CompilerServices;enum MethodImplOptions{NoInlining}static class Program{[MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]static int Add()=>7;static int Main()=>Add();}}");
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));Assert.Equal(7,c.Interpret());
    }
}
