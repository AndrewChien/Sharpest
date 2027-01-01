using Code = short;

namespace Packets;

public partial struct Packet<T> where T : unmanaged
{
    public Code Kind;
    public T Value;
}
