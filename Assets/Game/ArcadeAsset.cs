using Flint.Host;
using UnityEngine;

namespace Game.Arcade
{
    /// <summary>Starts the sample game from a scene.</summary>
    [CreateAssetMenu(menuName = "Flint/Ember Run")]
    public sealed class ArcadeAsset : FlintAppAsset
    {
        public override IFlintApp CreateApp() => new ArcadeApp(new StreamingAssetProvider(), new PlayerPrefsSaveStore());

        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new ArcadeApp(assets, save);
    }
}
