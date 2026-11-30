using Flint.Core;

namespace Flint.Host
{
    /// <summary>Plays sounds on numbered voices.</summary>
    public interface IAudioOutput
    {
        /// <summary>Starts a sound on a voice, replacing what that voice was playing.</summary>
        void Play(int voice, SoundId sound, float volume, float pitch);
    }
}
