using Flint.Host;
using UnityEngine;

namespace Game
{
    /// <summary>Starts the playground from a scene.</summary>
    [CreateAssetMenu(menuName = "Flint/Playground")]
    public sealed class PlaygroundAsset : FlintAppAsset
    {
        public override IFlintApp CreateApp() => new PlaygroundApp(new StreamingAssetProvider());

        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new PlaygroundApp(assets);
    }
}
