using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class Int32BufferExportTests
{
    private const string Source="""
        using System;
        static class Probe
        {
            public static int Sum(ReadOnlySpan<int> data,int seed)
            { foreach(int value in data) seed+=value;return seed; }
            public static int Shared(ReadOnlySpan<int> a,ReadOnlySpan<int> b,int seed)=>Sum(a,seed)+Sum(b,0);
            public static int UnusedRead(ReadOnlySpan<int> a,ReadOnlySpan<int> b)=>17;
            public static void Reverse(Span<int> data) { data.Reverse(); }
            public static int Touch(ReadOnlySpan<int> a,Span<int> b,ReadOnlySpan<byte> c,Span<char> d,out int value)
            { b[0]=a[0]+c[0];d[0]=(char)b[0];value=d[0];return value; }
            public static int Unused(ReadOnlySpan<int> a,Span<int> b,ReadOnlySpan<byte> c,Span<char> d,out int value)
            { value=23;return 17; }
        }
        """;
    private static Compilation Compile()
    {
        var c=Compilation.CreateLibrary(new SourceFile("probe.sp",Source),
            new SourceFile("api.sp",File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs/Int32BufferApi.sp"))));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));return c;
    }

    [Theory]
    [InlineData("Span<int>")]
    [InlineData("ReadOnlySpan<int>")]
    public void Integer_views_have_element_lengths_alignment_and_full_64_bit_ranges(string type)
    {
        var c=Compilation.CreateLibrary(new SourceFile("abi.sp",$"using System;static class Api{{public static int Run({type} data)=>data.Length;}}"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        string ir=c.EmitLibraryLlvm([new("run","Api.Run")]);
        string wrapper=ir[ir.IndexOf("define i32 @sharpest_export_run",StringComparison.Ordinal)..];
        Assert.Contains("(ptr %a0_data, i32 %a0_length)",wrapper);
        Assert.Contains("and i64 %a0_address, 3",wrapper);
        Assert.Contains("zext i32 %a0_length to i64",wrapper);
        Assert.Contains("mul i64 %a0_range_length, 4",wrapper);
        Assert.Contains("icmp ult i64 %a0_range_end, %a0_range_start",wrapper);
        Assert.DoesNotContain("noalias",wrapper);
        Assert.True(wrapper.IndexOf("%a0_range_invalid",StringComparison.Ordinal)<wrapper.IndexOf("label %invalid",StringComparison.Ordinal));
        Assert.True(wrapper.IndexOf("valid:",StringComparison.Ordinal)<wrapper.IndexOf("insertvalue",StringComparison.Ordinal));
        Assert.DoesNotContain("@HeapAlloc",ir);
    }

    [Theory]
    [InlineData("in","Span<int>")]
    [InlineData("ref","Span<int>")]
    [InlineData("out","Span<int>")]
    [InlineData("in","ReadOnlySpan<int>")]
    [InlineData("ref","ReadOnlySpan<int>")]
    [InlineData("out","ReadOnlySpan<int>")]
    public void Reference_integer_view_handles_remain_rejected(string mode,string type)
    {
        var c=Compilation.CreateLibrary(new SourceFile("abi.sp",$"using System;static class Api{{public static int Run({mode} {type} data)=>0;}}"));
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP3013");
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Batch_preserves_full_values_capacity_failures_and_ordered_aliased_outputs(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"batch.dll"),[new("transform","Sharpest.Numerics.Native.Api.Transform")],optimize);
        Assert.DoesNotContain("@HeapAlloc",File.ReadAllText(Path.ChangeExtension(build.LibraryPath,".codegen.ll")));
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var transform=Marshal.GetDelegateForFunctionPointer<Transform>(NativeLibrary.GetExport(module,"transform"));
            foreach(int length in new[]{0,1,7,17})foreach(int seed in new[]{int.MinValue,-7,0,int.MaxValue})
            foreach(int capacity in new[]{Math.Max(0,length-1),length,length+2})foreach(int alias in Enumerable.Range(0,5))
            {
                int[] data=Enumerable.Range(0,128).Select(i=>unchecked(i*0x3F123457+int.MinValue)).ToArray(),expected=(int[])data.Clone();
                bool success=capacity>=length;int checksum=seed;
                if(success)for(int i=0;i<length;i++){int v=unchecked(data[i]*33+seed+i);expected[32+i]=v;checksum=unchecked(checksum+v);}
                int first=alias switch {2=>0,3=>32,4=>33,_=>96},second=alias==1?first:97;
                expected[first]=success?length:0;expected[second]=checksum;
                var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
                try
                {
                    nint p=pin.AddrOfPinnedObject();
                    Assert.Equal(success?1:0,transform(p,length,p+128,capacity,seed,p+first*4,p+second*4));
                    Assert.Equal(expected,data);
                }
                finally{pin.Free();}
            }
        }
        finally{NativeLibrary.Free(module);}
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Shared_reads_adjacent_regions_empty_views_and_stack_arguments_are_valid(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"shared.dll"),
            [new("shared","Probe.Shared"),new("unused","Probe.Unused"),new("unused_read","Probe.UnusedRead")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath),memory=Marshal.AllocHGlobal(256);
        try
        {
            int[] data=Enumerable.Range(0,64).Select(i=>unchecked(int.MaxValue-i*197)).ToArray();Marshal.Copy(data,0,memory,data.Length);
            var shared=Marshal.GetDelegateForFunctionPointer<Shared>(NativeLibrary.GetExport(module,"shared"));
            var unused=Marshal.GetDelegateForFunctionPointer<Mixed>(NativeLibrary.GetExport(module,"unused"));
            var read=Marshal.GetDelegateForFunctionPointer<ReadPair>(NativeLibrary.GetExport(module,"unused_read"));
            foreach(int n in new[]{0,1,7,17})foreach(int offset in new[]{0,1,3})
            {
                int expected=int.MaxValue;
                for(int i=0;i<n;i++)expected=unchecked(expected+data[i]+data[i+offset]);
                Assert.Equal(expected,shared(memory,n,memory+offset*4,n,int.MaxValue));
            }
            Assert.Equal(17,unused(memory,2,memory+8,2,memory+16,4,memory+20,2,memory+224));
            foreach(nint empty in new[]{(nint)0,memory,memory+4,memory+8})
            {
                Assert.Equal(17,unused(memory,8,empty,0,memory,4,empty,0,memory+224));
                Assert.Equal(17,unused(empty,0,memory,8,empty,0,empty,0,memory+224));
            }
            Assert.Equal(23,Marshal.ReadInt32(memory,224));
            // Unused descriptors exercise integer range arithmetic without dereferencing fake storage.
            Assert.Equal(17,read((nint)16,int.MaxValue,0,0));
        }
        finally{Marshal.FreeHGlobal(memory);NativeLibrary.Free(module);}
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Integer_reads_writes_and_reverse_stop_at_both_guard_pages(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"guard.dll"),
            [new("sum","Probe.Sum"),new("reverse","Probe.Reverse"),new("transform","Sharpest.Numerics.Native.Api.Transform")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);int page=Environment.SystemPageSize;
        nint memory=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04);Assert.NotEqual(0,memory);
        try
        {
            Assert.True(VirtualProtect(memory,(nuint)page,0x01,out _));Assert.True(VirtualProtect(memory+page*2,(nuint)page,0x01,out _));
            var sum=Marshal.GetDelegateForFunctionPointer<Sum>(NativeLibrary.GetExport(module,"sum"));
            var reverse=Marshal.GetDelegateForFunctionPointer<Reverse>(NativeLibrary.GetExport(module,"reverse"));
            var transform=Marshal.GetDelegateForFunctionPointer<Transform>(NativeLibrary.GetExport(module,"transform"));
            foreach(int n in new[]{0,1,2,7,15,16,17,31,32,33,127,128,129,page/4})foreach(bool end in new[]{false,true})
            {
                byte[] expected=Enumerable.Repeat((byte)0xA5,page).ToArray();Marshal.Copy(expected,0,memory+page,page);
                int offset=end?page-n*4:0;nint p=memory+page+offset;
                int[] input=Enumerable.Range(0,n).Select(i=>unchecked(i*0x3F123457+int.MinValue)).ToArray();Marshal.Copy(input,0,p,n);
                for(int i=0;i<n;i++)BitConverter.GetBytes(input[i]).CopyTo(expected,offset+i*4);
                int total=int.MaxValue;foreach(int v in input)total=unchecked(total+v);
                Assert.Equal(total,sum(p,n,int.MaxValue));reverse(p,n);
                for(int i=0;i<n;i++)BitConverter.GetBytes(input[n-i-1]).CopyTo(expected,offset+i*4);
                byte[] actual=new byte[page];Marshal.Copy(memory+page,actual,0,page);Assert.Equal(expected,actual);
                int[] storage=new int[n+4];var pin=GCHandle.Alloc(storage,GCHandleType.Pinned);
                try
                {
                    nint q=pin.AddrOfPinnedObject();
                    Assert.Equal(1,transform(p,n,q,n,-7,q+n*4,q+(n+1)*4));
                    int checksum=-7;
                    for(int i=0;i<n;i++){int value=unchecked(input[n-i-1]*33-7+i);Assert.Equal(value,storage[i]);checksum=unchecked(checksum+value);}
                    Assert.Equal(n,storage[n]);Assert.Equal(checksum,storage[n+1]);
                    Marshal.Copy(input,0,q,n);
                    Assert.Equal(1,transform(q,n,p,n,int.MaxValue,q+n*4,q+(n+1)*4));
                    for(int i=0;i<n;i++)BitConverter.GetBytes(unchecked(input[i]*33+int.MaxValue+i)).CopyTo(expected,offset+i*4);
                    Marshal.Copy(memory+page,actual,0,page);Assert.Equal(expected,actual);
                }
                finally{pin.Free();}
            }
            Assert.Equal(7,sum(0,0,7));reverse(0,0);
            Assert.Equal(7,sum(memory,0,7));reverse(memory+page*2,0);
        }
        finally{Assert.True(VirtualFree(memory,0,0x8000));NativeLibrary.Free(module);}
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invalid_descriptors_wraparound_and_mixed_overlaps_abort_before_foreign_access(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"invalid.dll"),
            [new("touch","Probe.Touch"),new("unused","Probe.Unused"),new("shared","Probe.Shared"),new("unused_read","Probe.UnusedRead")],optimize);
        static string Ptr(long n)=>n==0?"ptr null":$"ptr inttoptr(i64 {n} to ptr)";
        string[] baseline=[Ptr(16),"i32 2",Ptr(64),"i32 2",Ptr(128),"i32 2",Ptr(192),"i32 2",Ptr(224)];
        var cases=new List<(string Name,string[] Args)>();
        void Add(string name,params (int Index,string Value)[] edits){var args=(string[])baseline.Clone();foreach(var edit in edits)args[edit.Index]=edit.Value;cases.Add((name,args));}
        foreach(int at in new[]{0,2,4,6})
        {
            Add($"negative-{at}",(at+1,"i32 -1"));Add($"null-{at}",(at,Ptr(0)));
            Add($"wrap-{at}",(at,Ptr(-4)),(at+1,"i32 8"));
        }
        foreach(int at in new[]{0,2})foreach(int low in new[]{1,2,3})foreach(int n in new[]{0,1})Add($"alignment-{at}-{low}-{n}",(at,Ptr(16+low)),(at+1,$"i32 {n}"));
        foreach(int n in new[]{0,1})Add($"char-alignment-{n}",(6,Ptr(193)),(7,$"i32 {n}"));
        foreach(long pointer in new long[]{0,1,6})Add($"out-{pointer}",(8,Ptr(pointer)));
        Add("wide-int-range",(0,Ptr(4294967296)),(1,"i32 2147483647"),(6,Ptr(12884901880)),(7,"i32 1"));
        foreach(var (a,b) in new[]{(0,2),(0,6),(2,4),(2,6),(4,6)})
        {
            Add($"same-{a}-{b}",(a,Ptr(256)),(b,Ptr(256)));
            foreach(bool reverse in new[]{false,true})
            {
                Add($"partial-{a}-{b}-{reverse}",(a,Ptr(reverse?260:256)),(a+1,"i32 8"),(b,Ptr(reverse?256:260)),(b+1,"i32 8"));
                Add($"nested-{a}-{b}-{reverse}",(a,Ptr(reverse?260:256)),(a+1,$"i32 {(reverse?1:16)}"),(b,Ptr(reverse?256:260)),(b+1,$"i32 {(reverse?16:1)}"));
            }
        }
        foreach(var (name,args) in cases)foreach(string entry in new[]{"touch","unused"})
            await Reject(entry,"ptr,i32,ptr,i32,ptr,i32,ptr,i32,ptr",args,name);
        foreach(int at in new[]{0,2})foreach(string kind in new[]{"negative","null","align-empty","align","wrap"})
        {
            string[] args=[Ptr(16),"i32 2",Ptr(64),"i32 2"];
            args[at]=Ptr(kind switch {"null"=>0,"align-empty" or "align"=>18,"wrap"=>-4,_=>16});
            args[at+1]="i32 "+(kind switch {"negative"=>-1,"align-empty"=>0,_=>2});
            await Reject("unused_read","ptr,i32,ptr,i32",args,$"readonly-{at}-{kind}");
            await Reject("shared","ptr,i32,ptr,i32,i32",[..args,"i32 0"],$"readonly-touch-{at}-{kind}");
        }
        async Task Reject(string entry,string signature,string[] args,string name)
        {
            string driver=$$"""
                target triple = "x86_64-pc-windows-msvc"
                declare i32 @sharpest_export_{{entry}}({{signature}})
                declare dllimport void @ExitProcess(i32) noreturn
                define void @ffi_probe() {
                  %result=call i32 @sharpest_export_{{entry}}({{string.Join(", ",args)}})
                  call void @ExitProcess(i32 99)
                  unreachable
                }
                """;
            // Windows may briefly retain a just-exited image; never overwrite another probe's image.
            string probe=$"driver-{entry}-{name}";
            string obj=Path.Combine(directory.Path,probe+".obj"),exe=Path.Combine(directory.Path,probe+".exe");
            NativeLlvm.EmitObject(driver,obj,optimize);var toolchain=NativeToolchain.Discover();
            var linked=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/entry:ffi_probe","/subsystem:console","/nodefaultlib",$"/out:{exe}",obj,build.ObjectPath,toolchain.Kernel32Path]);
            Assert.True(linked.ExitCode==0,linked.StandardOutput+linked.StandardError);
            Assert.True((await ProcessRunner.RunAsync(exe,[])).ExitCode==70,$"{entry}/{name} did not abort with panic 70");
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Transform(nint source,int length,nint destination,int capacity,int seed,nint written,nint checksum);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Sum(nint data,int length,int seed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Reverse(nint data,int length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Shared(nint a,int an,nint b,int bn,int seed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ReadPair(nint a,int an,nint b,int bn);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Mixed(nint a,int an,nint b,int bn,nint c,int cn,nint d,int dn,nint value);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint oldProtection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}
