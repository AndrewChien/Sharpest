using Packets;

static class Program
{
    static unsafe int RepresentationSize<T>() => sizeof(T);

    static int Main()
    {
        Packet<int> packet = new(3, 4);
        Packet<int> changed = packet.WithKind(4);
        return packet.Kind + packet.Read() == 7 &&
            changed.Kind == 4 && packet.Kind == 3 &&
            RepresentationSize<Packet<int>>() == 8 ? 0 : 1;
    }
}
