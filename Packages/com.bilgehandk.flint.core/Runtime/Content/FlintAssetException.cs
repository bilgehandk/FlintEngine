using System;

namespace Flint.Core
{
    /// <summary>Content that cannot be loaded: malformed, too new, or not matching what the code expects.</summary>
    public sealed class FlintAssetException : Exception
    {
        /// <summary>Creates the exception.</summary>
        public FlintAssetException(string message) : base(message) { }

        /// <summary>Creates the exception with its cause.</summary>
        public FlintAssetException(string message, Exception inner) : base(message, inner) { }
    }
}
