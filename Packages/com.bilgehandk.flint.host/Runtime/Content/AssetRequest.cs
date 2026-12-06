using System;

namespace Flint.Host
{
    /// <summary>
    /// One load in progress. Poll <see cref="IsDone"/> once per frame; nothing blocks and no thread is needed,
    /// so it works on the Web.
    /// </summary>
    public abstract class AssetRequest : IDisposable
    {
        /// <summary>Whether the load finished, successfully or not.</summary>
        public abstract bool IsDone { get; }
        /// <summary>Why it failed; null while loading and after success.</summary>
        public abstract string Error { get; }
        /// <summary>Whether it finished without an error.</summary>
        public bool Succeeded => IsDone && Error == null;

        /// <summary>The loaded bytes. Throws unless <see cref="Succeeded"/>.</summary>
        public abstract byte[] GetBytes();

        /// <inheritdoc />
        public virtual void Dispose() { }
    }

    /// <summary>Where content comes from.</summary>
    public interface IAssetProvider
    {
        /// <summary>Starts loading a file given relative to the provider's root, with forward slashes.</summary>
        AssetRequest Load(string path);
    }
}
