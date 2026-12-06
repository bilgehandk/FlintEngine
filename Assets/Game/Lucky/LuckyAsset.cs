using Flint.Host;
using UnityEngine;

namespace Game.Lucky
{
    /// <summary>Starts the Lucky Hands sample game from a scene.</summary>
    [CreateAssetMenu(menuName = "Flint/Lucky Hands")]
    public sealed class LuckyAsset : FlintAppAsset
    {
        public override IFlintApp CreateApp() => new LuckyApp(new StreamingAssetProvider(), new PlayerPrefsSaveStore());

        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new LuckyApp(assets, save);
    }
}
