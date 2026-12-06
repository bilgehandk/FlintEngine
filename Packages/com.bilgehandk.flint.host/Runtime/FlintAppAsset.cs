using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// An asset that creates the application, so a scene can start a game without a second MonoBehaviour.
    /// Assign it to <see cref="FlintHost.AppAsset"/>.
    /// </summary>
    public abstract class FlintAppAsset : ScriptableObject
    {
        /// <summary>Creates a new application. If it is disposable, the host disposes it.</summary>
        public abstract IFlintApp CreateApp();

        /// <summary>
        /// Creates an application that reads its content from <paramref name="assets"/> and saves into
        /// <paramref name="save"/>. Override it to let <see cref="FlintHost"/> keep a history in the editor and the
        /// Play Inspector go back in it; null, the default, means the app cannot be made that way.
        /// </summary>
        public virtual IFlintApp CreateApp(IAssetProvider assets, ISaveStore save) => null;
    }
}
