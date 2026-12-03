using Flint.Host;
using UnityEngine;

namespace Game.Pisti
{
    /// <summary>Starts the Pisti sample game from a scene.</summary>
    [CreateAssetMenu(menuName = "Flint/Pisti")]
    public sealed class PistiAsset : FlintAppAsset
    {
        public override IFlintApp CreateApp() => new PistiApp(new StreamingAssetProvider(), new PlayerPrefsSaveStore());

        public override IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => new PistiApp(assets, save);
    }
}
