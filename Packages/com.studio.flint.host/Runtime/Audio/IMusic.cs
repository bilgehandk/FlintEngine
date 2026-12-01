using Flint.Core;

namespace Flint.Host
{
    /// <summary>An <see cref="IFlintApp"/> that plays music implements this as well.</summary>
    public interface IMusicApp
    {
        /// <summary>
        /// Called once, before <see cref="IFlintApp.Initialize"/>: keep the player to ask for music and look the tracks
        /// up in the catalog.
        /// </summary>
        void BindMusic(MusicPlayer music, SoundCatalog sounds);
    }

    /// <summary>Plays the two music decks of a <see cref="MusicPlayer"/>.</summary>
    public interface IMusicOutput
    {
        /// <summary>Brings a deck to a state; called every frame.</summary>
        void Music(int deck, in MusicDeck state);
    }
}
