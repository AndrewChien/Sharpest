using System.Runtime.InteropServices;
using System.Security.Cryptography;

static class GuardProbe
{
    public sealed record Row(int Length,int Side,int InvalidTail,string InputSHA256,Int32RecordsProbe.Output Output);

    public static List<Row> Run(string path)
    {
        int page=Environment.SystemPageSize;
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        nint memory=VirtualAlloc(0,(nuint)(3*page),0x3000,0x04);
        if(memory==0) throw new InvalidOperationException("VirtualAlloc failed.");
        try
        {
            Protect(memory,page,0x01);Protect(memory+2*page,page,0x01);
            var kernel=Marshal.GetDelegateForFunctionPointer<Int32RecordsProbe.Kernel>(NativeLibrary.GetExport(module,"summarize"));
            var rows=new List<Row>();
            foreach(int length in new[]{0,1,2,3,7,15,16,17,31,32,33,255,256,257,4095,4096})
            foreach(int side in new[]{0,1})
            foreach(int invalid in new[]{0,1})
            {
                if(length>page) throw new InvalidOperationException("Unexpected page size.");
                var data=Enumerable.Repeat((byte)97,length).ToArray();
                if(length>=3) {data[^2]=9;data[^1]=49;}
                if(length>0&&invalid==1) data[^1]=255;
                nint pointer=side==0?memory+page:memory+2*page-length;
                Protect(memory+page,page,0x04);
                if(length>0) Marshal.Copy(data,0,pointer,length);
                Protect(memory+page,page,0x02);
                int ok=kernel(pointer,length,0);
                var actual=new Int32RecordsProbe.Output(ok==1,kernel(pointer,length,1),kernel(pointer,length,2),kernel(pointer,length,3));
                if((ok!=0&&ok!=1)||actual!=Int32RecordsProbe.Oracle(data)) throw new InvalidOperationException("Guard-page parse differs.");
                rows.Add(new(length,side,invalid,Convert.ToHexString(SHA256.HashData(data)),actual));
            }
            return rows;
        }
        finally
        {
            bool freed=VirtualFree(memory,0,0x8000);NativeLibrary.Free(module);
            if(!freed) throw new InvalidOperationException("VirtualFree failed.");
        }
    }

    private static void Protect(nint address,int size,uint flags)
    {
        if(!VirtualProtect(address,(nuint)size,flags,out _)) throw new InvalidOperationException("VirtualProtect failed.");
    }
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint oldProtection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}
