using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

public static class FastenshteinProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Kernel(nint first,int firstLength,nint second,int secondLength);
    public sealed record Report(string Implementation,int Inputs,string ResultsSHA256);
    public sealed record GuardRow(int Length,int FirstSide,int SecondSide,int Result);
    public sealed record AliasRow(int Offset,int Length,int Result);

    public static IEnumerable<(char[] First,char[] Second)> Inputs()
    {
        string[] edges=["","a","kitten","sitting","中文","中问","😀","😁","e\u0301","é","\0","\ud800","\udfff","\uffff"];
        foreach(string a in edges)
        foreach(string b in edges) yield return (a.ToCharArray(),b.ToCharArray());
        for(int i=0;i<65536;i++)
        foreach(char fixedValue in new[]{'\0','A','\ud800','\uffff'}) yield return ([(char)i],[fixedValue]);
        uint state=0x5A17u;
        uint Next() {state=unchecked(state*1664525u+1013904223u);return state;}
        for(int i=0;i<512;i++)
        {
            int n=(int)(Next()%65),m=(int)(Next()%65);
            char[] a=new char[n],b=new char[m];
            for(int j=0;j<n;j++) a[j]=(char)(Next()>>8);
            for(int j=0;j<m;j++) b[j]=(char)(Next()>>8);
            yield return (a,b);
        }
        foreach(int length in new[]{127,256,513})
        {
            char[] a=Enumerable.Range(0,length).Select(i=>(char)(i*257)).ToArray();
            char[] b=(char[])a.Clone();b[length/2]='\uffff';
            yield return (a,b);yield return (b,a);
            yield return (a,[]);yield return ([],a);
        }
    }

    public static Report Run(string path,string label,Stream? records=null)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        try {return Validate(Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"distance")),label,records);}
        finally {NativeLibrary.Free(module);}
    }

    public static Report Validate(Kernel kernel,string label,Stream? records=null)
    {
        int count=0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach(var (a,b) in Inputs())
        {
            char[] beforeA=(char[])a.Clone(),beforeB=(char[])b.Clone();
            int actual=Invoke(kernel,a,b),expected=Fastenshtein.Levenshtein.Distance(new string(a),new string(b));
            if(actual!=expected||!a.AsSpan().SequenceEqual(beforeA)||!b.AsSpan().SequenceEqual(beforeB))
                throw new InvalidOperationException(label+" incorrect input/result "+count);
            using var buffer=new MemoryStream();
            using(var writer=new BinaryWriter(buffer,Encoding.UTF8,leaveOpen:true))
            {
                writer.Write(a.Length);foreach(char c in a) writer.Write((ushort)c);
                writer.Write(b.Length);foreach(char c in b) writer.Write((ushort)c);
                writer.Write(actual);
            }
            byte[] data=buffer.ToArray();hash.AppendData(data);records?.Write(data);count++;
        }
        return new(label,count,Convert.ToHexString(hash.GetHashAndReset()));
    }

    public static int Invoke(Kernel kernel,char[] first,char[] second)
    {
        var a=GCHandle.Alloc(first,GCHandleType.Pinned);
        var b=GCHandle.Alloc(second,GCHandleType.Pinned);
        try {return kernel(first.Length==0?0:a.AddrOfPinnedObject(),first.Length,second.Length==0?0:b.AddrOfPinnedObject(),second.Length);}
        finally {b.Free();a.Free();}
    }

    public static List<GuardRow> Guards(string path)
    {
        int page=Environment.SystemPageSize;
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        nint memory=VirtualAlloc(0,(nuint)(6*page),0x3000,0x04);
        if(memory==0) throw new InvalidOperationException("VirtualAlloc failed.");
        try
        {
            foreach(int offset in new[]{0,2,3,5}) Protect(memory+offset*page,page,0x01);
            var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"distance"));
            var rows=new List<GuardRow>();
            foreach(int length in new[]{0,1,2,3,7,15,16,17,31,32,33,127,256,257,2047,2048})
            foreach(int firstSide in new[]{0,1})
            foreach(int secondSide in new[]{0,1})
            {
                char[] a=Enumerable.Range(0,length).Select(i=>(char)(i*257)).ToArray();
                char[] b=Enumerable.Range(0,Math.Min(length,3)).Select(i=>(char)(i*257+1)).ToArray();
                nint from=firstSide==0?memory+page:memory+2*page-2*a.Length;
                nint to=secondSide==0?memory+4*page:memory+5*page-2*b.Length;
                Protect(memory+page,page,0x04);Protect(memory+4*page,page,0x04);
                Marshal.Copy(a,0,from,a.Length);Marshal.Copy(b,0,to,b.Length);
                Protect(memory+page,page,0x02);Protect(memory+4*page,page,0x02);
                int actual=kernel(from,a.Length,to,b.Length);
                char[] readA=new char[a.Length],readB=new char[b.Length];
                Marshal.Copy(from,readA,0,a.Length);Marshal.Copy(to,readB,0,b.Length);
                if(actual!=Fastenshtein.Levenshtein.Distance(new string(a),new string(b))||
                    !a.AsSpan().SequenceEqual(readA)||!b.AsSpan().SequenceEqual(readB))
                    throw new InvalidOperationException("Guard-page input/result changed.");
                rows.Add(new(length,firstSide,secondSide,actual));
            }
            return rows;
        }
        finally {VirtualFree(memory,0,0x8000);NativeLibrary.Free(module);}
    }

    public static List<AliasRow> Aliases(string path)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        char[] input=Enumerable.Range(0,128).Select(i=>(char)(i*513)).ToArray();
        var pin=GCHandle.Alloc(input,GCHandleType.Pinned);
        try
        {
            var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"distance"));
            var rows=new List<AliasRow>();
            foreach(int offset in new[]{0,1,7,31})
            foreach(int length in new[]{0,1,2,16,65})
            {
                int actual=kernel(pin.AddrOfPinnedObject(),length,pin.AddrOfPinnedObject()+2*offset,length);
                int expected=Fastenshtein.Levenshtein.Distance(new string(input,0,length),new string(input,offset,length));
                if(actual!=expected||input.Where((c,i)=>c!=(char)(i*513)).Any())
                    throw new InvalidOperationException("Overlapping readonly buffers changed.");
                rows.Add(new(offset,length,actual));
            }
            return rows;
        }
        finally {pin.Free();NativeLibrary.Free(module);}
    }

    public static void Invalid(string path,int kind)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        nint inaccessible=VirtualAlloc(0,(nuint)Environment.SystemPageSize,0x3000,0x01);
        if(inaccessible==0) throw new InvalidOperationException("VirtualAlloc failed.");
        try
        {
            var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"distance"));
            var (bad,length)=(kind%4) switch {0=>((nint)0,1),1=>((nint)2,-1),2=>((nint)1,1),_=>((nint)1,0)};
            _=kind<4?kernel(bad,length,inaccessible,1):kernel(inaccessible,1,bad,length);
            throw new InvalidOperationException("Invalid UTF-16 descriptor returned.");
        }
        finally {VirtualFree(inaccessible,0,0x8000);NativeLibrary.Free(module);}
    }

    private static void Protect(nint address,int size,uint flags)
    {
        if(!VirtualProtect(address,(nuint)size,flags,out _)) throw new InvalidOperationException("VirtualProtect failed.");
    }
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint flags,out uint old);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}
