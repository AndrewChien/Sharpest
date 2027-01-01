namespace Packets
{
    public readonly partial record struct Packet<T>
    {
        public T Read() => Value;
        public Packet<T> WithKind(short kind) => this with { Kind = kind };
    }
}
