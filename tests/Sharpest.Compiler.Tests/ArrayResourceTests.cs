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
    [InlineData(false)]
    [InlineData(true)]
    public async Task Actual_array_buffers_match_hand_written_allocation_and_release_traces(bool optimize)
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
            ("List<Leaf> a=new(1); a.Add(Make(7)); a.Add(Make(8)); return a.Count;", ["a1:8","a2:4","a3:4","a4:16","d1","d2","d3","d4"]),
            ("List<Leaf> a=new(1); a.Add(Make(7)); a.Add(Make(8)); a.Add(Make(9)); return a.Count;", ["a1:8","a2:4","a3:4","a4:16","d1","a5:4","a6:32","d4","d2","d3","d5","d6"]),
            ("return BuildUntil(7,3);", ["a1:56","a2:4","a3:4","a4:4","d2","d3","d4","d1"]),
            ("return BuildUntil(7,0);", ["a1:56","d1"]),
            ("List<Leaf> a=new(4); a.Add(Make(7)); a[0]=Make(9); return a.Count;", ["a1:32","a2:4","a3:4","d2","d3","d1"]),
            ("List<Entry> a=new(1); a.Add(MakeEntry(1)); a.Add(MakeEntry(7)); return a.Count;", ["a1:24","a2:4","a3:4","a4:4","a5:4","a6:48","d1","d2","d3","d4","d5","d6"]),
            ("List<Leaf> a=Build(1); List<Leaf> b=a; return b.Count;", ["a1:8","a2:4","d2","d1"]),
            ("List<Leaf> a=Build(1); a=a; return a.Count;", ["a1:8","a2:4","d2","d1"]),
            ("List<Leaf> a=Build(1); a=Build(1); return a.Count;", ["a1:8","a2:4","a3:8","a4:4","d2","d1","d4","d3"]),
            ("Build(1).Add(Make(7)); return 0;", ["a1:8","a2:4","a3:4","a4:16","d1","d2","d3","d4"]),
            ("Tree t=new() { Value=1,Children=new(2) }; t.Children.Add(new() { Value=7,Children=new() }); return t.Children.Count;", ["a1:24","a2:16","a3:24","d3","d2","d1"])
        };
        var conversionCases = new (string Body,string[] Events)[] {
            ("List<Leaf> a=new(); Leaf[] b=a.IntoArray(); return b.Length;", []),
            ("List<Leaf> a=new(5); Leaf[] b=a.IntoArray(); return b.Length;", ["a1:40","d1"]),
            ("List<Leaf> a=Build(2); Leaf[] b=a.IntoArray(); return b.Length;", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("List<Leaf> a=new(5); a.Add(Make(3)); a.Add(Make(5)); Leaf[] b=a.IntoArray(); return b.Length;", ["a1:40","a2:4","a3:4","a4:16","d1","d2","d3","d4"]),
            ("List<Entry> a=new(3); a.Add(MakeEntry(1)); Entry[] b=a.IntoArray(); return b.Length;", ["a1:72","a2:4","a3:4","a4:24","d1","d2","d3","d4"]),
            ("List<Entry> a=new(1); a.Add(MakeEntry(1)); Entry[] b=a.IntoArray(); return b.Length;", ["a1:24","a2:4","a3:4","d2","d3","d1"]),
            ("Build(2).IntoArray(); return 0;", ["a1:16","a2:4","a3:4","d2","d3","d1"]),
            ("List<Leaf> a=Build(1); Leaf[] b=TakeAndRestore(ref a); return b.Length;", ["a1:8","a2:4","d2","d1"]),
            ("Shelf h=new() { Values=Build(1) }; Leaf[] b=h.Values.IntoArray(); return b.Length;", ["a1:16","a2:8","a3:4","d3","d2","d1"]),
            ("List<int> a=new(5); a.Add(7); int[] b=a.IntoArray(); return b.Length;", ["a1:20","a2:4","d1","d2"]),
            ("List<bool> a=new(5); a.Add(true); bool[] b=a.IntoArray(); return b.Length;", ["a1:5","a2:1","d1","d2"]),
            ("List<Empty> a=new(3); a.Add(new()); Empty[] b=a.IntoArray(); return b.Length;", ["a1:3","a2:1","d1","d2"]),
            ("Leaf[] b=Build(2).IntoArray(); b=Build(1).IntoArray(); return b.Length;", ["a1:16","a2:4","a3:4","a4:8","a5:4","d2","d3","d1","d5","d4"]),
            ("List<Leaf> a=new(4); a.Add(Make(7)); return SumArray(a.IntoArray());", ["a1:32","a2:4","a3:8","d1","d2","d3"]),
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
            ("List<Empty> a=new(3); a.Add(new()); foreach(var item in a.IntoIter()) {} return 0;", ["a1:3","d1"]),
            ("int n=0; foreach(var item in MakeOnce(ref n).IntoIter()) {} return n;", ["a1:16","a2:4","a3:4","d2","d3","d1"])
        };
        foreach (var test in Cases.Select(c => (Source: ArrayCases.Source(c.Body),c.Events))
            .Concat(viewCases.Select(c => (Source: SpanCases.Source(c.Body),c.Events)))
            .Concat(ownedCases.Select(c => (Source: OwnedArrayCases.Source(c.Body),c.Events)))
            .Concat(listCases.Select(c => (Source: ListCases.Source(c.Body),c.Events)))
            .Concat(conversionCases.Select(c => (Source: IntoArrayCases.Source(c.Body),c.Events)))
            .Concat(iterationCases.Select(c => (Source: IterationCases.Source(c.Body),c.Events))))
        {
            var compilation=FrontendTests.Compile(test.Source);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var reference=compilation.InterpretWithResources();
            var ir=OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run","Program.Main")]));
            var uninitialized=ir.IndexOf("define internal noalias ptr @sharpest_alloc_uninit",StringComparison.Ordinal);
            if(uninitialized>=0)
            {
                var end=ir.IndexOf("}",uninitialized,StringComparison.Ordinal)+1;
                ir=ir[..uninitialized]+ir[uninitialized..end].Replace("%observer(i32 0,","%observer(i32 2,")+ir[end..];
            }
            using var directory=new TestDirectory();
            var objectPath=Path.Combine(directory.Path,"observed.obj");
            var libraryPath=Path.Combine(directory.Path,"observed.dll");
            NativeLlvm.EmitObject(ir,objectPath,optimize,compilation.Lir!.Types);
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,
                ["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib",$"/out:{libraryPath}",objectPath,toolchain.Kernel32Path,
                    "/export:run=sharpest_export_run","/export:set_observer=sharpest_test_set_observer"]);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            var live=new Dictionary<nint,(int Id,long Size)>();
            var events=new List<string>();
            var errors=new List<string>();
            int count=0,peak=0;
            long total=0,current=0,peakBytes=0;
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
                else if(size==0 || !live.Remove(pointer,out var value)) errors.Add("invalid release");
                else { current-=value.Size; events.Add($"d{value.Id}"); }
            };
            var handle=NativeLibrary.Load(libraryPath);
            try
            {
                Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle,"set_observer"))(Marshal.GetFunctionPointerForDelegate(observer));
                var result=Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle,"run"))();
                Assert.Equal(reference.ExitCode,result);
                Assert.Empty(errors);
                Assert.Empty(live);
                Assert.Equal(0,current);
                Assert.Equal(test.Events,events);
                Assert.Equal(reference.AllocationCount,count);
                Assert.Equal(reference.DropCount,count);
                Assert.Equal(reference.PeakLiveObjects,peak);
                Assert.Equal(reference.TotalAllocatedPayloadBytes,total);
                Assert.Equal(reference.PeakLivePayloadBytes,peakBytes);
            }
            finally { NativeLibrary.Free(handle); GC.KeepAlive(observer); }
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind,nint pointer,ulong size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint observer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
