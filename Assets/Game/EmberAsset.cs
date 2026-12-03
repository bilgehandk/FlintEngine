using Flint.Host;
using UnityEngine;

namespace Game.Ember
{
    /// <summary>The asset that starts Ember Run written with behaviours.</summary>
    [CreateAssetMenu(menuName = "Flint/Ember Run (behaviours)")]
    public sealed class EmberAsset : FlintAppAsset
    {
        // snippet:rewind-asset
        public override IFlintApp CreateApp() => new EmberGame(new StreamingAssetProvider(), new PlayerPrefsSaveStore());

        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new EmberGame(assets, save);
        // endsnippet
    }
}
