using Flint.Host;
using UnityEngine;

namespace Game.Jewels3D
{
    /// <summary>Starts the Jewels sample game with its 3D board from a scene.</summary>
    [CreateAssetMenu(menuName = "Flint/Jewels 3D")]
    public sealed class Jewels3DAsset : FlintAppAsset
    {
        /// <inheritdoc />
        public override IFlintApp CreateApp() => CreateApp(new StreamingAssetProvider(), new PlayerPrefsSaveStore());

        /// <inheritdoc />
        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new Jewels3DApp(assets, save);
    }
}
