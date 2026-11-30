using Flint.Core;

namespace Flint.Host
{
    /// <summary>An <see cref="IFlintApp"/> that plays sounds implements this as well.</summary>
    public interface IAudioApp
    {
        /// <summary>
        /// Called once, before <see cref="IFlintApp.Initialize"/>: keep the queue to ask for sounds and look their
        /// handles up in the catalog.
        /// </summary>
        void BindAudio(AudioQueue audio, SoundCatalog sounds);
    }
}
