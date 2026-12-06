using System;
using UnityEngine;
using UnityEngine.Networking;

namespace Flint.Host
{
    /// <summary>
    /// Loads files from <c>StreamingAssets</c> with <c>UnityWebRequest</c>, which works on every platform,
    /// including inside an Android package and on the Web.
    /// </summary>
    public sealed class StreamingAssetProvider : IAssetProvider
    {
        private readonly string folder;

        /// <summary>Serves the folder <paramref name="folder"/> below StreamingAssets.</summary>
        public StreamingAssetProvider(string folder = "Flint") => this.folder = CheckPath(folder);

        /// <inheritdoc />
        public AssetRequest Load(string path)
        {
            var segments = (folder + "/" + CheckPath(path)).Split('/');
            for (var i = 0; i < segments.Length; i++) segments[i] = Uri.EscapeDataString(segments[i]);

            // Android and the Web already report a URL; elsewhere it is a plain file system path.
            var root = Application.streamingAssetsPath;
            if (!root.Contains("://")) root = new Uri(root).AbsoluteUri;
            return new Request(path, root.TrimEnd('/') + "/" + string.Join("/", segments));
        }

        // Only plain relative paths: content names may come from data files, which must not reach other places.
        internal static string CheckPath(string path)
        {
            var valid = !string.IsNullOrEmpty(path) && path.IndexOf('\\') < 0 && path.IndexOf(':') < 0;
            if (valid)
                foreach (var segment in path.Split('/'))
                    valid &= segment.Length > 0 && segment != "." && segment != "..";
            return valid ? path : throw new ArgumentException($"'{path}' is not a relative content path.", nameof(path));
        }

        private sealed class Request : AssetRequest
        {
            private readonly string path;
            private readonly UnityWebRequest request;
            private bool disposed;

            public Request(string path, string url)
            {
                this.path = path;
                request = UnityWebRequest.Get(url);
                request.SendWebRequest();
            }

            public override bool IsDone => Live.isDone;

            public override string Error =>
                IsDone && Live.result != UnityWebRequest.Result.Success ? $"'{path}': {Live.error}" : null;

            public override byte[] GetBytes() => Succeeded
                ? Live.downloadHandler.data
                : throw new InvalidOperationException($"'{path}' has not been loaded.");

            public override void Dispose()
            {
                if (disposed) return;
                disposed = true;
                request.Dispose();
            }

            private UnityWebRequest Live => disposed ? throw new ObjectDisposedException(nameof(AssetRequest)) : request;
        }
    }
}
