using System;
using System.IO;

namespace Flint.Host
{
    /// <summary>
    /// Reads files from a folder at once, for tools, headless runs and going back in time in the editor. It cannot read
    /// inside an Android package or on the Web; a game uses <see cref="StreamingAssetProvider"/>.
    /// </summary>
    public sealed class FileAssetProvider : IAssetProvider
    {
        private readonly string folder;

        /// <summary>Serves the files below <paramref name="folder"/>.</summary>
        public FileAssetProvider(string folder) =>
            this.folder = string.IsNullOrEmpty(folder) ? throw new ArgumentException("A folder is needed.", nameof(folder)) : folder;

        /// <inheritdoc />
        public AssetRequest Load(string path)
        {
            var file = Path.Combine(folder, StreamingAssetProvider.CheckPath(path));
            try
            {
                return new Request(path, File.ReadAllBytes(file), null);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return new Request(path, null, $"'{path}': {error.Message}");
            }
        }

        private sealed class Request : AssetRequest
        {
            private readonly string path;
            private readonly byte[] bytes;
            private readonly string error;

            public Request(string path, byte[] bytes, string error)
            {
                this.path = path;
                this.bytes = bytes;
                this.error = error;
            }

            public override bool IsDone => true;
            public override string Error => error;

            public override byte[] GetBytes() => Succeeded
                ? bytes
                : throw new InvalidOperationException($"'{path}' has not been loaded.");
        }
    }
}
