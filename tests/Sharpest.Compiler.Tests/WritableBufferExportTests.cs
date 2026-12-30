using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class WritableBufferExportTests
{
    private const string Source="""
        using System;
        static class Api
        {
            public static int Bytes(Span<byte> data,int seed)
            {
                for(int i=0;i<data.Length;i++) data[i]=(byte)(data[i]+seed+i);
                return data.Length;
            }
            public static void Chars(Span<char> data) { data.Reverse(); }
            public static int Mixed(ReadOnlySpan<byte> a,int seed,Span<byte> b,ReadOnlySpan<byte> c,Span<char> d,out int total,out int count)
            {
                total=seed;
                foreach(byte value in a) total+=value;
                foreach(byte value in c) total+=value;
                for(int i=0;i<b.Length;i++) b[i]=(byte)(b[i]+total+i);
                for(int i=0;i<d.Length;i++) d[i]=(char)(d[i]+total+i);
                count=b.Length+d.Length;
                return total;
            }
            public static int Touch(ReadOnlySpan<byte> a,Span<byte> b,Span<char> c,ReadOnlySpan<char> d,out int value)
            {
                b[0]=a[0];c[0]=d[0];value=b[0]+c[0];return value;
            }
            public static int Unused(ReadOnlySpan<byte> a,Span<byte> b,Span<char> c,ReadOnlySpan<char> d,out int value)
            { value=23;return 17; }
        }
        """;
    private static Compilation Compile()=>Compilation.CreateLibrary(new SourceFile("writable.sp",Source));

    [Theory]
    [InlineData("Span<byte>")]
    [InlineData("Span<char>")]
    public void Value_writable_buffers_are_exportable(string type)
    {
        var c=Compilation.CreateLibrary(new SourceFile("abi.sp",$"using System;static class Api{{public static int Run({type} data)=>data.Length;}}"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        Assert.Contains("(ptr %a0_data, i32 %a0_length)",c.EmitLibraryLlvm([new("run","Api.Run")]));
    }

    [Theory]
    [InlineData("in","byte")]
    [InlineData("ref","byte")]
    [InlineData("out","byte")]
    [InlineData("in","char")]
    [InlineData("ref","char")]
    [InlineData("out","char")]
    public void Reference_writable_view_handles_remain_rejected(string mode,string element)
    {
        var c=Compilation.CreateLibrary(new SourceFile("abi.sp",$"using System;static class Api{{public static int Run({mode} Span<{element}> data)=>0;}}"));
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP3013");
    }

    [Fact]
    public void Wrapper_checks_complete_byte_ranges_before_constructing_views()
    {
        var c=Compile();Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        string ir=c.EmitLibraryLlvm([new("mixed","Api.Mixed")]);
        string wrapper=ir[ir.IndexOf("define i32 @sharpest_export_mixed",StringComparison.Ordinal)..];
        Assert.Contains("(ptr %a0_data, i32 %a0_length, i32 %a1, ptr %a2_data, i32 %a2_length, ptr %a3_data, i32 %a3_length, ptr %a4_data, i32 %a4_length, ptr %a5, ptr %a6)",wrapper);
        Assert.Contains("mul i64 %a4_range_length, 2",wrapper);
        Assert.Contains("icmp ult i64 %a4_range_end, %a4_range_start",wrapper);
        Assert.Contains("%a2_a4_overlap",wrapper);
        Assert.DoesNotContain("%a0_a3_overlap",wrapper);
        Assert.DoesNotContain("noalias",wrapper);
        Assert.DoesNotContain("inttoptr",wrapper);
        Assert.True(wrapper.IndexOf("%a3_a4_invalid",StringComparison.Ordinal)<wrapper.IndexOf("label %invalid",StringComparison.Ordinal));
        Assert.True(wrapper.IndexOf("valid:",StringComparison.Ordinal)<wrapper.IndexOf("insertvalue",StringComparison.Ordinal));
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pinned_buffers_support_disjoint_subranges_shared_reads_and_ordered_copyout(bool optimize)
    {
        var c=Compile();Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"mixed.dll"),[new("mixed","Api.Mixed")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var mixed=Marshal.GetDelegateForFunctionPointer<Mixed>(NativeLibrary.GetExport(module,"mixed"));
            foreach(int length in new[]{0,1,7,16})foreach(int seed in new[]{int.MinValue,-7,0,int.MaxValue})foreach(int alias in Enumerable.Range(0,5))
            {
                byte[] data=Enumerable.Range(0,160).Select(i=>(byte)(i*13+1)).ToArray(),expected=(byte[])data.Clone();
                int total=unchecked(seed+data.Take(length).Sum(b=>(int)b)+data.Skip(1).Take(length).Sum(b=>(int)b));
                for(int i=0;i<length;i++)expected[32+i]=unchecked((byte)(expected[32+i]+total+i));
                for(int i=0;i<length;i++)BitConverter.GetBytes(unchecked((char)(BitConverter.ToChar(data,64+i*2)+total+i))).CopyTo(expected,64+i*2);
                int first=alias switch {2=>0,3=>32,4=>64,_=>128},second=alias==1?first:132;
                BitConverter.GetBytes(total).CopyTo(expected,first);BitConverter.GetBytes(length*2).CopyTo(expected,second);
                var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
                try
                {
                    nint pointer=pin.AddrOfPinnedObject();
                    GC.Collect();GC.WaitForPendingFinalizers();
                    Assert.Equal(total,mixed(pointer,length,seed,pointer+32,length,pointer+1,length,pointer+64,length,pointer+first,pointer+second));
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
    public async Task Adjacent_and_empty_regions_are_valid_even_inside_another_view(bool optimize)
    {
        var c=Compile();using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"empty.dll"),[new("unused","Api.Unused")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath),memory=Marshal.AllocHGlobal(64);
        try
        {
            var unused=Marshal.GetDelegateForFunctionPointer<FourViews>(NativeLibrary.GetExport(module,"unused"));
            // Every nonempty region is adjacent; the two readonly regions may also overlap.
            Assert.Equal(17,unused(memory,8,memory+8,8,memory+16,4,memory+24,4,memory+40));
            Assert.Equal(17,unused(memory,8,memory+8,8,memory+16,4,memory,4,memory+40));
            foreach(nint empty in new[]{(nint)0,memory,memory+4,memory+8})
            {
                Assert.Equal(17,unused(memory,8,empty,0,empty,0,memory,4,memory+40));
                Assert.Equal(17,unused(empty,0,memory,8,memory+8,4,empty,0,memory+40));
            }
            Assert.Equal(23,Marshal.ReadInt32(memory,40));
        }
        finally{Marshal.FreeHGlobal(memory);NativeLibrary.Free(module);}
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Writes_stop_at_both_guard_pages_and_preserve_every_char_bit_pattern(bool optimize)
    {
        var c=Compile();using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"guard.dll"),[new("bytes","Api.Bytes"),new("chars","Api.Chars")],optimize);
        nint module=NativeLibrary.Load(build.LibraryPath);int page=Environment.SystemPageSize;
        nint memory=VirtualAlloc(0,(nuint)(page*3),0x3000,0x04);Assert.NotEqual(0,memory);
        try
        {
            Assert.True(VirtualProtect(memory,(nuint)page,0x01,out _));Assert.True(VirtualProtect(memory+page*2,(nuint)page,0x01,out _));
            var bytes=Marshal.GetDelegateForFunctionPointer<Bytes>(NativeLibrary.GetExport(module,"bytes"));
            var chars=Marshal.GetDelegateForFunctionPointer<Chars>(NativeLibrary.GetExport(module,"chars"));
            foreach(int width in new[]{1,2})foreach(int length in new[]{0,1,2,7,15,16,17,31,32,33,127,128,129,page/2})foreach(bool end in new[]{false,true})
            {
                for(int i=0;i<page;i++)Marshal.WriteByte(memory+page,i,0xA5);
                int offset=end?page-length*width:0;nint data=memory+page+offset;
                byte[] expected=Enumerable.Repeat((byte)0xA5,page).ToArray();
                if(width==1)
                {
                    for(int i=0;i<length;i++)expected[offset+i]=unchecked((byte)(0xA5-7+i));
                    Assert.Equal(length,bytes(data,length,-7));
                }
                else
                {
                    for(int i=0;i<length;i++)Marshal.WriteInt16(data,i*2,unchecked((short)(i*197+0xD800)));
                    for(int i=0;i<length;i++)BitConverter.GetBytes(unchecked((ushort)((length-i-1)*197+0xD800))).CopyTo(expected,offset+i*2);
                    chars(data,length);
                }
                Assert.Equal(expected,Enumerable.Range(0,page).Select(i=>Marshal.ReadByte(memory+page,i)).ToArray());
            }
            Assert.Equal(0,bytes(0,0,7));chars(0,0);
            Assert.Equal(0,bytes(memory,0,7));chars(memory+page*2,0);
            char[] all=Enumerable.Range(0,65536).Select(i=>(char)i).ToArray();var pin=GCHandle.Alloc(all,GCHandleType.Pinned);
            try{chars(pin.AddrOfPinnedObject(),all.Length);Assert.Equal(Enumerable.Range(0,65536).Select(i=>(char)(65535-i)),all);}
            finally{pin.Free();}
        }
        finally{Assert.True(VirtualFree(memory,0,0x8000));NativeLibrary.Free(module);}
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invalid_shapes_wraparound_and_overlaps_abort_before_any_foreign_access(bool optimize)
    {
        var c=Compile();using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(c,Path.Combine(directory.Path,"invalid.dll"),[new("touch","Api.Touch"),new("unused","Api.Unused")],optimize);
        static string Ptr(long n)=>n==0?"null":$"inttoptr(i64 {n} to ptr)";
        string[] baseline=["ptr "+Ptr(16),"i32 2","ptr "+Ptr(32),"i32 2","ptr "+Ptr(48),"i32 2","ptr "+Ptr(64),"i32 2","ptr "+Ptr(80)];
        var cases=new List<(string Name,string[] Args)>();
        void Add(string name,params (int Index,string Value)[] edits){var args=(string[])baseline.Clone();foreach(var edit in edits)args[edit.Index]=edit.Value;cases.Add((name,args));}
        foreach(int at in new[]{0,2,4,6})
        {
            Add($"negative-{at}",(at+1,"i32 -1"));Add($"null-{at}",(at,"ptr null"));
            Add($"wrap-{at}",(at,"ptr "+Ptr(-2)),(at+1,"i32 4"));
        }
        foreach(int at in new[]{4,6})foreach(int length in new[]{0,1})Add($"alignment-{at}-{length}",(at,"ptr "+Ptr(49)),(at+1,$"i32 {length}"));
        foreach(long pointer in new long[]{0,1,6})Add($"out-{pointer}",(8,"ptr "+Ptr(pointer)));
        Add("wide-char-range",(4,"ptr "+Ptr(4294967296)),(5,"i32 2147483647"),(6,"ptr "+Ptr(8589934588)),(7,"i32 1"));
        // All five pairs involving mutable views, in both address orders, including nesting.
        foreach(var (a,b) in new[]{(0,2),(0,4),(2,4),(2,6),(4,6)})
        {
            // Keep the tested pair far from all untouched descriptors, so no third view masks a missing check.
            Add($"same-{a}-{b}",(a,"ptr "+Ptr(256)),(b,"ptr "+Ptr(256)));
            foreach(bool reverse in new[]{false,true})
            {
                Add($"partial-{a}-{b}-{reverse}",(a,"ptr "+Ptr(reverse?258:256)),(a+1,"i32 4"),(b,"ptr "+Ptr(reverse?256:258)),(b+1,"i32 4"));
                Add($"nested-{a}-{b}-{reverse}",(a,"ptr "+Ptr(reverse?258:256)),(a+1,$"i32 {(reverse?1:8)}"),(b,"ptr "+Ptr(reverse?256:258)),(b+1,$"i32 {(reverse?8:1)}"));
            }
        }
        foreach(var (name,args) in cases)foreach(string entry in new[]{"touch","unused"})
        {
            string driver=$$"""
                target triple = "x86_64-pc-windows-msvc"
                declare i32 @sharpest_export_{{entry}}(ptr,i32,ptr,i32,ptr,i32,ptr,i32,ptr)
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

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Bytes(nint data,int length,int seed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Chars(nint data,int length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Mixed(nint a,int aLength,int seed,nint b,int bLength,nint c,int cLength,nint d,int dLength,nint total,nint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FourViews(nint a,int aLength,nint b,int bLength,nint c,int cLength,nint d,int dLength,nint value);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint oldProtection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}
