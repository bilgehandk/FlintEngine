using System;
using System.IO;
using Flint.Host;

namespace Flint.Studio
{
    /// <summary>Compiled content read straight from a folder of the disk, where the application plays a scene from.</summary>
    internal sealed class FileAssetProvider : IAssetProvider
    {
        private readonly string folder;

        public FileAssetProvider(string folder) => this.folder = folder;

        public AssetRequest Load(string path)
        {
            // Names may come from data files, which must not reach other places.
            if (string.IsNullOrEmpty(path) || Path.IsPathRooted(path) || Array.IndexOf(path.Split('/', '\\'), "..") >= 0)
                throw new ArgumentException($"'{path}' is not a relative content path.", nameof(path));
            try
            {
                return new Request(File.ReadAllBytes(Path.Combine(folder, path)), null);
            }
            catch (IOException exception)
            {
                return new Request(null, $"'{path}': {exception.Message}");
            }
        }

        private sealed class Request : AssetRequest
        {
            private readonly byte[] bytes;

            public Request(byte[] bytes, string error)
            {
                this.bytes = bytes;
                Error = error;
            }

            public override bool IsDone => true;
            public override string Error { get; }
            public override byte[] GetBytes() => bytes ?? throw new InvalidOperationException(Error);
        }
    }
}
