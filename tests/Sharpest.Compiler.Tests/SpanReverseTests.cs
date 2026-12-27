using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanReverseTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return Case("empty", "Span<int>.Empty.Reverse();return 7;",7,0);
        yield return Case("single", "int[] a={7};a.AsSpan().Reverse();return a[0];",7,1);
        yield return Case("odd", "int[] a={3,5,7};a.AsSpan().Reverse();return a[0]*100+a[1]*10+a[2]-753;",0,1);
        yield return Case("even-slice", "int[] a={11,3,5,7,9,13};a.AsSpan(1,4).Reverse();return a[0]==11&&a[1]==9&&a[2]==7&&a[3]==5&&a[4]==3&&a[5]==13?0:1;",0,1);
        yield return Case("range", "int[] a={11,3,5,7,13};Span<int> s=a;s[1..^1].Reverse();return a[0]==11&&a[1]==7&&a[2]==5&&a[3]==3&&a[4]==13?0:1;",0,1);
        yield return Case("empty-end", "int[] a={3,5};a.AsSpan(2).Reverse();return a[0]+a[1];",8,1);
        yield return Case("receiver-once", "int[] a={3,5};int calls=0;View(a,ref calls).Reverse();return calls==1&&a[0]==5&&a[1]==3?0:1;",0,1);
        yield return Case("empty-receiver-once", "int calls=0;View(Span<int>.Empty,ref calls).Reverse();return calls;",1,0);
        yield return Case("byte", "byte[] a={0,128,255};a.AsSpan().Reverse();return a[0]==255&&a[1]==128&&a[2]==0?0:1;",0,1);
        yield return Case("char-code-units", "char[] a={(char)0xd800,(char)65535,(char)0xdc00};a.AsSpan().Reverse();return a[0]==(char)0xdc00&&a[1]==(char)65535&&a[2]==(char)0xd800?0:1;",0,1);
        yield return Case("bool", "bool[] a={true,false,false};a.AsSpan().Reverse();return !a[0]&&!a[1]&&a[2]?0:1;",0,1);
        yield return Case("nullable-bool", "bool?[] a={true,null,false,null};a.AsSpan().Reverse();return !a[0].HasValue&&a[1].HasValue&&!a[1].Value&&!a[2].HasValue&&a[3].Value?0:1;",0,1);
        yield return Case("nullable-int", "int?[] a={null,-2147483648,2147483647};a.AsSpan().Reverse();return a[0].Value==2147483647&&a[1].Value==-2147483648&&!a[2].HasValue?0:1;",0,1);
        yield return Case("enum", "Code[] a={(Code)0,(Code)128,(Code)255};a.AsSpan().Reverse();return (int)a[0]==255&&(int)a[1]==128&&(int)a[2]==0?0:1;",0,1);
        yield return Case("pair-snapshot", "Pair[] a={new(){Tag=3,Flag=true,X=7},new(){Tag=5,Flag=false,X=11}};Pair saved=a[0];a.AsSpan().Reverse();a[1].X=99;return a[0].Tag==5&&!a[0].Flag&&a[0].X==11&&a[1].Tag==3&&a[1].Flag&&saved.X==7?0:1;",0,1);
        yield return Case("nested-niche", "Maybe[] a={new(){Flag=null,Code=3},new(){Flag=true,Code=5},new(){Flag=false,Code=7}};a.AsSpan().Reverse();return a[0].Flag.HasValue&&!a[0].Flag.Value&&a[0].Code==7&&a[1].Flag.Value&&a[1].Code==5&&!a[2].Flag.HasValue&&a[2].Code==3?0:1;",0,1);
        yield return Case("wide", "Wide[] a=new Wide[3];for(int i=0;i<3;i++){a[i]=new(){Left=new(){Tag=(byte)i,Flag=i==1,X=i+3},Right=new(){Tag=(byte)(i+7),Flag=i!=1,X=i+11}};}a.AsSpan().Reverse();for(int i=0;i<3;i++){int j=2-i;if(a[i].Left.Tag!=(byte)j||a[i].Left.Flag!=(j==1)||a[i].Left.X!=j+3||a[i].Right.Tag!=(byte)(j+7)||a[i].Right.Flag!=(j!=1)||a[i].Right.X!=j+11)return 1;}return 0;",0,1);
        yield return Case("zero-sized", "Empty[] a=new Empty[7];a.AsSpan(1,5).Reverse();return a.Length;",7,0);
        yield return Case("zero-sized-receiver", "int calls=0;Empty[] a=new Empty[3];EmptyView(a,ref calls).Reverse();return calls;",1,0);
        yield return Case("list-prefix", "List<int> a=new(7);a.Add(3);a.Add(5);a.Add(7);CollectionsMarshal.AsSpan(a).Reverse();a.Add(11);return a.Count==4&&a.Capacity==7&&a[0]==7&&a[1]==5&&a[2]==3&&a[3]==11?0:1;",0,1);
        yield return Case("returned-view", "int[] a={3,5,7};Last(a).Reverse();return a[0]==3&&a[1]==7&&a[2]==5?0:1;",0,1);
        yield return Case("conditional", "int[] a={3,5};int[] b={7,11};Span<int> x=a;Span<int> y=b;(Choose()?x:y).Reverse();return a[0]==5&&a[1]==3&&b[0]==7&&b[1]==11?0:1;",0,2);
        yield return Case("field", "Box b=new(){Values=new int[]{3,5}};b.Values.AsSpan().Reverse();return b.Values[0]==5&&b.Values[1]==3?0:1;",0,2);
        yield return Case("temporary-owner", "Make().AsSpan().Reverse();return 7;",7,1);
        yield return Case("generic", "int[] a={3,5};Reverse(a.AsSpan());return a[0]==5&&a[1]==3?0:1;",0,1);
        yield return Case("user-method", "Faux x=new();x.Reverse();return x.Value;",7,0);
        yield return Case("stack-matrix", "Span<int> a=stackalloc int[259];for(int k=0;k<71;k++){int n=k<68?k:255+k-68;for(int i=0;i<a.Length;i++)a[i]=i*31-17;a.Slice(1,n).Reverse();for(int i=0;i<a.Length;i++){int j=i>=1&&i<=n?n+1-i:i;if(a[i]!=j*31-17)return 1;}a.Slice(1,n).Reverse();for(int i=0;i<a.Length;i++){if(a[i]!=i*31-17)return 2;}}return 0;",0,0);
        yield return Case("pair-matrix", "Pair[] a=new Pair[259];for(int k=0;k<71;k++){int n=k<68?k:255+k-68;for(int i=0;i<a.Length;i++)a[i]=new(){Tag=(byte)(i*13),Flag=(i&1)!=0,X=i*31-17};a.AsSpan(1,n).Reverse();for(int i=0;i<a.Length;i++){int j=i>=1&&i<=n?n+1-i:i;if(a[i].Tag!=(byte)(j*13)||a[i].Flag!=((j&1)!=0)||a[i].X!=j*31-17)return 1;}}return 0;",0,1);
        yield return Case("wide-matrix", "Wide[] a=new Wide[259];for(int k=0;k<71;k++){int n=k<68?k:255+k-68;for(int i=0;i<a.Length;i++)a[i]=new Wide(){Left=new(){Tag=(byte)i,Flag=(i&1)!=0,X=i*31-17},Right=new(){Tag=(byte)(i*7),Flag=(i&2)!=0,X=i*17+3}};a.AsSpan(1,n).Reverse();for(int i=0;i<a.Length;i++){int j=i>=1&&i<=n?n+1-i:i;if(a[i].Left.Tag!=(byte)j||a[i].Left.Flag!=((j&1)!=0)||a[i].Left.X!=j*31-17||a[i].Right.Tag!=(byte)(j*7)||a[i].Right.Flag!=((j&2)!=0)||a[i].Right.X!=j*17+3)return 1;}}return 0;",0,1);
        yield return Case("nullable-wide-matrix", "Wide?[] a=new Wide?[259];for(int k=0;k<71;k++){int n=k<68?k:255+k-68;for(int i=0;i<a.Length;i++)a[i]=i%3==0?null:new Wide(){Left=new(){Tag=(byte)i,Flag=(i&1)!=0,X=i*31-17},Right=new(){Tag=(byte)(i*7),Flag=(i&2)!=0,X=i*17+3}};a.AsSpan(1,n).Reverse();for(int i=0;i<a.Length;i++){int j=i>=1&&i<=n?n+1-i:i;if(j%3==0){if(a[i].HasValue)return 3;continue;}if(!a[i].HasValue)return 4;if(a[i].Value.Left.Tag!=(byte)j||a[i].Value.Left.Flag!=((j&1)!=0)||a[i].Value.Left.X!=j*31-17||a[i].Value.Right.Tag!=(byte)(j*7)||a[i].Value.Right.Flag!=((j&2)!=0)||a[i].Value.Right.X!=j*17+3)return 1;}}return 0;",0,1);
    }

    private static object[] Case(string name,string body,int expected,int allocations)=>[name,Source(body),expected,allocations];
    public static IEnumerable<object[]> Native()=>Cases().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    public static string Source(string body)=>"""
        using System;
        using System.Collections.Generic;
        using System.Runtime.InteropServices;
        public struct Pair {public byte Tag;public bool Flag;public int X;}
        public struct Wide {public Pair Left;public Pair Right;}
        public struct Maybe {public bool? Flag;public int Code;}
        public struct Empty {}
        public enum Code:byte {One=1}
        public class Leaf {public int Value;}
        public struct Entry {public Leaf Value;}
        public class Box {public int[] Values;}
        public struct Faux {public int Value;public void Reverse(){Value=7;}}
        public static class Program {
            static Span<int> View(Span<int> a,ref int calls){calls+=1;return a;}
            static Span<Empty> EmptyView(Span<Empty> a,ref int calls){calls+=1;return a;}
            static Span<int> Last(Span<int> a)=>a.Slice(1);
            static int[] Make()=>new int[]{3,5};
            static bool Choose()=>true;
            static void Reverse<T>(Span<T> values) where T:unmanaged {values.Reverse();}
            public static int Main(){
        """+body+"}}";

    [Theory]
    [MemberData(nameof(Cases))]
    public void Reverse_matches_csharp_without_allocating(string name,string source,int expected,int allocations)
    {
        _=name;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        // The finite length matrices deliberately execute more than the default million HIR steps.
        var result=compilation.InterpretWithResources(stepLimit:10_000_000);
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_reverse_matches_complete_results(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("int[] a={3};ReadOnlySpan<int> s=a;s.Reverse();return 0;","OWN2006")]
    [InlineData("int[] a={3};a.AsSpan().Reverse(7);return 0;","SHP3048")]
    [InlineData("int[] a={3};a.AsSpan().Reverse(value:7);return 0;","SHP3048")]
    [InlineData("int[] a={3};Span<int> s=a;ReadOnlySpan<int> t=s;s.Reverse();return t[0];","OWN2002")]
    [InlineData("int[] a={3};Span<int> s=a;ref int x=ref s[0];s.Reverse();return x;","OWN2002")]
    [InlineData("int[] a={3};Span<int> s=a;s.Reverse();a=new int[]{7};return s[0];","OWN2002")]
    public void Invalid_arguments_and_permissions_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(body));
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Reverse_requires_an_initialized_view_handle()
    {
        var location=new SourceLocation("reverse.sp",1,1);
        var view=new Slot(0,"view",new SpanTypeSymbol(TypeSymbol.Int,false),location);
        var main=new FunctionSymbol(0,"Main","Program",TypeSymbol.Int,[],location);
        var block=new LirBlock(0){Terminator=new LirReturn(Operand.Int(0),location)};
        block.Instructions.Add(new LirSpanReverse(new(view,[]),location));
        var diagnostics=new DiagnosticBag();
        DefiniteAssignment.Check(new([new(main,[view],[block])],main,[]),diagnostics);
        Assert.Contains(diagnostics.Items,d=>d.Code=="SHP2001");
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_primitive_matches_every_byte_and_preserves_sentinels(bool optimize)
    {
        using var directory=new TestDirectory();
        var dll=await BuildPrimitiveAsync(optimize,directory);
        var names=PrimitiveNames;
        var module=NativeLibrary.Load(dll);
        try
        {
            foreach(var name in names)
            {
                var reverse=Marshal.GetDelegateForFunctionPointer<Reverse>(NativeLibrary.GetExport(module,name));
                reverse(0,0);
                // Neither an empty nor a single-element view may dereference its pointer.
                reverse((nint)1,0);
                reverse((nint)1,1);
                int size=name=="Wide"?16:name=="Pairs"?8:name=="Ints"?4:name=="Chars"?2:1;
                foreach(int offset in new[]{0,1,7})
                foreach(int length in Enumerable.Range(0,68).Concat(new[]{255,256,257,4096}))
                {
                    byte[] values=new byte[(offset+length+7)*size];
                    for(int i=0;i<values.Length;i++)values[i]=(byte)(i*31+17);
                    if(name=="Bools")for(int i=0;i<values.Length;i++)values[i]&=1;
                    if(name=="Nullable")for(int i=0;i<values.Length;i++)values[i]=(byte)(i%3);
                    if(name is "Pairs" or "Wide")for(int i=1;i<values.Length;i+=8)values[i]&=1;
                    byte[] expected=(byte[])values.Clone();
                    for(int i=0;i<length;i++)
                        Array.Copy(values,(offset+length-1-i)*size,expected,(offset+i)*size,size);
                    var pinned=GCHandle.Alloc(values,GCHandleType.Pinned);
                    try
                    {
                        reverse(pinned.AddrOfPinnedObject()+offset*size,length);
                        if(name is "Pairs" or "Wide")
                        {
                            // Padding has no language value; check every field and all outside bytes.
                            for(int i=offset*size;i<(offset+length)*size;i++)
                                if(i%8 is 2 or 3)expected[i]=values[i];
                        }
                        Assert.Equal(expected,values);
                        reverse(pinned.AddrOfPinnedObject()+offset*size,length);
                    }
                    finally{pinned.Free();}
                    for(int i=0;i<values.Length;i++)
                    {
                        if((name is "Pairs" or "Wide")&&i>=offset*size&&i<(offset+length)*size&&i%8 is 2 or 3)continue;
                        byte original=(byte)(i*31+17);
                        if(name=="Bools"||(name is "Pairs" or "Wide")&&i%8==1)original&=1;
                        if(name=="Nullable")original=(byte)(i%3);
                        Assert.Equal(original,values[i]);
                    }
                }
            }
        }
        finally{NativeLibrary.Free(module);}
    }

    private static readonly string[] PrimitiveNames=["Bytes","Chars","Bools","Nullable","Pairs","Ints","Wide"];

    private static async Task<string> BuildPrimitiveAsync(bool optimize,TestDirectory directory)
    {
        var compilation=FrontendTests.Compile("""
            using System;
            public struct Pair {public byte Tag;public bool Flag;public int X;}
            public struct Wide {public Pair Left;public Pair Right;}
            public static class Program {
                public static void Ints(Span<int> values)=>values.Reverse();
                public static void Wide(Span<Wide> values)=>values.Reverse();
                public static void Bytes(Span<byte> values)=>values.Reverse();
                public static void Chars(Span<char> values)=>values.Reverse();
                public static void Bools(Span<bool> values)=>values.Reverse();
                public static void Nullable(Span<bool?> values)=>values.Reverse();
                public static void Pairs(Span<Pair> values)=>values.Reverse();
                public static int Main()=>0;
            }
            """);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        var names=PrimitiveNames;
        foreach(var name in names)
        {
            int id=compilation.Lir!.Functions.Single(f=>f.Symbol.FullName=="Program."+name).Symbol.Id;
            ir+=$$"""

                define void @test_{{name}}(ptr %data, i32 %length) {
                  %a = insertvalue %sharpest.array poison, ptr %data, 0
                  %view = insertvalue %sharpest.array %a, i32 %length, 1
                  call void @s{{id}}(%sharpest.array %view)
                  ret void
                }
                """;
        }
        var toolchain=NativeToolchain.Discover();
        var obj=Path.Combine(directory.Path,"reverse.obj");
        var dll=Path.Combine(directory.Path,"reverse.dll");
        NativeLlvm.EmitObject(ir,obj,optimize,compilation.Lir!.LayoutTypes);
        string[] linkArgs=["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib",$"/out:{dll}",obj,
            toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),
            ..names.Select(n=>$"/export:{n}=test_{n}")];
        var linked=await ProcessRunner.RunAsync(toolchain.LinkerPath,linkArgs);
        Assert.True(linked.ExitCode==0,linked.StandardOutput+linked.StandardError);
        return dll;
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reverse_never_accesses_guard_pages_at_either_view_boundary(bool optimize)
    {
        using var directory=new TestDirectory();
        var dll=await BuildPrimitiveAsync(optimize,directory);
        var module=NativeLibrary.Load(dll);
        var page=Environment.SystemPageSize;
        var memory=VirtualAlloc(0,(nuint)(3*page),0x3000,0x01);
        Assert.NotEqual(0,memory);
        try
        {
            var middle=memory+page;
            Assert.True(VirtualProtect(middle,(nuint)page,0x04,out _));
            foreach(var name in PrimitiveNames)
            {
                var reverse=Marshal.GetDelegateForFunctionPointer<Reverse>(NativeLibrary.GetExport(module,name));
                int size=name=="Wide"?16:name=="Pairs"?8:name=="Ints"?4:name=="Chars"?2:1;
                // Empty and singleton operations must not dereference even an inaccessible page.
                reverse(memory,0);
                reverse(memory,1);
                foreach(int length in Enumerable.Range(0,68).Concat(new[]{127,128,129,255,256,257,page/size}).Where(n=>n<=page/size))
                foreach(bool atEnd in new[]{false,true})
                {
                    byte[] original=new byte[page];
                    for(int i=0;i<page;i++)original[i]=(byte)(i*31+17);
                    if(name=="Bools")for(int i=0;i<page;i++)original[i]&=1;
                    if(name=="Nullable")for(int i=0;i<page;i++)original[i]=(byte)(i%3);
                    if(name is "Pairs" or "Wide")for(int i=1;i<page;i+=8)original[i]&=1;
                    int offset=atEnd?page-length*size:0;
                    byte[] expected=(byte[])original.Clone();
                    for(int i=0;i<length;i++)Array.Copy(original,offset+(length-1-i)*size,expected,offset+i*size,size);
                    Marshal.Copy(original,0,middle,page);
                    reverse(middle+offset,length);
                    byte[] actual=new byte[page];Marshal.Copy(middle,actual,0,page);
                    if(name is "Pairs" or "Wide")
                        for(int i=offset;i<offset+length*size;i++)if(i%8 is 2 or 3)expected[i]=actual[i];
                    Assert.Equal(expected,actual);
                    reverse(middle+offset,length);
                    Marshal.Copy(middle,actual,0,page);
                    if(name is "Pairs" or "Wide")
                        for(int i=offset;i<offset+length*size;i++)if(i%8 is 2 or 3)original[i]=actual[i];
                    Assert.Equal(original,actual);
                }
            }
        }
        finally
        {
            Assert.True(VirtualFree(memory,0,0x8000));
            NativeLibrary.Free(module);
        }
    }

    [DllImport("kernel32",SetLastError=true)]
    private static extern nint VirtualAlloc(nint address,nuint size,uint allocationType,uint protection);
    [DllImport("kernel32",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint previous);
    [DllImport("kernel32",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualFree(nint address,nuint size,uint freeType);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Reverse(nint data,int length);

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return(Source("int[] a={3,5,7};a.AsSpan().Reverse();return a[0]==7&&a[1]==5&&a[2]==3?0:1;"),["a1:12","d1"]);
        yield return(Source("bool?[] a={true,null,false};a.AsSpan().Reverse();return a[0].HasValue&&!a[0].Value&&!a[1].HasValue&&a[2].Value?0:1;"),["a1:3","d1"]);
        yield return(Source("Span<int> a=stackalloc int[3]{3,5,7};a.Reverse();return a[0]==7&&a[1]==5&&a[2]==3?0:1;"),[]);
    }
}
