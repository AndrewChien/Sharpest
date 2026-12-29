using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayResourceTests
{
    private static readonly (string Body,string[] Events)[] Cases =
    [
        ("int[] a=new int[0]; return a.Length;", []),
        ("int[] a=Make(1); a=new int[2]; return a.Length;", ["a1:12","a2:8","d1","d2"]),
        ("int[] a=Make(1); a=a; return a[0];", ["a1:12","d1"]),
        ("Holder h=new() { Value=new() { Values=Make(7) } }; return h.Value.Values[0];", ["a1:24","a2:12","d2","d1"]),
        ("Owner o=new() { Values=Make(1) }; int[] a=o.Values; o.Values=Make(7); return a[0];", ["a1:12","a2:12","d1","d2"]),
        ("for(int i=0;i<2;i++) { int[] a=Make(i); } return 0;", ["a1:12","d1","a2:12","d2"]),
        ("return Sum(Make(7));", ["a1:12","d1"]),
        ("Point[] a=new Point[2]; a[1].X=7; return a[1].X;", ["a1:16","d1"]),
        ("bool[] a=new bool[3]; a[1]=true; return a[1] ? 7 : 0;", ["a1:3","d1"]),
        ("int[] a=Make(1); ref int r=ref a[1]; r=7; int x=r; a=Make(8); return x+a[0];", ["a1:12","a2:12","d1","d2"]),
        ("int[] a=Make(1); Identity(ref a)=Make(7); return a[0];", ["a1:12","a2:12","d1","d2"])
    ];

    [WindowsTheory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public async Task Actual_array_buffers_match_hand_written_allocation_and_release_traces(bool optimize,bool forceMove)
    {
        var toolchain=NativeToolchain.Discover();
        var viewCases = new (string Body,string[] Events)[] {
            ("int[] a=Make(7); Span<int> s=a; var t=Tail(s); t[0]=11; return a[1];", ["a1:12","d1"]),
            ("int[] a=Make(7); ReadOnlySpan<int> s=a; var t=s.Slice(1); return s[0]+t[0];", ["a1:12","d1"]),
            ("int[] a=Make(7); Span<int> s=a; int x=s[1]; a=Make(1); return x+a[0];", ["a1:12","a2:12","d1","d2"]),
            ("int[] a=new int[0]; Span<int> s=a; return s.Slice(0).Length;", []),
            ("return Sum(new int[] { 1,2,7 });", ["a1:12","d1"])
        };
        var ownedCases = new (string Body,string[] Events)[] {
            ("Leaf[] a=MakeArray(7); return a[0].Value;", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("Leaf[] a=MakeArray(7); a[0]=Make(9); return a[0].Value;", ["a1:16","a2:4","a3:4","a4:4","d2","d4","d3","d1"]),
            ("Leaf[] a=MakeArray(7); Leaf old=Replace(ref a[0],9); return old.Value;", ["a1:16","a2:4","a3:4","a4:4","d2","d4","d3","d1"]),
            ("Entry[] a={ MakeEntry(7) }; return a[0].Left.Value;", ["a1:24","a2:4","a3:4","d2","d3","d1"]),
            ("Shelf h=new() { Values=MakeArray(7) }; return h.Values.Length;", ["a1:16","a2:16","a3:4","a4:4","d3","d4","d2","d1"]),
            ("Leaf[] a=new Leaf[0]; Span<Leaf> s=a; return s.Length;", []),
            ("Leaf[] a=MakeArray(1); Span<Leaf> s=a; Fill(s,7); return Sum(a);", ["a1:16","a2:4","a3:4","a4:4","d2","a5:4","d3","d4","d5","d1"]),
            ("Tree t=new() { Value=1,Children=new Tree[] { new() { Value=2,Children=new Tree[0] } } }; return t.Children.Length;", ["a1:24","a2:8","a3:24","d3","d2","d1"])
        };
        var listCases = new (string Body,string[] Events)[] {
            ("List<Leaf> a=new(); return a.Count;", []),
            ("List<Leaf> a=new(4); return a.Count;", ["a1:32","d1"]),
            ("List<Leaf> a=new(5); a.Add(Make(7)); return a.Count;", ["a1:40","a2:4","d2","d1"]),
            ("List<Leaf> a=new(1); a.Add(Make(7)); a.Add(Make(8)); return a.Count;", ["a1:8","a2:4","a3:4","r1:16","d2","d3","d1"]),
            ("List<Leaf> a=new(1); a.Add(Make(7)); a.Add(Make(8)); a.Add(Make(9)); return a.Count;", ["a1:8","a2:4","a3:4","r1:16","a4:4","r1:32","d2","d3","d4","d1"]),
            ("return BuildUntil(7,3);", ["a1:56","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("return BuildUntil(7,0);", ["a1:56","d1"]),
            ("List<Leaf> a=new(4); a.Add(Make(7)); a[0]=Make(9); return a.Count;", ["a1:32","a2:4","a3:4","d2","d3","d1"]),
            ("List<Entry> a=new(1); a.Add(MakeEntry(1)); a.Add(MakeEntry(7)); return a.Count;", ["a1:24","a2:4","a3:4","a4:4","a5:4","r1:48","d2","d3","d4","d5","d1"]),
            ("List<Leaf> a=Build(1); List<Leaf> b=a; return b.Count;", ["a1:8","a2:4","d2","d1"]),
            ("List<Leaf> a=Build(1); a=a; return a.Count;", ["a1:8","a2:4","d2","d1"]),
            ("List<Leaf> a=Build(1); a=Build(1); return a.Count;", ["a1:8","a2:4","a3:8","a4:4","d2","d1","d4","d3"]),
            ("Build(1).Add(Make(7)); return 0;", ["a1:8","a2:4","a3:4","r1:16","d2","d3","d1"]),
            ("Tree t=new() { Value=1,Children=new(2) }; t.Children.Add(new() { Value=7,Children=new() }); return t.Children.Count;", ["a1:24","a2:16","a3:24","d3","d2","d1"])
        };
        listCases = [.. listCases,
            ("List<int> a=new(1); for(int i=0;i<5;i++) a.Add(i); int[] b=a.IntoArray(); return b[4];", ["a1:4","r1:8","r1:16","r1:32","r1:20","d1"]),
            ("List<Leaf> a=new(1); for(int i=0;i<5;i++) a.Add(Make(i)); foreach(var item in a.IntoIter()) { Take(item); break; } return 0;", ["a1:8","a2:4","a3:4","r1:16","a4:4","r1:32","a5:4","a6:4","r1:64","d2","d3","d4","d5","d6","d1"])
        ];
        var conversionCases = new (string Body,string[] Events)[] {
            ("List<Leaf> a=new(); Leaf[] b=a.IntoArray(); return b.Length;", []),
            ("List<Leaf> a=new(5); Leaf[] b=a.IntoArray(); return b.Length;", ["a1:40","d1"]),
            ("List<Leaf> a=Build(2); Leaf[] b=a.IntoArray(); return b.Length;", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("List<Leaf> a=new(5); a.Add(Make(3)); a.Add(Make(5)); Leaf[] b=a.IntoArray(); return b.Length;", ["a1:40","a2:4","a3:4","r1:16","d2","d3","d1"]),
            ("List<Entry> a=new(3); a.Add(MakeEntry(1)); Entry[] b=a.IntoArray(); return b.Length;", ["a1:72","a2:4","a3:4","r1:24","d2","d3","d1"]),
            ("List<Entry> a=new(1); a.Add(MakeEntry(1)); Entry[] b=a.IntoArray(); return b.Length;", ["a1:24","a2:4","a3:4","d2","d3","d1"]),
            ("Build(2).IntoArray(); return 0;", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("List<Leaf> a=Build(1); Leaf[] b=TakeAndRestore(ref a); return b.Length;", ["a1:8","a2:4","d2","d1"]),
            ("Shelf h=new() { Values=Build(1) }; Leaf[] b=h.Values.IntoArray(); return b.Length;", ["a1:16","a2:8","a3:4","d3","d2","d1"]),
            ("List<int> a=new(5); a.Add(7); int[] b=a.IntoArray(); return b.Length;", ["a1:20","r1:4","d1"]),
            ("List<bool> a=new(5); a.Add(true); bool[] b=a.IntoArray(); return b.Length;", ["a1:5","r1:1","d1"]),
            ("List<Empty> a=new(3); a.Add(new()); Empty[] b=a.IntoArray(); return b.Length;", []),
            ("Leaf[] b=Build(2).IntoArray(); b=Build(1).IntoArray(); return b.Length;", ["a1:16","a2:4","a3:4","a4:8","a5:4","d2","d3","d1","d5","d4"]),
            ("List<Leaf> a=new(4); a.Add(Make(7)); return SumArray(a.IntoArray());", ["a1:32","a2:4","r1:8","d2","d1"]),
            ("int n=0; Leaf[] a=GetShelf(ref n).Values.IntoArray(); return n+a.Length;", ["a1:16","a2:8","a3:4","d1","d3","d2"])
        };
        var iterationCases = new (string Body,string[] Events)[] {
            ("List<Leaf> a=new(); foreach(var item in a.IntoIter()) {} return 0;", []),
            ("List<Leaf> a=new(5); foreach(var item in a.IntoIter()) {} return 0;", ["a1:40","d1"]),
            ("List<Leaf> a=new(5); a.Add(Make(7)); foreach(var item in a.IntoIter()) {} return 0;", ["a1:40","a2:4","d2","d1"]),
            ("foreach(var item in Build(3).IntoIter()) {} return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("foreach(var item in MakeArray(1).IntoIter()) {} return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("foreach(var item in Build(3).IntoIter()) break; return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("foreach(var item in Build(3).IntoIter()) { if(item.Value==2) break; } return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("foreach(var item in Build(3).IntoIter()) continue; return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("return ReadFirst(GetIterator(3));", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("Leaf saved=First(GetIterator(3)); return saved.Value;", ["a1:24","a2:4","a3:4","a4:4","d3","d4","d1","d2"]),
            ("foreach(var item in Build(3).IntoIter()) Take(item); return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("Leaf saved=Make(9); foreach(var item in Build(3).IntoIter()) saved=item; return saved.Value;", ["a1:4","a2:24","a3:4","a4:4","a5:4","d1","d3","d4","d2","d5"]),
            ("var it=GetIterator(3); return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("Build(3).IntoIter(); return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("var it=GetIterator(2); var moved=it; return SumIter(moved);", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("var it=GetIterator(1); it=GetIterator(1); return SumIter(it);", ["a1:8","a2:4","a3:8","a4:4","d2","d1","d4","d3"]),
            ("IteratorShelf h=new() { Values=GetIterator(2) }; return 0;", ["a1:16","a2:16","a3:4","a4:4","d3","d4","d2","d1"]),
            ("IteratorShelf h=new() { Values=GetIterator(2) }; foreach(var item in h.Values) break; return 0;", ["a1:16","a2:16","a3:4","a4:4","d3","d4","d2","d1"]),
            ("var it=GetIterator(1); var old=Exchange(ref it,GetIterator(1)); int n=SumIter(old); return n+SumIter(it);", ["a1:8","a2:4","a3:8","a4:4","d2","d1","d4","d3"]),
            ("foreach(var outer in Build(1).IntoIter()) { foreach(var inner in Build(2).IntoIter()) break; } return 0;", ["a1:8","a2:4","a3:16","a4:4","a5:4","d4","d5","d3","d2","d1"]),
            ("List<Entry> a=new(3); a.Add(MakeEntry(1)); a.Add(MakeEntry(7)); foreach(var item in a.IntoIter()) { Take(item.Left); break; } return 0;", ["a1:72","a2:4","a3:4","a4:4","a5:4","d2","d3","d4","d5","d1"]),
            ("List<bool> a=new(5); a.Add(true); foreach(var item in a.IntoIter()) {} return 0;", ["a1:5","d1"]),
            ("List<Empty> a=new(3); a.Add(new()); foreach(var item in a.IntoIter()) {} return 0;", []),
            ("int n=0; foreach(var item in MakeOnce(ref n).IntoIter()) {} return n;", ["a1:16","a2:4","a3:4","d2","d3","d1"])
        };
        var borrowedCases = new (string Body,string[] Events)[] {
            ("List<Leaf> a=new(); foreach(var item in a) {} return 0;", []),
            ("List<Leaf> a=new(5); foreach(var item in a) {} return 0;", ["a1:40","d1"]),
            ("List<Leaf> a=new(5); a.Add(Make(7)); foreach(var item in a) {} return a.Count;", ["a1:40","a2:4","d2","d1"]),
            ("foreach(var item in Build(3)) {} return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("foreach(var item in Build(3)) break; return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("foreach(var item in Build(3)) continue; return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("foreach(var item in Build(3)) return item.Value; return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("foreach(var item in MakeArray(1)) {} return 0;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("List<Leaf> a=Build(2); foreach(var item in a) Take(Make(item.Value)); return a.Count;", ["a1:16","a2:4","a3:4","a4:4","d4","a5:4","d5","d2","d3","d1"]),
            ("List<Leaf> a=Build(2); foreach(ref var item in CollectionsMarshal.AsSpan(a)) item=Make(7); return 0;", ["a1:16","a2:4","a3:4","a4:4","d2","a5:4","d3","d4","d5","d1"]),
            ("List<Leaf> a=Build(2); foreach(ref var item in CollectionsMarshal.AsSpan(a)) { ReplaceLeaf(ref item); break; } return 0;", ["a1:16","a2:4","a3:4","a4:4","d2","d4","d3","d1"]),
            ("int n=0; foreach(var item in MakeShelf(ref n).Values) {} return n;", ["a1:16","a2:16","a3:4","a4:4","d3","d4","d2","d1"]),
            ("int n=0; foreach(ref var item in CollectionsMarshal.AsSpan(MakeShelf(ref n).Values)) { item.Value++; return n; } return 0;", ["a1:16","a2:16","a3:4","a4:4","d3","d4","d2","d1"]),
            ("List<Entry> a=new(3); a.Add(MakeEntry(1)); foreach(var item in a) {} return 0;", ["a1:72","a2:4","a3:4","d2","d3","d1"]),
            ("foreach(var outer in Build(1)) { foreach(var inner in Build(2)) break; } return 0;", ["a1:8","a2:4","a3:16","a4:4","a5:4","d4","d5","d3","d2","d1"]),
            ("int n=0; foreach(var item in MakeShelfList(ref n)[0].Values) {} return n;", ["a1:24","a2:16","a3:16","a4:4","a5:4","d4","d5","d3","d2","d1"]),
            ("int n=0; foreach(ref var item in CollectionsMarshal.AsSpan(MakeShelfList(ref n)[0].Values)) { item.Value++; return n; } return 0;", ["a1:24","a2:16","a3:16","a4:4","a5:4","d4","d5","d3","d2","d1"])
        };
        var outputCases = new (string Body,string[] Events)[] {
            ("Leaf x; Make(out x,7); return x.Value;", ["a1:4","d1"]),
            ("Leaf x=New(2); Make(out x,x.Value+5); return x.Value;", ["a1:4","d1","a2:4","d2"]),
            ("Leaf x; MakeTwice(out x,7); return x.Value;", ["a1:4","a2:4","d1","d2"]),
            ("Owner o; o.Left=New(1); MakeOwner(out o,3); return o.Left.Value;", ["a1:4","d1","a2:4","a3:4","d2","d3"]),
            ("Holder h=NewHolder(2); Make(out h.Child,h.Child.Value+5); return h.Child.Value;", ["a1:16","a2:4","d2","a3:4","d3","d1"]),
            ("Leaf[] a; MakeArray(out a,3); Make(out a[0],7); return a[0].Value;", ["a1:16","a2:4","a3:4","d2","a4:4","d4","d3","d1"]),
            ("List<Leaf> a; TryBuild(5,2,out a); return a.Count;", ["a1:4","a2:32","a3:4","d1","d3","d2"]),
            ("List<Leaf> a; TryBuild(3,-1,out a); return a.Count;", ["a1:4","a2:32","a3:4","a4:4","d1","d3","d4","d2"]),
            ("List<Leaf> a; TryBuild(2,-1,out a); Make(out a[1],7); return a[1].Value;", ["a1:4","a2:32","a3:4","d3","a4:4","d1","d4","d2"]),
            ("List<Leaf> a; TryBuild(2,-1,out a); TryBuild(1,-1,out a); return a.Count;", ["a1:4","a2:32","a3:4","d1","d3","d2","a4:4","a5:32","d4","d5"]),
            ("OwnedIterator<Leaf> it; BuildOutputIterator(out it); foreach(var x in it) break; return 0;", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("OwnedIterator<Leaf> it; BuildOutputIterator(out it); BuildOutputIterator(out it); foreach(var x in it) break; return 0;", ["a1:16","a2:4","a3:4","d2","d3","d1","a4:16","a5:4","a6:4","d5","d6","d4"])
        };
        var variantCases = new (string Body,string[] Events)[] {
            ("var a=Option<Owner>.None; return a.IsNone ? 7 : 0;", []),
            ("var a=Find(7); return a.Unwrap().Value;", ["a1:4","d1"]),
            ("var a=Find(1); a=Find(7); return a.Unwrap().Value;", ["a1:4","a2:4","d1","d2"]),
            ("var a=Find(7); a=Option<Leaf>.None; return 7;", ["a1:4","d1"]),
            ("var a=Result<Owner,Leaf>.Ok(Own(1)); a=Result<Owner,Leaf>.Err(New(7)); return 7;", ["a1:4","a2:4","d1","d2"]),
            ("Option<Owner>.Some(Own(7)); return 7;", ["a1:4","d1"]),
            ("Option<Owner>.Some(Own(7)).Unwrap(); return 7;", ["a1:4","d1"]),
            ("var a=Option<Result<Owner,Leaf>>.Some(Result<Owner,Leaf>.Err(New(7))); return 7;", ["a1:4","d1"]),
            ("var a=Find(1); Leaf b=Replace(ref a,7); return b.Value;", ["a1:4","a2:4","d1","d2"]),
            ("Result<Leaf,int> a; Make(out a,7); Make(out a,-1); return 7;", ["a1:4","d1"]),
            ("var a=Build(3,-1); var b=a.Unwrap(); return b.Count;", ["a1:24","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("var a=Build(4,2); return a.UnwrapErr().Value;", ["a1:32","a2:4","a3:4","a4:4","d2","d3","d1","d4"]),
            ("Option<Leaf>[] a=new Option<Leaf>[3]; a[1]=Find(7); return 7;", ["a1:24","a2:4","d2","d1"]),
            ("Result<Owner,Leaf>[] a={ Result<Owner,Leaf>.Ok(Own(1)), Result<Owner,Leaf>.Err(New(7)) }; return 7;", ["a1:32","a2:4","a3:4","d2","d3","d1"]),
            ("List<Option<Owner>> a=new(1); a.Add(Option<Owner>.Some(Own(1))); a.Add(Option<Owner>.None); Option<Owner>[] b=a.IntoArray(); return 7;", ["a1:16","a2:4","r1:32","d2","d1"]),
            ("Leaf[] a={ New(7),New(9) }; var r=Result<OwnedIterator<Leaf>,int>.Ok(a.IntoIter()); foreach(var x in r.Unwrap()) return x.Value; return 0;", ["a1:16","a2:4","a3:4","d2","d3","d1"])
        };
        var returnCases = new (string Body,string[] Events)[] {
            ("var a=OwnedResult(3,4); return a.Unwrap().Child.Value;", ["a1:4","d1"]),
            ("var a=Option<Owner>.Some(Own(1)); var b=ExchangeLarge(ref a,7); return b.Unwrap().Child.Value+a.Unwrap().Child.Value;", ["a1:4","a2:4","d2","d1"]),
            ("Shelf h=new() { Item=Option<Owner>.Some(Own(1)),Outcome=Result<Leaf,Leaf>.Err(New(2)) }; h.Item=Upgrade(in h.Item,7); return 0;", ["a1:32","a2:4","a3:4","a4:4","d2","d4","d3","d1"]),
            ("var a=Option<Owner>.None; var b=Upgrade(a,7); return b.IsNone ? 7 : 0;", [])
        };
        var patternCases = new (string Body,string[] Events)[] {
            ("return Find(7) switch { {IsSome:true,Value:var x}=>x.Value, _=>0 };", ["a1:4","d1"]),
            ("return Find(-1) switch { {IsSome:true,Value:var x} when Probe(New(99),true)=>x.Value, _=>7 };", []),
            ("return Find(7) switch { {IsSome:true,Value:var x} when Probe(in x,false)=>99, {IsSome:true,Value:var x}=>x.Value, _=>0 };", ["a1:4","d1"]),
            ("return Find(7) switch { {IsSome:true,Value:var x} when Probe(New(1),false)=>99, {IsSome:true,Value:var x} when Probe(New(2),true)=>x.Value, _=>0 };", ["a1:4","a2:4","a3:4","d1","d3","d2"]),
            ("return Find(7) switch { {IsSome:true,Value:var x} when Probe(in x,false)=>99, _=>7 };", ["a1:4","d1"]),
            ("Leaf a=Find(7) switch { {IsSome:true,Value:var x}=>x, _=>New(99) }; return a.Value;", ["a1:4","d1"]),
            ("Leaf a=New(1); a=Find(7) switch { {IsSome:true,Value:var x}=>x, _=>New(99) }; return a.Value;", ["a1:4","a2:4","d1","d2"]),
            ("return Option<Owner>.Some(Own(3)) switch { {IsSome:true,Value:var x}=>x.Child.Value+x.Tag, _=>0 };", ["a1:4","d1"]),
            ("return Select(false).Value;", ["a1:4","d1"]),
            ("return Option<Option<Leaf>>.Some(Find(7)) switch { {IsSome:true,Value:var x}=>x switch { {IsSome:true,Value:var y}=>y.Value, _=>0 }, _=>0 };", ["a1:4","d1"]),
            ("return Option<Leaf[]>.Some(new Leaf[]{New(3),New(4)}) switch { {IsSome:true,Value:var x}=>x[0].Value+x[1].Value, _=>0 };", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("List<Leaf> a=new(1); a.Add(New(7)); return Option<List<Leaf>>.Some(a) switch { {IsSome:true,Value:var x}=>x[0].Value, _=>0 };", ["a1:8","a2:4","d2","d1"]),
            ("Shelf h=new() { Item=Option<Owner>.Some(Own(7)),Outcome=Result<Leaf,Leaf>.Err(New(1)) }; return h.Item switch { {IsSome:true,Value:var x}=>x.Child.Value, _=>0 };", ["a1:32","a2:4","a3:4","d2","d3","d1"]),
            ("return Find(7) switch { var x when x.IsNone=>99, var y=>y.Unwrap().Value };", ["a1:4","d1"]),
            ("return Find(7) switch { {}=>7 };", ["a1:4","d1"]),
            ("int n=0; for(int i=0;i<2;i++) n+=Find(i) switch { {IsSome:true,Value:var x} when Probe(in x,true)=>x.Value, _=>0 }; return n;", ["a1:4","d1","a2:4","d2"])
        };
        var switchCases = new (string Body,string[] Events)[] {
            ("Leaf a=1 switch { 0=>New(99), _=>New(7) }; return a.Value;", ["a1:4","d1"]),
            ("Leaf a=New(1); a=1 switch { 1=>New(7), _=>New(99) }; return a.Value;", ["a1:4","a2:4","d1","d2"]),
            ("Leaf a=New(7); Leaf b=New(3); Leaf c=false switch { true=>b, false=>a }; return c.Value;", ["a1:4","a2:4","d1","d2"]),
            ("Leaf a=1 switch { var n when Probe(New(1),false)=>New(99), _=>New(7) }; return a.Value;", ["a1:4","a2:4","d1","d2"]),
            ("Leaf a=1 switch { var n when Probe(New(1),true)=>New(7), _=>New(99) }; return a.Value;", ["a1:4","a2:4","d1","d2"]),
            ("Leaf a=1 switch { 0 when Probe(New(99),true)=>New(99), _=>New(7) }; return a.Value;", ["a1:4","d1"]),
            ("Owner a=true switch { true=>Own(3), false=>Own(99) }; return a.Child.Value;", ["a1:4","d1"]),
            ("var a=Result<Owner,Leaf>.Err(New(7)); Leaf b=a.IsOk switch { true=>a.Unwrap().Child, false=>a.UnwrapErr() }; return b.Value;", ["a1:4","d1"]),
            ("Leaf[] a=1 switch { 0=>new Leaf[]{New(99)}, _=>new Leaf[]{New(3),New(4)} }; return a[0].Value;", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("var a=false switch { true=>Iterate(3), false=>Iterate(2) }; foreach(var x in a) return x.Value; return 0;", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("Shelf a=new() { Item=Option<Owner>.Some(Own(1)), Outcome=Result<Leaf,Leaf>.Ok(New(2)) }; a.Item=true switch { true=>Option<Owner>.Some(Own(7)), false=>Option<Owner>.None }; return 0;", ["a1:32","a2:4","a3:4","a4:4","d2","d4","d3","d1"]),
            ("for(int i=0;i<2;i++) { Leaf a=i switch { 0=>New(1), var n=>New(n) }; } return 0;", ["a1:4","d1","a2:4","d2"])
        };
        var nicheCases = new (string Body,string[] Events)[] {
            ("Option<bool>[] a=new Option<bool>[3]; return a[2].IsNone ? 7 : 0;", ["a1:3","d1"]),
            ("Defaults[] a=new Defaults[3]; return a[2].Nested.IsNone ? 7 : 0;", ["a1:6","d1"]),
            ("DefaultsBox a=new() { Child=New(7) }; return a.Flag.IsNone ? a.Child.Value : 0;", ["a1:16","a2:4","d2","d1"]),
            ("OwnDefaults[] a={ new() { Child=New(7) } }; return a[0].Value.Flag.IsNone ? 7 : 0;", ["a1:16","a2:4","d2","d1"]),
            ("Option<BoolOwner>[] a=new Option<BoolOwner>[2]; a[1]=Option<BoolOwner>.Some(OwnBool(7)); return 7;", ["a1:48","a2:4","d2","d1"]),
            ("Option<OwnDefaults>[] a=new Option<OwnDefaults>[2]; a[1]=Option<OwnDefaults>.Some(new() { Child=New(7) }); return 7;", ["a1:32","a2:4","d2","d1"]),
            ("Result<BoolOwner,int>[] a={ BoolResult(-7),BoolResult(7) }; return 7;", ["a1:48","a2:4","d2","d1"]),
            ("Option<Result<Leaf,Leaf>>[] a=new Option<Result<Leaf,Leaf>>[3]; a[1]=Option<Result<Leaf,Leaf>>.Some(Result<Leaf,Leaf>.Err(New(7))); return 7;", ["a1:48","a2:4","d2","d1"]),
            ("var a=Reverse(-1); a=Reverse(7); return 7;", ["a1:4","a2:4","d1","d2"]),
            ("var a=Option<BoolOwner>.Some(OwnBool(6)); a=Option<BoolOwner>.None; return 7;", ["a1:4","d1"]),
            ("var a=Option<OwnDefaults>.Some(new() { Child=New(7) }); var b=a.Unwrap(); return 7;", ["a1:4","d1"]),
            ("var a=Result<OwnDefaults,Leaf>.Err(New(7)); var b=a.UnwrapErr(); return 7;", ["a1:4","d1"]),
            ("var a=Option<Result<BoolOwner,int>>.Some(BoolResult(6)); var b=a.Unwrap().Unwrap(); return 7;", ["a1:4","d1"]),
            ("List<Option<BoolOwner>> a=new(1); a.Add(Option<BoolOwner>.Some(OwnBool(6))); a.Add(Option<BoolOwner>.None); foreach(var x in a.IntoIter()) break; return 7;", ["a1:24","a2:4","r1:48","d2","d1"])
        };
        foreach (var test in Cases.Select(c => (Source: ArrayCases.Source(c.Body),c.Events))
            .Concat(viewCases.Select(c => (Source: SpanCases.Source(c.Body),c.Events)))
            .Concat(ownedCases.Select(c => (Source: OwnedArrayCases.Source(c.Body),c.Events)))
            .Concat(listCases.Select(c => (Source: IterationCases.Source(c.Body),c.Events)))
            .Concat(conversionCases.Select(c => (Source: IntoArrayCases.Source(c.Body),c.Events)))
            .Concat(iterationCases.Select(c => (Source: IterationCases.Source(c.Body),c.Events)))
            .Concat(borrowedCases.Select(c => (Source: BorrowedIterationCases.Source(c.Body),c.Events)))
            .Concat(outputCases.Select(c => (Source: OutParameterCases.Source(c.Body,
                "static void BuildOutputIterator(out OwnedIterator<Leaf> value) { List<Leaf> a=new(2); a.Add(New(1)); a.Add(New(2)); value=a.IntoIter(); }"),c.Events)))
            .Concat(ConstructorArgumentTests.ResourceTraces())
            .Concat(ClassConstructorTests.ResourceTraces())
            .Concat(ClassAutoPropertyTests.ResourceTraces())
            .Concat(AutoPropertySetterTests.ResourceTraces())
            .Concat(InitPropertyTests.ResourceTraces())
            .Concat(MemberInitializerTests.ResourceTraces())
            .Concat(ListCapacityTests.ResourceTraces())
            .Concat(ListClearTests.ResourceTraces())
            .Concat(ListRemoveAtTests.ResourceTraces())
            .Concat(ListRemoveRangeTests.ResourceTraces()).Concat(ListInsertTests.ResourceTraces())
            .Concat(ListFillTests.ResourceTraces())
            .Concat(LateDropCleanupTests.ResourceTraces())
            .Concat(NestedDropCleanupTests.ResourceTraces())
            .Concat(variantCases.Select(c => (Source: VariantCases.Source(c.Body),c.Events)))
            .Concat(returnCases.Select(c => (Source: VariantReturnTests.Source(c.Body),c.Events)))
            .Concat(nicheCases.Select(c => (Source: VariantNicheCases.Source(c.Body),c.Events)))
            .Concat(switchCases.Select(c => (Source: SwitchExpressionCases.Source(c.Body),c.Events)))
            .Concat(patternCases.Select(c => (Source: VariantPatternCases.Source(c.Body),c.Events)))
            .Concat(ByteCases.ResourceTraces.Select(c => (Source: ByteCases.Source(c.Body),c.Events)))
            .Concat(CharCases.ResourceTraces.Select(c => (Source: CharCases.Source(c.Body),c.Events)))
            .Concat(StringCases.ResourceTraces.Select(c => (Source: StringCases.Source(c.Body),c.Events)))
            .Concat(StringConcatCases.ResourceTraces.Select(c => (Source: StringConcatCases.Source(c.Body),c.Events))).Concat(StringLiteralConcatTests.ResourceTraces()).Concat(StringConcatChainTests.ResourceTraces())
            .Concat(StringAppendCases.ResourceTraces.Select(c => (Source: StringAppendCases.Source(c.Body),c.Events)))
            .Concat(MultiSourceBorrowCases.ResourceTraces())
            .Concat(ConditionalRefCases.ResourceTraces())
            .Concat(ConditionalViewCases.ResourceTraces())
            .Concat(BorrowRestorationCases.ResourceTraces())
            .Concat(BorrowProjectionCases.ResourceTraces())
            .Concat(SwitchStatementCases.ResourceTraces())
            .Concat(NullableCases.ResourceTraces())
            .Concat(StringInterpolationCases.ResourceTraces()).Concat(OwnedRecordCases.ResourceTraces()).Concat(PropertyDefaultCases.ResourceTraces())
            .Concat(ReusableFastenshteinTests.ResourceTraces()).Concat(CsvBufferReaderTests.ResourceTraces()).Concat(Utf16StringTests.ResourceTraces()).Concat(UtfTranscoderTests.ResourceTraces()).Concat(UtfTranscodeBufferTests.ResourceTraces()).Concat(UtfTranscodeAsciiTests.ResourceTraces()).Concat(UtfTranscodeEncodeCandidateTests.ResourceTraces()).Concat(Utf16Int32Tests.ResourceTraces()).Concat(CsvConversionTests.ResourceTraces()).Concat(OrdinalConversionTests.ResourceTraces()).Concat(StructConstructorCases.ResourceTraces()).Concat(RefStructCases.ResourceTraces()).Concat(SpanRangeCases.ResourceTraces()).Concat(CsvRowTests.ResourceTraces()).Concat(SpanToArrayCases.ResourceTraces()).Concat(ArrayCopyCases.ResourceTraces()).Concat(SequenceLoopBoundsTests.ResourceTraces()).Concat(SpanCopyCases.ResourceTraces()).Concat(SpanFillTests.ResourceTraces()).Concat(SpanReverseTests.ResourceTraces()).Concat(OwnedSpanReverseTests.ResourceTraces()).Concat(SpanFillPackingTests.ResourceTraces()).Concat(StackAllocTests.ResourceTraces()).Concat(SequenceEqualCases.ResourceTraces()).Concat(IndexOfAnyCases.ResourceTraces()).Concat(IndexOfCases.ResourceTraces()).Concat(GenericMethodTests.ResourceTraces()).Concat(InstanceGenericMethodTests.ResourceTraces()).Concat(NamedArgumentTests.ResourceTraces()).Concat(OptionalArgumentTests.ResourceTraces()).Concat(MovedHandleTests.ResourceTraces()).Concat(GenericTypeTests.ResourceTraces()).Concat(GenericRecordTests.ResourceTraces()).Concat(OutputDeclarationTests.ResourceTraces()).Concat(OwnedOutputReturnTests.ResourceTraces()).Concat(ObjectInitializationTests.ResourceTraces()).Concat(InterfaceConstraintTests.ResourceTraces()).Concat(InterfaceGetterTests.ResourceTraces()).Concat(InterfaceBorrowTests.ResourceTraces()).Concat(ArrayHeaderTests.ResourceTraces()).Concat(NullableOutReplacementTests.ResourceTraces()).Concat(CsvFieldMappingTests.ResourceTraces()).Concat(CsvEntityMappingTests.ResourceTraces()).Concat(ZeroSizedTests.ResourceTraces()))
        {
            var compilation=FrontendTests.Compile(test.Source);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var reference=compilation.InterpretWithResources();
            var ir=OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run","Program.Main")]));
            if(forceMove)
                ir=ir.Replace("%resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)", """
                    %allocator = load ptr, ptr @sharpest_test_resize
                    %resized = call ptr %allocator(ptr %heap, i32 0, ptr %object, i64 %size)
                    """)+"""
                    @sharpest_test_resize = internal global ptr null
                    define void @sharpest_test_set_resize(ptr %callback) {
                      store ptr %callback, ptr @sharpest_test_resize
                      ret void
                    }
                    """;
            var uninitialized=ir.IndexOf("define internal noalias ptr @sharpest_alloc_uninit",StringComparison.Ordinal);
            if(uninitialized>=0)
            {
                var end=ir.IndexOf("}",uninitialized,StringComparison.Ordinal)+1;
                ir=ir[..uninitialized]+ir[uninitialized..end].Replace("%observer(i32 0,","%observer(i32 2,")+ir[end..];
            }
            using var directory=new TestDirectory();
            var objectPath=Path.Combine(directory.Path,"observed.obj");
            var libraryPath=Path.Combine(directory.Path,"observed.dll");
            NativeLlvm.EmitObject(ir,objectPath,optimize,compilation.Lir!.LayoutTypes);
            var arguments=new List<string> { "/nologo","/machine:x64","/dll","/noentry","/nodefaultlib",$"/out:{libraryPath}",objectPath,toolchain.Kernel32Path,
                toolchain.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib"),
                "/export:run=sharpest_export_run","/export:set_observer=sharpest_test_set_observer" };
            if(forceMove) arguments.Add("/export:set_resize=sharpest_test_set_resize");
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,arguments);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            var live=new Dictionary<nint,(int Id,long Size)>();
            var events=new List<string>();
            var errors=new List<string>();
            int count=0,peak=0;
            long total=0,current=0,peakBytes=0,resizedBytes=0;
            int resizes=0;
            nint pending=0;
            Observer observer=(kind,pointer,size)=>
            {
                if(kind is 0 or 2)
                {
                    // Poison uninitialized list buffers. A spare element must never be
                    // read or dropped, even when it resembles a non-null owned pointer.
                    if(kind==2) Marshal.Copy(Enumerable.Repeat((byte)0xA5,checked((int)size)).ToArray(),0,pointer,checked((int)size));
                    var value=(++count,(long)size);
                    if(pointer==0 || !live.TryAdd(pointer,value)) errors.Add("invalid allocation");
                    events.Add($"a{count}:{size}");
                    total+=(long)size;
                    current+=(long)size;
                    peak=Math.Max(peak,live.Count);
                    peakBytes=Math.Max(peakBytes,current);
                }
                else if(kind==3)
                {
                    if(pending!=0 || !live.ContainsKey(pointer) || size==0) errors.Add("invalid resize input");
                    pending=pointer;
                }
                else if(kind==4)
                {
                    if(!live.Remove(pending,out var old) || pointer==0 || live.ContainsKey(pointer)) errors.Add("invalid resize result");
                    // The allocator can keep or move storage. Its internal transient footprint
                    // is not visible here; track requested live payload after the call.
                    live[pointer]=(old.Id,(long)size);
                    if((long)size>old.Size)
                        Marshal.Copy(Enumerable.Repeat((byte)0xA5,checked((int)((long)size-old.Size))).ToArray(),0,pointer+(int)old.Size,checked((int)((long)size-old.Size)));
                    current+=(long)size-old.Size;
                    peakBytes=Math.Max(peakBytes,current);
                    resizedBytes+=(long)size;
                    resizes++;
                    events.Add($"r{old.Id}:{size}");
                    pending=0;
                }
                else if(size==0 || !live.Remove(pointer,out var value)) errors.Add("invalid release");
                else { current-=value.Size; events.Add($"d{value.Id}"); }
            };
            Reallocator resize=(heap,flags,pointer,size)=>
            {
                // Allocate while old storage is live: every successful resize must move.
                // This exercises pointer replacement and owns the temporary footprint.
                var replacement=HeapAlloc(heap,flags,(nuint)size);
                if(replacement==0) return 0;
                var bytes=checked((int)Math.Min(live[pointer].Size,(long)size));
                var contents=new byte[bytes];
                Marshal.Copy(pointer,contents,0,bytes);
                Marshal.Copy(contents,0,replacement,bytes);
                if(pointer==replacement || !HeapFree(heap,0,pointer)) errors.Add("forced relocation failed");
                return replacement;
            };
            var handle=NativeLibrary.Load(libraryPath);
            try
            {
                Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle,"set_observer"))(Marshal.GetFunctionPointerForDelegate(observer));
                if(forceMove)
                    Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle,"set_resize"))(Marshal.GetFunctionPointerForDelegate(resize));
                var result=Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle,"run"))();
                Assert.Equal(reference.ExitCode,result);
                Assert.Empty(errors);
                Assert.Empty(live);
                Assert.Equal(0,current);
                Assert.Equal(test.Events,events);
                Assert.Equal(0,pending);
                Assert.Equal(reference.ReallocationCount,resizes);
                Assert.Equal(reference.TotalReallocatedPayloadBytes,resizedBytes);
                Assert.Equal(reference.AllocationCount,count);
                Assert.Equal(reference.DropCount,count);
                Assert.Equal(reference.PeakLiveObjects,peak);
                Assert.Equal(reference.TotalAllocatedPayloadBytes,total);
                Assert.Equal(reference.PeakLivePayloadBytes,peakBytes);
            }
            finally { NativeLibrary.Free(handle); GC.KeepAlive(observer); GC.KeepAlive(resize); }
        }
    }

    [DllImport("kernel32.dll")]
    private static extern nint HeapAlloc(nint heap,uint flags,nuint size);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool HeapFree(nint heap,uint flags,nint pointer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint Reallocator(nint heap,uint flags,nint pointer,ulong size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind,nint pointer,ulong size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint observer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
