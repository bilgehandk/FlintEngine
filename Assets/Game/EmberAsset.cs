using Flint.Host;
using UnityEngine;

namespace Game.Ember
{
    [CreateAssetMenu(menuName = "Flint/Ember Run (behaviours)")]
    public sealed class EmberAsset : FlintAppAsset
    {
        public override IFlintApp CreateApp() => new EmberGame(new StreamingAssetProvider(), new PlayerPrefsSaveStore());
    }
}
