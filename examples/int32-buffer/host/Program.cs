using System.Runtime.InteropServices;
using System.Text.Json;

if(args.Length!=1)throw new ArgumentException("<sharpest.dll>");
nint module=NativeLibrary.Load(Path.GetFullPath(args[0]));
try
{
    var transform=Marshal.GetDelegateForFunctionPointer<Transform>(NativeLibrary.GetExport(module,"transform"));
    int cases=0;
    foreach(int length in new[]{0,1,7,17,129,4096})foreach(int seed in new[]{int.MinValue,-7,0,int.MaxValue})
    foreach(int capacity in new[]{Math.Max(0,length-1),length,length+3})
    {
        int[] source=Enumerable.Range(0,length).Select(i=>unchecked(int.MinValue+i*0x3F123457)).ToArray();
        int[] before=(int[])source.Clone(),destination=Enumerable.Repeat(0x5A5A5A5A,capacity+8).ToArray();
        int[] expected=(int[])destination.Clone();bool success=capacity>=length;int sum=seed;
        if(success)for(int i=0;i<length;i++){int value=unchecked(source[i]*33+seed+i);expected[i+4]=value;sum=unchecked(sum+value);}
        var a=GCHandle.Alloc(source,GCHandleType.Pinned);var b=GCHandle.Alloc(destination,GCHandleType.Pinned);
        try
        {
            int status=transform(length==0?0:a.AddrOfPinnedObject(),length,b.AddrOfPinnedObject()+16,capacity,seed,out int written,out int checksum);
            if(status!=(success?1:0)||written!=(success?length:0)||checksum!=sum||!source.SequenceEqual(before)||!destination.SequenceEqual(expected))
                throw new InvalidOperationException($"Integer batch mismatch: {length}/{capacity}/{seed}");
            cases++;
        }
        finally{b.Free();a.Free();}
    }
    Console.WriteLine(JsonSerializer.Serialize(new{Success=true,Runtime=Environment.Version.ToString(),Cases=cases}));
}
finally{NativeLibrary.Free(module);}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Transform(nint source,int length,nint destination,int capacity,int seed,out int written,out int checksum);
