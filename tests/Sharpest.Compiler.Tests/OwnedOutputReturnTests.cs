using System.Text.RegularExpressions;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OwnedOutputReturnTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["leaf","Leaf","value=New(n);","Leaf x;Fill(7,out x);return x.Value;",1,true];
        yield return ["replace","Leaf","value=New(3);value=New(n);","Leaf x=New(1);Fill(7,out x);return x.Value;",3,true];
        yield return ["branches","Leaf","if(n>0){value=New(n);return;}value=New(7);","Leaf x;Fill(0,out x);return x.Value;",1,true];
        yield return ["loop","Leaf","value=New(0);for(int i=0;i<n;i++)value=New(i+1);","Leaf x;Fill(7,out x);return x.Value;",8,true];
        yield return ["alias","Leaf","value=New(1);ref Leaf alias=ref value;alias=New(n);","Leaf x;Fill(7,out x);return x.Value;",2,true];
        yield return ["forward","Leaf","Make(out value,n);","Leaf x;Fill(7,out x);return x.Value;",1,true];
        yield return ["recursive","Leaf","if(n==0){value=New(7);return;}Fill(n-1,out value);","Leaf x;Fill(3,out x);return x.Value;",1,true];
        yield return ["fieldwise","Owner","value.Left=New(2);value.Right=New(4);value.Tag=1;","Owner x;Fill(0,out x);return x.Left.Value+x.Right.Value+x.Tag;",2,true];
        yield return ["array","int[]","value=new int[]{n};","int[] x;Fill(7,out x);return x[0];",1,true];
        yield return ["owned-array","Leaf[]","value=new Leaf[]{New(n)};","Leaf[] x;Fill(7,out x);return x[0].Value;",2,true];
        yield return ["list","List<int>","value=new(1);value.Add(n);","List<int> x;Fill(7,out x);return x[0];",1,true];
        yield return ["text","string","value=\"seven\";","string x;Fill(7,out x);return x==\"seven\"?7:0;",0,true];
        yield return ["nullable-handle","Leaf?","value=n>0?New(n):null;","Leaf? x;Fill(7,out x);return x switch{Leaf leaf=>leaf.Value,_=>0};",1,true];
        yield return ["large-variant","Owner?","value=new Owner{Left=New(2),Right=New(4),Tag=1};","Owner? x;Fill(0,out x);return x switch{Owner owner=>owner.Left.Value+owner.Right.Value+owner.Tag,_=>0};",2,false];
        yield return ["field-destination","Leaf","value=New(n);","Holder h=NewHolder(1);Fill(h.Tag+6,out h.Child);return h.Child.Value;",3,true];
        yield return ["element-destination","Leaf","value=New(n);","Leaf[] a={New(1)};int i=0;Fill(7,out a[i++]);return a[0].Value+i-1;",3,true];
    }

    private static string Source(string type,string body,string main)=>OutParameterCases.Source(main,
        "[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static void Fill(int n,out "+type+" value){"+body+"}");

    [Theory] [MemberData(nameof(Cases))]
    public void Values_and_resources(string name,string type,string body,string main,int allocations,bool direct)
    {
        _=name;_=direct;var source=Source(type,body,main);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }

    [Theory] [MemberData(nameof(Cases))]
    public void Internal_outputs_use_the_value_result_when_supported(string name,string type,string body,string main,int allocations,bool direct)
    {
        _=name;_=allocations;var c=FrontendTests.Compile(Source(type,body,main));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var header=Regex.Match(c.EmitLlvm(),@"; Program.Fill\r?\n([^\r\n]+)").Groups[1].Value;
        Assert.NotEmpty(header);Assert.Equal(!direct,header.Contains("%a1",StringComparison.Ordinal));
        Assert.Equal(!direct,header.StartsWith("define internal void",StringComparison.Ordinal));
    }

    public static IEnumerable<object[]> NativeCases()=>Cases().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    [WindowsTheory] [MemberData(nameof(NativeCases))]
    public async Task Native_values(string name,string type,string body,string main,int allocations,bool direct,bool optimize)
    {
        _=allocations;_=direct;var c=FrontendTests.Compile(Source(type,body,main));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var d=new TestDirectory();var b=await NativeBuild.BuildAsync(c,Path.Combine(d.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(b.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("static bool Fill(out Leaf value){value=New(7);return true;}")]
    [InlineData("static void Fill(out Leaf value,out int tag){value=New(7);tag=0;}")]
    [InlineData("static void Fill(out int value){value=7;}")]
    public void Existing_value_and_multiple_output_conventions_remain(string helper)
    {
        var c=FrontendTests.Compile(OutParameterCases.Source("return 7;",helper));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var header=Regex.Match(c.EmitLlvm(),@"; Program.Fill\r?\n([^\r\n]+)").Groups[1].Value;
        Assert.Contains("ptr noalias nocapture %a0",header);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Generic_receiver_and_iterator_outputs(bool optimize)
    {
        var generic=OutParameterCases.Source("Leaf first=New(7);Transfer(first,out var x);return x.Value;",
            "static void Transfer<T>(T first,out T value){value=first;}");
        var receiver=OutParameterCases.Source("Builder builder=new();builder.Fill(7,out var x);return x.Value;")+
            "struct Builder{[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public void Fill(int n,out Leaf value){value=new Leaf{Value=n};}}";
        var iterator=OutParameterCases.Source("OwnedIterator<Leaf> x;Fill(out x);foreach(var item in x)return item.Value;return 0;",
            "static void Fill(out OwnedIterator<Leaf> value){Leaf[] a={New(7)};value=a.IntoIter();}");
        using var d=new TestDirectory();
        foreach(var (source,allocations,name) in new[]{(generic,1,"generic"),(receiver,1,"receiver"),(iterator,2,"iterator")})
        {
            if(name!="iterator")Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
            var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
            var r=c.InterpretWithResources();Assert.Equal(7,r.ExitCode);Assert.Equal(allocations,r.AllocationCount);Assert.Equal(allocations,r.DropCount);
            var b=await NativeBuild.BuildAsync(c,Path.Combine(d.Path,name+".exe"),optimize);
            Assert.Equal(7,(await ProcessRunner.RunAsync(b.ExecutablePath,[])).ExitCode);
        }
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Leaf","value=New(3);value=New(n);","Leaf x=New(1);Fill(7,out x);return x.Value;"),["a1:4","d1","a2:4","a3:4","d2","d3"]);
        yield return (Source("Owner","value.Left=New(2);value.Right=New(4);value.Tag=1;","Owner x;Fill(0,out x);return x.Tag;"),["a1:4","a2:4","d1","d2"]);
    }
}
