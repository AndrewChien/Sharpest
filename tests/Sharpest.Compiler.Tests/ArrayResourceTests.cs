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
        foreach (var test in Cases.Select(c => (Source: ArrayCases.Source(c.Body),c.Events))
            .Concat(viewCases.Select(c => (Source: SpanCases.Source(c.Body),c.Events))))
        {
            var compilation=FrontendTests.Compile(test.Source);
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var reference=compilation.InterpretWithResources();
            var ir=OwnerNativeTests.Instrument(compilation.EmitLibraryLlvm([new("run","Program.Main")]));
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
                if(kind==0)
                {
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
