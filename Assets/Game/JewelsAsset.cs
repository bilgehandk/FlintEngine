using Flint.Host;
using Game.Jewels;
using UnityEngine;

namespace Game
{
    /// <summary>Starts the Jewels sample game, a match three, from a scene.</summary>
    [CreateAssetMenu(menuName = "Flint/Jewels")]
    public sealed class JewelsAsset : FlintAppAsset
    {
        /// <inheritdoc />
        public override IFlintApp CreateApp() => CreateApp(new StreamingAssetProvider(), new PlayerPrefsSaveStore());

        /// <inheritdoc />
        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new JewelsApp(assets, save);
    }
}
