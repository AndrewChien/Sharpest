using System;

enum MessageKind : ushort { Data = 1, Control = 2 }

struct Header
{
    public MessageKind Kind;
    public ushort Flags;
    public int Length;
}

struct Tagged<T> where T : unmanaged
{
    public byte Tag;
    public T Value;
}

static class Program
{
    static unsafe int RepresentationSize<T>() => sizeof(T);

    static int Main()
    {
        const byte KindBytes = sizeof(MessageKind);
        int headerBytes = RepresentationSize<Header>();
        int taggedBytes = RepresentationSize<Tagged<Header>>();
        byte[] output = new byte[headerBytes * 3];
        Span<byte> scratch = stackalloc byte[RepresentationSize<Header>()];

        return KindBytes == 2 && headerBytes == 8 && taggedBytes == 12 &&
            output.Length == 24 && scratch.Length == 8 &&
            RepresentationSize<byte[]>() == 16 ? 0 : 1;
    }
}
