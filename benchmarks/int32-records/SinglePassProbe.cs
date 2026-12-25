using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

public static class SinglePassRecordsProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Kernel(nint data,int length,out int sum,out int count,out int error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int RawKernel(nint data,int length,nint sum,nint count,nint error);
    public sealed record GuardRow(int Length,int InputSide,int OutputSide,int InvalidTail,Int32RecordsProbe.Output Output);
    public sealed record AliasRow(int InputIndex,int Kind,int Success,int SumSlot,int CountSlot,int ErrorSlot);

    public static Int32RecordsProbe.Report Run(string path,string label,Stream? records=null)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        try {return Validate(Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"summarize_once")),label,records);}
        finally {NativeLibrary.Free(module);}
    }

    public static Int32RecordsProbe.Report Validate(Kernel kernel,string label,Stream? records=null)
    {
        int count=0,accepted=0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach(byte[] input in Int32RecordsProbe.Inputs())
        {
            byte[] before=(byte[])input.Clone();
            var pin=GCHandle.Alloc(input,GCHandleType.Pinned);
            Int32RecordsProbe.Output actual;
            try
            {
                int ok=kernel(input.Length==0?0:pin.AddrOfPinnedObject(),input.Length,out int sum,out int n,out int error);
                if(ok!=0&&ok!=1) throw new InvalidOperationException("Invalid success representation.");
                actual=new(ok==1,sum,n,error);
            }
            finally {pin.Free();}
            if(actual!=Int32RecordsProbe.Oracle(input)||!input.AsSpan().SequenceEqual(before)) throw new InvalidOperationException(label+" wrong record/input: "+count);
            using var buffer=new MemoryStream();
            using(var writer=new BinaryWriter(buffer,Encoding.UTF8,leaveOpen:true))
            {
                writer.Write(input.Length);writer.Write(input);writer.Write(actual.Success?1:0);
                writer.Write(actual.Sum);writer.Write(actual.Count);writer.Write(actual.ErrorOffset);
            }
            byte[] record=buffer.ToArray();hash.AppendData(record);records?.Write(record);
            count++;if(actual.Success) accepted++;
        }
        return new(label,count,accepted,count-accepted,Convert.ToHexString(hash.GetHashAndReset()));
    }

    public static List<GuardRow> Guards(string path)
    {
        int page=Environment.SystemPageSize;
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        nint input=VirtualAlloc(0,(nuint)(3*page),0x3000,0x04),output=VirtualAlloc(0,(nuint)(3*page),0x3000,0x04);
        if(input==0||output==0) throw new InvalidOperationException("VirtualAlloc failed.");
        try
        {
            foreach(nint p in new[]{input,output}) {Protect(p,page,0x01);Protect(p+2*page,page,0x01);}
            var kernel=Marshal.GetDelegateForFunctionPointer<RawKernel>(NativeLibrary.GetExport(module,"summarize_once"));
            var rows=new List<GuardRow>();
            byte[] sentinel=Enumerable.Repeat((byte)0x5A,page).ToArray();
            foreach(int length in new[]{0,1,2,3,7,15,16,17,31,32,33,255,256,257,4095,4096})
            foreach(int inputSide in new[]{0,1})
            foreach(int outputSide in new[]{0,1})
            foreach(int invalid in new[]{0,1})
            {
                byte[] data=Enumerable.Repeat((byte)97,length).ToArray();
                if(length>=3) {data[^2]=9;data[^1]=49;}
                if(length>0&&invalid==1) data[^1]=255;
                nint from=inputSide==0?input+page:input+2*page-length;
                nint to=outputSide==0?output+page:output+2*page-12;
                Protect(input+page,page,0x04);
                if(length>0) Marshal.Copy(data,0,from,length);
                Protect(input+page,page,0x02);
                Marshal.Copy(sentinel,0,output+page,page);
                int ok=kernel(from,length,to,to+4,to+8);
                var actual=new Int32RecordsProbe.Output(ok==1,Marshal.ReadInt32(to),Marshal.ReadInt32(to+4),Marshal.ReadInt32(to+8));
                if((ok!=0&&ok!=1)||actual!=Int32RecordsProbe.Oracle(data)) throw new InvalidOperationException("Guard-page parse differs.");
                byte[] written=new byte[page];Marshal.Copy(output+page,written,0,page);
                int begin=(int)(to-output-page);
                if(written.Where((_,i)=>i<begin||i>=begin+12).Any(b=>b!=0x5A)) throw new InvalidOperationException("Out-of-range output write.");
                rows.Add(new(length,inputSide,outputSide,invalid,actual));
            }
            return rows;
        }
        finally {VirtualFree(input,0,0x8000);VirtualFree(output,0,0x8000);NativeLibrary.Free(module);}
    }

    public static List<AliasRow> Aliases(string path)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path)),storage=Marshal.AllocHGlobal(256);int index=0;
        var rows=new List<AliasRow>();
        try
        {
            var kernel=Marshal.GetDelegateForFunctionPointer<RawKernel>(NativeLibrary.GetExport(module,"summarize_once"));
            foreach(byte[] input in Int32RecordsProbe.Inputs().Take(32))
            foreach(int kind in new[]{0,1,2})
            {
                Marshal.Copy(input,0,storage,input.Length);
                nint sum=kind==2?storage:storage+128,count=kind==1?sum:sum+4,error=kind==1?sum:sum+8;
                int ok=kernel(input.Length==0?0:storage,input.Length,sum,count,error);
                var expected=Int32RecordsProbe.Oracle(input);
                if(ok!=(expected.Success?1:0)||Marshal.ReadInt32(sum)!=(kind==1?expected.ErrorOffset:expected.Sum)||
                    Marshal.ReadInt32(count)!=(kind==1?expected.ErrorOffset:expected.Count)||Marshal.ReadInt32(error)!=expected.ErrorOffset)
                    throw new InvalidOperationException("Copy-out alias semantics differ.");
                rows.Add(new(index/3,kind,ok,Marshal.ReadInt32(sum),Marshal.ReadInt32(count),Marshal.ReadInt32(error)));index++;
            }
            return rows;
        }
        finally {Marshal.FreeHGlobal(storage);NativeLibrary.Free(module);}
    }

    public static void Invalid(string path,int kind)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        try
        {
            var kernel=Marshal.GetDelegateForFunctionPointer<RawKernel>(NativeLibrary.GetExport(module,"summarize_once"));
            _=kernel(4,1,4,8,kind==0?0:kind==1?1:6);
            throw new InvalidOperationException("Invalid output returned.");
        }
        finally {NativeLibrary.Free(module);}
    }

    private static void Protect(nint address,int size,uint flags)
    {
        if(!VirtualProtect(address,(nuint)size,flags,out _)) throw new InvalidOperationException("VirtualProtect failed.");
    }
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint type,out uint old);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}
