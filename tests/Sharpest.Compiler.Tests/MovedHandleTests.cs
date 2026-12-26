using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MovedHandleTests
{
    internal static string Source(string body) => """
        using System;
        using System.Collections.Generic;
        public class Leaf { public int Value; }
        public class Owner<T> { public T Value; public int Tag; }
        public struct Pair { public int Value; }
        public enum Code { Three=3,Four=4 }
        static class Program {
            static T Replace<T>(ref T target,T next){T old=target;target=next;return old;}
            static List<int> Numbers(int value){List<int> a=new(1);a.Add(value);return a;}
            static List<Leaf> Leaves(int value){List<Leaf> a=new(1);a.Add(new(){Value=value});return a;}
            public static int Main(){
        """+body+"}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["array-field","Owner<int[]> a=new(){Value=new int[]{3}};int[] old=a.Value;a.Value=new int[]{4};return old[0]+a.Value[0];"];
        yield return ["list-field","Owner<List<int>> a=new(){Value=Numbers(3)};List<int> old=a.Value;a.Value=Numbers(4);return old[0]+a.Value[0];"];
        yield return ["array-ref","int[] a={3};int[] old=Replace(ref a,new int[]{4});return old[0]+a[0];"];
        yield return ["list-ref","List<int> a=Numbers(3);List<int> old=Replace(ref a,Numbers(4));return old[0]+a[0];"];
        yield return ["field-ref-alias","Owner<int[]> a=new(){Value=new int[]{3}};ref int[] slot=ref a.Value;int[] old=Replace(ref slot,new int[]{4});return old[0]+slot[0];"];
        yield return ["partial-array-owner","Owner<int[]> a=new(){Value=new int[]{3},Tag=4};int[] old=a.Value;return old[0]+a.Tag;"];
        yield return ["partial-list-owner","Owner<List<int>> a=new(){Value=Numbers(3),Tag=4};List<int> old=a.Value;return old[0]+a.Tag;"];
        yield return ["restore-loop","Owner<int[]> a=new(){Value=new int[]{3}};for(int i=0;i<3;i++){int[] old=a.Value;a.Value=new int[]{old[0]+1};}return a.Value[0]+1;"];
        yield return ["list-conversion","Owner<List<int>> a=new(){Value=Numbers(7)};List<int> old=a.Value;int[] values=old.IntoArray();return values[0];"];
        yield return ["empty-array","Owner<int[]> a=new(){Value=new int[0]};int[] old=a.Value;a.Value=new int[]{7};return old.Length+a.Value[0];"];
        yield return ["empty-list","Owner<List<int>> a=new(){Value=new()};List<int> old=a.Value;a.Value=Numbers(7);return old.Count+a.Value[0];"];
        yield return ["byte-array","Owner<byte[]> a=new(){Value=new byte[]{3}};byte[] old=a.Value;a.Value=new byte[]{4};return old[0]+a.Value[0];"];
        yield return ["char-array","Owner<char[]> a=new(){Value=new char[]{(char)3}};char[] old=a.Value;a.Value=new char[]{(char)4};return old[0]+a.Value[0];"];
        yield return ["bool-array","Owner<bool[]> a=new(){Value=new bool[]{true}};bool[] old=a.Value;a.Value=new bool[]{false};return old[0]&&!a.Value[0]?7:0;"];
        yield return ["struct-array","Owner<Pair[]> a=new(){Value=new Pair[]{new(){Value=3}}};Pair[] old=a.Value;a.Value=new Pair[]{new(){Value=4}};return old[0].Value+a.Value[0].Value;"];
        yield return ["enum-array","Owner<Code[]> a=new(){Value=new Code[]{Code.Three}};Code[] old=a.Value;a.Value=new Code[]{Code.Four};return (int)old[0]+(int)a.Value[0];"];
        yield return ["owned-array","Owner<Leaf[]> a=new(){Value=new Leaf[]{new(){Value=3}}};Leaf[] old=a.Value;a.Value=new Leaf[]{new(){Value=4}};return old[0].Value+a.Value[0].Value;"];
        yield return ["owned-list","Owner<List<Leaf>> a=new(){Value=Leaves(3)};List<Leaf> old=a.Value;a.Value=Leaves(4);return old[0].Value+a.Value[0].Value;"];
        yield return ["string","Owner<string> a=new(){Value=\"abc\"};string old=a.Value;a.Value=\"abcd\";return old.ByteLength+a.Value.ByteLength;"];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Reference_and_csharp_preserve_values_and_balanced_resources(string name,string body)
    {
        _=name;
        var source=Source(body);var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
        if(name!="list-conversion")Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source.Replace(".ByteLength",".Length")));
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_values_and_partial_owner_cleanup(string name,string body,bool optimize)
    {
        var c=FrontendTests.Compile(Source(body));Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("Leaf[]","%sharpest.array")]
    [InlineData("List<Leaf>","%sharpest.list")]
    [InlineData("string","%sharpest.string")]
    public void Other_moved_representations_keep_full_clearing(string type,string irType)
    {
        var c=Compilation.CreateLibrary(new SourceFile("clear.sp","using System.Collections.Generic;public class Leaf{public int Value;}public struct Holder{public "+type+" Data;public "+type+" Replace("+type+" next){"+type+" old=Data;Data=next;return old;}}static class Api{public static int Read(int value)=>value;}"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var ir=c.EmitLibraryLlvm([new("read","Api.Read")]);
        Assert.Matches("load "+Regex.Escape(irType)+@", ptr (?<source>%\w+)\r?\n\s+store "+Regex.Escape(irType)+@" zeroinitializer, ptr \k<source>",ir);
    }

    [Theory]
    [InlineData("Owner<int[]> a=new(){Value=new int[]{7}};int[] old=a.Value;return a.Value.Length;","OWN2001")]
    [InlineData("Owner<List<int>> a=new(){Value=Numbers(7)};List<int> old=a.Value;return a.Value.Count;","OWN2001")]
    [InlineData("int[] a={7};int[] old=Bad(ref a);return old[0];","OWN2001")]
    public void Invalid_observations_and_unrestored_borrows_still_fail(string body,string code)
    {
        var source=Source(body);
        if(body.Contains("Bad("))source=source.Replace("static class Program {","static class Program { static int[] Bad(ref int[] a){int[] old=a;return old;}");
        var c=FrontendTests.Compile(source);Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code==code);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Owner<int[]> a=new(){Value=new int[]{3},Tag=4};int[] old=a.Value;return old[0]+a.Tag;"),["a1:24","a2:4","d2","d1"]);
        yield return (Source("Owner<List<int>> a=new(){Value=Numbers(3),Tag=4};List<int> old=a.Value;return old[0]+a.Tag;"),["a1:24","a2:4","d2","d1"]);
    }
}
