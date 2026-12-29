using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=3)throw new ArgumentException("<library.dll> <inputs.bin> <new-outputs.bin>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.ScanBatches(Path.GetFullPath(args[0]),args[1],args[2])));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Scalar(int length,int seed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Batch(int length,int seed,nint output,int count);
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();

    public static object ScanBatches(string path,string inputs,string outputs)
    {
        string identity=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module=NativeLibrary.Load(path);
        try
        {
            string[] names=["forward","reverse","countdown","span_reverse","span_countdown","control"];
            var scalars=names.Select(n=>Marshal.GetDelegateForFunctionPointer<Scalar>(NativeLibrary.GetExport(module,n))).ToArray();
            var batches=names.Select(n=>Marshal.GetDelegateForFunctionPointer<Batch>(NativeLibrary.GetExport(module,n+"_batch"))).ToArray();
            object calibration;var imports=Imports(module);
            using(var observer=new Observer(module))
            {
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0)throw new InvalidOperationException("Heap calibration failed.");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using var reader=new BinaryReader(File.OpenRead(inputs));
            using var writer=new BinaryWriter(new FileStream(outputs,FileMode.CreateNew));
            int total=reader.ReadInt32();if(total!=36)throw new InvalidDataException("36 cases required.");var rows=new List<object>();
            for(int index=0;index<total;index++)
            {
                int export=reader.ReadInt32(),length=reader.ReadInt32(),seed=reader.ReadInt32(),flag=reader.ReadInt32(),budget=reader.ReadInt32(),expected=reader.ReadInt32();
                if(export<0||export>=6||length<0||flag!=0||budget<1)throw new InvalidDataException("Invalid input.");
                foreach(int calls in new[]{0,1,7,64})for(int mode=0;mode<2;mode++)
                {
                    int[] values=Enumerable.Repeat(0x5A5A5A5A,calls+8).ToArray();values.AsSpan(4,calls).Fill(expected^int.MinValue);
                    var pin=GCHandle.Alloc(values,GCHandleType.Pinned);
                    try
                    {
                        using(var observer=new Observer(module))
                        {
                            if(mode==0)for(int i=0;i<calls;i++)values[i+4]=scalars[export](length,seed);
                            else batches[export](length,seed,pin.AddrOfPinnedObject()+16,calls);
                            rows.Add(new{Index=index,Calls=calls,Mode=mode,Heap=observer.BufferResult(names[export],calls,seed,calls==0?0:values[4])});
                        }
                        if(values.Take(4).Concat(values.Skip(calls+4)).Any(v=>v!=0x5A5A5A5A)||values.Skip(4).Take(calls).Any(v=>v!=expected))
                            throw new InvalidDataException("Incomplete result or guard damage.");
                        writer.Write(index);writer.Write(calls);writer.Write(mode);foreach(int value in values)writer.Write(value);
                    }
                    finally{pin.Free();}
                }
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException("Trailing input.");
            if(identity!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())throw new InvalidDataException("Module changed.");
            return new{Runtime=Environment.Version.ToString(),LibrarySha256=identity,Calibration=calibration,Rows=rows};
        }
        finally{NativeLibrary.Free(module);}
    }
}
