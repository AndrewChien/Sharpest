using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=3)throw new ArgumentException("<native.dll> <inputs.bin> <new-outputs.bin>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Transcode(Path.GetFullPath(args[0]),args[1],args[2])));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ConvertCheck(nint source,int length,nint expected,int expectedLength,int capacity,int expectedError);
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();

    public static object Transcode(string path,string inputs,string outputs)
    {
        string identity=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module=NativeLibrary.Load(path);
        try
        {
            var kernels=new[]{"decode","encode","owned_decode","owned_encode"}.Select(n=>Marshal.GetDelegateForFunctionPointer<ConvertCheck>(NativeLibrary.GetExport(module,n))).ToArray();
            foreach(var kernel in kernels)if(kernel(0,0,0,0,0,-1)!=0)throw new InvalidOperationException("Empty warmup failed.");
            object calibration;var imports=Imports(module);
            using(var observer=new Observer(module))
            {
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0)throw new InvalidOperationException("IAT control failed.");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using var reader=new BinaryReader(File.OpenRead(inputs));using var writer=new BinaryWriter(new FileStream(outputs,FileMode.CreateNew));
            if(reader.ReadInt32()!=0x00870002)throw new InvalidOperationException("Input version.");
            int count=reader.ReadInt32();var rows=new List<object>();
            for(int i=0;i<count;i++)
            {
                int kind=reader.ReadInt32(),error=reader.ReadInt32(),length=reader.ReadInt32(),expectedLength=reader.ReadInt32(),capacity=reader.ReadInt32();
                if(kind is <0 or >1||length<0||expectedLength<0)throw new InvalidOperationException("Input shape.");
                byte[] source=reader.ReadBytes(checked(length*(kind==0?1:2))),expected=reader.ReadBytes(checked(expectedLength*(kind==0?2:1)));
                if(source.Length!=length*(kind==0?1:2)||expected.Length!=expectedLength*(kind==0?2:1))throw new EndOfStreamException();
                var a=GCHandle.Alloc(source,GCHandleType.Pinned);var b=GCHandle.Alloc(expected,GCHandleType.Pinned);
                try
                {
                    for(int kernel=kind;kernel<4;kernel+=2){
                    int actual;object heap;
                    using(var observer=new Observer(module))
                    {
                        actual=kernels[kernel](a.AddrOfPinnedObject(),length,b.AddrOfPinnedObject(),expectedLength,capacity,error);
                        heap=observer.BufferResult(kind==0?"decode":"encode",length,error,actual);
                    }
                    if(actual!=0)throw new InvalidOperationException("Full output comparison failed at "+i);
                    writer.Write(actual);rows.Add(new{Index=i,Kernel=kernel,Kind=kind,Length=length,ExpectedLength=expectedLength,Capacity=capacity,Error=error,Heap=heap});}
                }
                finally{b.Free();a.Free();}
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidOperationException("Trailing input.");
            if(identity!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())throw new InvalidOperationException("Library changed.");
            return new{PrimaryBaseline="Rust",Runtime=Environment.Version.ToString(),LibrarySha256=identity,Calibration=calibration,Cases=count,Rows=rows};
        }
        finally{NativeLibrary.Free(module);}
    }
}
