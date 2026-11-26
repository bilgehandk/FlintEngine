using System;

namespace Flint.Core
{
    /// <summary>Generational handle of an entity. The default value never refers to a live entity.</summary>
    public readonly struct Entity : IEquatable<Entity>
    {
        /// <summary>Slot index. Negative for placeholders created by a command buffer.</summary>
        public readonly int Index;
        /// <summary>Slot generation. Odd while the entity is alive.</summary>
        public readonly int Generation;

        /// <summary>Creates a handle from its raw parts.</summary>
        public Entity(int index, int generation)
        {
            Index = index;
            Generation = generation;
        }

        /// <summary>The handle that refers to nothing.</summary>
        public static Entity Null => default;

        /// <inheritdoc />
        public bool Equals(Entity other) => Index == other.Index && Generation == other.Generation;
        /// <inheritdoc />
        public override bool Equals(object obj) => obj is Entity other && Equals(other);
        /// <inheritdoc />
        public override int GetHashCode() => unchecked(Index * 397 ^ Generation);
        /// <summary>Value equality.</summary>
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        /// <summary>Value inequality.</summary>
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
        /// <inheritdoc />
        public override string ToString() => $"Entity({Index}:{Generation})";
    }
}
