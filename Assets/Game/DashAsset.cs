using Flint.Host;
using UnityEngine;

namespace Game.Dash
{
    /// <summary>The asset that starts Lane Dash.</summary>
    [CreateAssetMenu(menuName = "Flint/Lane Dash")]
    public sealed class DashAsset : FlintAppAsset
    {
        /// <inheritdoc />
        public override IFlintApp CreateApp() => new DashGame(new StreamingAssetProvider(), new PlayerPrefsSaveStore());

        /// <inheritdoc />
        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new DashGame(assets, save);
    }
}
