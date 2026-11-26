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
    }
}
