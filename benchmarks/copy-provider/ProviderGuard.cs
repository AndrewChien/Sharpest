using System.Runtime.InteropServices;
using System.Security.Cryptography;

static class ProviderGuard
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Copy(nint destination,nint source,nuint length);
    public static object Run(nint address)
    {
        if(Environment.SystemPageSize!=4096) throw new Exception("4096-byte pages required.");
        var copy=Marshal.GetDelegateForFunctionPointer<Copy>(address);
        copy(0,0,0);
        using var source=new Page();using var destination=new Page();
        byte[] initial=Enumerable.Range(0,4096).Select(i=>unchecked((byte)(i*73+19))).ToArray();
        byte[] blank=Enumerable.Range(0,4096).Select(i=>unchecked((byte)(i*29+23))).ToArray();
        int[] lengths=Enumerable.Range(0,34).Concat(new[]{63,64,65,127,128,129,255,256,257}).ToArray();
        var rows=new List<object>();
        foreach(int n in lengths) foreach(int side in new[]{0,1})
        for(int a=0;a<16;a++) for(int b=0;b<16;b++)
        {
            int from=side==0 ? a : 4096-n-a,to=side==0 ? b : 4096-n-b;
            Marshal.Copy(initial,0,source.Address,4096);Marshal.Copy(blank,0,destination.Address,4096);
            byte[] expected=(byte[])blank.Clone();Array.Copy(initial,from,expected,to,n);
            copy(destination.Address+to,source.Address+from,(nuint)n);
            Check(source.Address,initial);string hash=Check(destination.Address,expected);
            rows.Add(new {Length=n,Side=side,SourceOffset=a,DestinationOffset=b,Mode="separate",SHA256=hash});
        }
        foreach(int n in lengths) foreach(int side in new[]{0,1})
        for(int offset=0;offset<16;offset++) foreach(string mode in new[]{"following","preceding"})
        {
            int start=side==0 ? offset : 4096-2*n-offset;
            int from=mode=="following" ? start : start+n,to=mode=="following" ? start+n : start;
            Marshal.Copy(initial,0,source.Address,4096);byte[] expected=(byte[])initial.Clone();Array.Copy(expected,from,expected,to,n);
            copy(source.Address+to,source.Address+from,(nuint)n);
            rows.Add(new {Length=n,Side=side,SourceOffset=offset,DestinationOffset=offset,Mode=mode,SHA256=Check(source.Address,expected)});
        }
        return new {PageBytes=4096,NullZeroLengthCalls=1,Rows=rows};
    }
    private static string Check(nint pointer,byte[] expected)
    {
        byte[] actual=new byte[4096];Marshal.Copy(pointer,actual,0,4096);
        if(!actual.AsSpan().SequenceEqual(expected)) throw new Exception("Copy exceeded its valid buffer.");
        return Convert.ToHexString(SHA256.HashData(actual));
    }
    private sealed class Page : IDisposable
    {
        private readonly nint reservation;
        public nint Address { get; }
        public Page()
        {
            reservation=VirtualAlloc(0,12288,8192,1);if(reservation==0) throw new Exception("Reserve failed.");
            Address=VirtualAlloc(reservation+4096,4096,4096,4);
            if(Address==0) {VirtualFree(reservation,0,32768);throw new Exception("Commit failed.");}
        }
        public void Dispose() {if(!VirtualFree(reservation,0,32768)) throw new Exception("Release failed.");}
    }
    [DllImport("kernel32.dll")] private static extern nint VirtualAlloc(nint address,nuint size,uint kind,uint protection);
    [DllImport("kernel32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool VirtualFree(nint address,nuint size,uint kind);
}
