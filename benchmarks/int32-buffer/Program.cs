using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=3)throw new ArgumentException("<native.dll> <inputs.bin> <new-outputs.bin>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Batch(Path.GetFullPath(args[0]),args[1],args[2])));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Transform(nint source,int length,nint destination,int capacity,int seed,nint written,nint checksum);
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();

    public static object Batch(string path,string inputs,string outputs)
    {
        string identity=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module=NativeLibrary.Load(path);
        try
        {
            var transform=Marshal.GetDelegateForFunctionPointer<Transform>(NativeLibrary.GetExport(module,"transform"));
            object calibration;var imports=Imports(module);
            using(var observer=new Observer(module))
            {
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0)throw new InvalidOperationException("IAT control failed.");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using var reader=new BinaryReader(File.OpenRead(inputs));
            using var writer=new BinaryWriter(new FileStream(outputs,FileMode.CreateNew));
            int count=reader.ReadInt32();var rows=new List<object>();
            for(int index=0;index<count;index++)
            {
                int length=reader.ReadInt32(),capacity=reader.ReadInt32(),seed=reader.ReadInt32(),alias=reader.ReadInt32();
                if(length<0||capacity<0||alias<0||alias>4)throw new InvalidOperationException("Bad input.");
                int[] source=Enumerable.Repeat(0x5A5A5A5A,length+8).ToArray(),destination=Enumerable.Repeat(unchecked((int)0xA5A5A5A5),capacity+8).ToArray();
                for(int i=0;i<length;i++)source[i+4]=unchecked((i+1)*0x3F123457+seed);
                int[] scalar=[67,68];
                var a=GCHandle.Alloc(source,GCHandleType.Pinned);var b=GCHandle.Alloc(destination,GCHandleType.Pinned);var c=GCHandle.Alloc(scalar,GCHandleType.Pinned);
                try
                {
                    nint p=a.AddrOfPinnedObject()+16,q=b.AddrOfPinnedObject()+16,first=c.AddrOfPinnedObject(),second=first+4;
                    if(alias==1)second=first;
                    if(alias==2||alias==4)first=p;
                    if(alias==3)first=q;
                    if(alias==4)second=q;
                    int result;
                    using(var observer=new Observer(module))
                    {
                        result=transform(length==0?0:p,length,capacity==0?0:q,capacity,seed,first,second);
                        rows.Add(new{Index=index,Length=length,Capacity=capacity,Seed=seed,Alias=alias,
                            Heap=observer.BufferResult("transform",length,seed,result)});
                    }
                    writer.Write(result);writer.Write(Marshal.ReadInt32(first));writer.Write(Marshal.ReadInt32(second));
                    foreach(int value in source)writer.Write(value);
                    foreach(int value in destination)writer.Write(value);
                }
                finally{c.Free();b.Free();a.Free();}
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidOperationException("Trailing input.");
            if(identity!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())throw new InvalidOperationException("Library changed.");
            return new{PrimaryBaseline="Rust",Runtime=Environment.Version.ToString(),LibrarySha256=identity,Calibration=calibration,Cases=count,Rows=rows};
        }
        finally{NativeLibrary.Free(module);}
    }
}
