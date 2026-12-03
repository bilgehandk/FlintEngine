using Flint.Host;
using UnityEngine;

namespace Game.Duel
{
    /// <summary>The asset that starts the card duel.</summary>
    [CreateAssetMenu(menuName = "Flint/Card Duel")]
    public sealed class DuelAsset : FlintAppAsset
    {
        /// <inheritdoc />
        public override IFlintApp CreateApp() => new DuelGame(new StreamingAssetProvider(), new PlayerPrefsSaveStore());

        /// <inheritdoc />
        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new DuelGame(assets, save);
    }
}
