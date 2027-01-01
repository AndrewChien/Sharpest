using Code = short;

namespace Packets;

public partial record struct Packet<T>(Code Kind, T Value) where T : unmanaged;
