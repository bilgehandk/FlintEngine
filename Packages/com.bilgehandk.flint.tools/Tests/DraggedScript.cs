using System;
using Flint.Core;
using Flint.Host;

namespace Flint.Tools.Tests
{
    // A script in a file of its own, so that Unity knows it as an asset that can be dragged.
    [Serializable]
    public sealed class DraggedScript : FlintBehaviour
    {
        public float speed = 2;
        public FlintPrefabRef drop;
    }
}
