using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanFillPackingTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return Case("one-byte", "One", "new(){F=false}", "new(){F=true}", "!v.F", "v.F", "!v.F");
        yield return Case("two-bytes", "Two", "new(){X=7,F=false}", "new(){X=255,F=true}", "v.X==7&&!v.F", "v.X==255&&v.F", "v.X==0&&!v.F");
        yield return Case("three-byte-fallback", "Three", "new(){A=1,B=2,C=3}", "new(){A=255,B=128,C=127}", "v.A==1&&v.B==2&&v.C==3", "v.A==255&&v.B==128&&v.C==127", "v.A==0&&v.B==0&&v.C==0");
        yield return Case("four-byte-padding", "Four", "new(){Code=(char)7,F=false}", "new(){Code=(char)65535,F=true}", "v.Code==7&&!v.F", "v.Code==65535&&v.F", "v.Code==0&&!v.F");
        yield return Case("eight-byte-padding", "Pair", "new(){Tag=7,F=false,X=3}", "new(){Tag=255,F=true,X=-2147483648}", "v.Tag==7&&!v.F&&v.X==3", "v.Tag==255&&v.F&&v.X==-2147483648", "v.Tag==0&&!v.F&&v.X==0");
        yield return Case("trailing-padding", "Tail", "new(){X=3,Tag=7}", "new(){X=-1,Tag=255}", "v.X==3&&v.Tag==7", "v.X==-1&&v.Tag==255", "v.X==0&&v.Tag==0");
        yield return Case("nested-padding", "Nested", "new(){A=new(){Code=(char)7,F=false},B=(char)9,C=false}", "new(){A=new(){Code=(char)65535,F=true},B=(char)32768,C=true}", "v.A.Code==7&&!v.A.F&&v.B==9&&!v.C", "v.A.Code==65535&&v.A.F&&v.B==32768&&v.C", "v.A.Code==0&&!v.A.F&&v.B==0&&!v.C");
        yield return Case("enum-negative", "Enums", "new(){Code=(Code)7,X=3}", "new(){Code=(Code)255,X=-1}", "(int)v.Code==7&&v.X==3", "(int)v.Code==255&&v.X==-1", "(int)v.Code==0&&v.X==0");
        yield return Case("zero-size-fields", "EmptyFields", "new(){F=false}", "new(){F=true}", "!v.F", "v.F", "!v.F");
        yield return Case("wide-fallback", "Wide", "new(){A=new(){Tag=7,F=false,X=3},B=new(){Tag=9,F=true,X=5}}", "new(){A=new(){Tag=255,F=true,X=-2147483648},B=new(){Tag=128,F=false,X=2147483647}}", "v.A.Tag==7&&!v.A.F&&v.A.X==3&&v.B.Tag==9&&v.B.F&&v.B.X==5", "v.A.Tag==255&&v.A.F&&v.A.X==-2147483648&&v.B.Tag==128&&!v.B.F&&v.B.X==2147483647", "v.A.Tag==0&&!v.A.F&&v.A.X==0&&v.B.Tag==0&&!v.B.F&&v.B.X==0");
        yield return Case("niche-fallback", "Maybe", "new(){F=true,X=3}", "new(){F=false,X=-1}", "v.F.HasValue&&v.F.Value&&v.X==3", "v.F.HasValue&&!v.F.Value&&v.X==-1", "!v.F.HasValue&&v.X==0");
    }

    private static object[] Case(string name,string type,string initial,string value,string oldCheck,string valueCheck,string defaultCheck)
    {
        var source=Header+$$"""
            public static class Program {
                public static int Main(){
                    int[] counts={0,1,2,3,7,17,257};
                    for(int c=0;c<counts.Length;c++){
                        int n=counts[c];{{type}}[] values=new {{type}}[n+2];
                        for(int i=0;i<values.Length;i++)values[i]={{initial}};
                        {{type}} value={{value}};
                        values.AsSpan(1,n).Fill(value);value=default({{type}});
                        for(int i=0;i<values.Length;i++){
                            var v=values[i];
                            if(i==0||i==n+1){if(!({{oldCheck}}))return 1;}
                            else if(!({{valueCheck}}))return 2;
                        }
                        values.AsSpan(1,n).Clear();
                        for(int i=0;i<values.Length;i++){
                            var v=values[i];
                            if(i==0||i==n+1){if(!({{oldCheck}}))return 3;}
                            else if(!({{defaultCheck}}))return 4;
                        }
                    }
                    return 0;
                }
            }
            """;
        return [name,source];
    }

    private const string Header="""
        using System;
        public struct One {public bool F;}
        public struct Two {public byte X;public bool F;}
        public struct Three {public byte A;public byte B;public byte C;}
        public struct Four {public char Code;public bool F;}
        public struct Pair {public byte Tag;public bool F;public int X;}
        public struct Tail {public int X;public byte Tag;}
        public struct Nested {public Four A;public char B;public bool C;}
        public enum Code:byte {Zero=0}
        public struct Enums {public Code Code;public int X;}
        public struct Empty {}
        public struct EmptyFields {public Empty A;public bool F;public Empty B;}
        public struct Wide {public Pair A;public Pair B;}
        public struct Maybe {public bool? F;public int X;}
        """;

    [Theory]
    [MemberData(nameof(Cases))]
    public void Complete_values_and_defaults_match_csharp(string name,string source)
    {
        _=name;
        Assert.Equal(0,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);Assert.Equal(8,result.AllocationCount);Assert.Equal(8,result.DropCount);
    }

    public static IEnumerable<object[]> Native()=>Cases().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_complete_values_and_defaults_match(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return(Header+"static class Program {public static int Main(){Pair[] a=new Pair[3];a.AsSpan().Fill(new Pair{Tag=255,F=true,X=-1});if(a[2].Tag!=255||!a[2].F||a[2].X!=-1)return 1;a.AsSpan().Clear();return a[2].X+(a[2].F?1:0)+a[2].Tag;}}",["a1:24","d1"]);
        yield return(Header+"static class Program {public static int Main(){Nested[] a=new Nested[2];a.AsSpan().Fill(new Nested{A=new Four{Code=(char)65535,F=true},B=(char)32768,C=true});if(a[1].A.Code!=65535||!a[1].A.F||a[1].B!=32768||!a[1].C)return 1;a.AsSpan().Clear();return a[1].A.Code+a[1].B+(a[1].C?1:0);}}",["a1:16","d1"]);
        yield return(Header+"static class Program {public static int Main(){Maybe[] a=new Maybe[2];a.AsSpan().Fill(new Maybe{F=true,X=-1});a.AsSpan().Clear();return a[1].F.HasValue?1:a[1].X;}}",["a1:16","d1"]);
    }
}
