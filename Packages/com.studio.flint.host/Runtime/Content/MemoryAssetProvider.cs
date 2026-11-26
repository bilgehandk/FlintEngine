using System;
using System.Collections.Generic;

namespace Flint.Host
{
    /// <summary>Serves content from memory: for tests, generated content and embedded files.</summary>
    public sealed class MemoryAssetProvider : IAssetProvider
    {
        /// <summary>While true, requests stay unfinished; set it to false to complete them.</summary>
        public bool Hold { get; set; }

        private readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        /// <summary>Adds or replaces a file. The bytes are copied.</summary>
        public MemoryAssetProvider Add(string path, byte[] bytes)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("A file needs a name.", nameof(path));
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            files[path] = (byte[])bytes.Clone();
            return this;
        }

        /// <inheritdoc />
        public AssetRequest Load(string path)
        {
            files.TryGetValue(path, out var bytes);
            return new Request(this, path, bytes);
        }

        private sealed class Request : AssetRequest
        {
            private readonly MemoryAssetProvider provider;
            private readonly string path;
            private readonly byte[] bytes;

            public Request(MemoryAssetProvider provider, string path, byte[] bytes)
            {
                this.provider = provider;
                this.path = path;
                this.bytes = bytes;
            }

            public override bool IsDone => !provider.Hold;
            public override string Error => IsDone && bytes == null ? $"'{path}' does not exist." : null;

            public override byte[] GetBytes() => Succeeded
                ? (byte[])bytes.Clone()
                : throw new InvalidOperationException($"'{path}' has not been loaded.");
        }
    }
}
