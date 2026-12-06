namespace Flint.Core
{
    /// <summary>Identifies a component type registered in one world.</summary>
    public readonly struct ComponentId<T> where T : unmanaged
    {
        /// <summary>Registration index inside the world.</summary>
        public readonly int Value;

        internal ComponentId(int value) => Value = value;
    }
}
