namespace Packets
{
    public partial struct Packet<T>
    {
        public Packet(short kind, T value)
        {
            Kind = kind;
            Value = value;
        }

        public T Read() => Value;
    }
}
