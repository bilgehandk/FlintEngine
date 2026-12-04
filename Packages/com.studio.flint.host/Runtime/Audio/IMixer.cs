using Flint.Core;

namespace Flint.Host
{
    /// <summary>
    /// An <see cref="IFlintApp"/> that mixes its sound implements this as well: it says which mixer file is in force and
    /// may change buses while it runs.
    /// </summary>
    public interface IMixerApp
    {
        /// <summary>Called once, before <see cref="IFlintApp.Initialize"/>: keep the mixer to turn buses up, down or muffled.</summary>
        void BindMixer(AudioMixer mixer);

        /// <summary>
        /// The buses to use, or null for only the master. Read every frame; a different object replaces the buses and
        /// whatever was changed on them.
        /// </summary>
        MixerAsset Mixing { get; }
    }

    /// <summary>
    /// An output whose voices can change while they play. An output that is only an <see cref="IAudioOutput"/> gets the
    /// mixer's volume when a sound starts and has no filters.
    /// </summary>
    public interface IMixedAudioOutput : IAudioOutput
    {
        /// <summary>
        /// Sets a voice's volume and low pass cut-off in hertz, 0 for none; called every frame for busy voices, and
        /// before <see cref="IAudioOutput.Play"/> starts a sound on the voice.
        /// </summary>
        void Mix(int voice, float volume, float lowPass);

        /// <summary>
        /// Sets the low pass cut-off of a music deck, 0 for none; called every frame, after
        /// <see cref="IMusicOutput.Music"/> brought the deck, volume included, to its state.
        /// </summary>
        void MixMusic(int deck, float lowPass);
    }
}
