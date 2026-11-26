namespace Flint.Core.Tests
{
    internal struct Health { public int Value; }
    internal struct Tag { public byte Value; }
    internal struct Wide { public long A; public long B; public long C; }
    internal struct Padded { public byte A; public int B; }
    internal struct Nested { public Health Health; public Entity Owner; }
    internal struct NestedPadded { public Padded Inner; }
    internal unsafe struct FixedBuffer { public fixed byte Bytes[12]; public int Length; }
}
