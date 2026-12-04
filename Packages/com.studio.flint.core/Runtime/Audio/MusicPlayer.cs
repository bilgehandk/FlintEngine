using System;

namespace Flint.Core
{
    /// <summary>What one of the two music voices should be doing.</summary>
    public readonly struct MusicDeck
    {
        /// <summary>The looping track, or "no sound" when the deck is silent.</summary>
        public readonly SoundId Track;
        /// <summary>Loudness from 0 to 1, with every fade and volume applied.</summary>
        public readonly float Volume;
        /// <summary>Changes whenever the track has to start from its beginning.</summary>
        public readonly int Start;

        /// <summary>The same deck, louder or quieter by a factor from 0 to 1.</summary>
        public MusicDeck Scaled(float gain) => new MusicDeck(Track, Volume * Math.Max(0, Math.Min(gain, 1)), Start);

        internal MusicDeck(SoundId track, float volume, int start)
        {
            Track = track;
            Volume = volume;
            Start = start;
        }
    }

    /// <summary>
    /// Which music plays and how loud: one current track, faded in and out and crossfaded on two decks. The simulation
    /// or the render code asks; the host plays what the decks say. Nothing is allocated after construction.
    /// </summary>
    public sealed class MusicPlayer
    {
        /// <summary>Number of music voices.</summary>
        public const int Decks = 2;

        private struct State
        {
            public SoundId Track;
            // The fade from 0 to 1 and where it is heading, per second.
            public float Gain;
            public float Target;
            public float Speed;
            public float Volume;
            public int Start;
        }

        private readonly State[] decks = new State[Decks];
        private float volume = 1;
        private int starts;
        private int current = -1;

        /// <summary>The track that was asked for last and not stopped, or "no sound".</summary>
        public SoundId Current => current < 0 ? default : decks[current].Track;

        /// <summary>Loudness of all music from 0 to 1; muted music keeps playing.</summary>
        public float Volume
        {
            get => volume;
            set
            {
                if (!float.IsNaN(value)) volume = Math.Max(0, Math.Min(value, 1));
            }
        }

        /// <summary>
        /// Makes a track current, fading it in over <paramref name="fadeSeconds"/> while the previous one fades out. The
        /// current track only takes the new volume; one that is still fading out comes back without starting over.
        /// </summary>
        public void Play(SoundId track, float fadeSeconds = 0.5f, float volume = 1)
        {
            if (track.Value <= 0) return;
            var found = Find(track);
            if (found < 0)
            {
                // A free deck, else the quieter one; never the one that is current.
                found = current == 0 ? 1 : 0;
                if (current < 0 && decks[0].Track.Value > 0
                    && (decks[1].Track.Value <= 0 || decks[1].Gain < decks[0].Gain)) found = 1;
                decks[found] = new State { Track = track, Start = ++starts };
            }

            // The new track is current first: a deck that has faded out is released only when it is not.
            var previous = current;
            current = found;
            if (previous >= 0 && previous != found) FadeTo(previous, 0, fadeSeconds);
            decks[found].Volume = float.IsNaN(volume) ? 1 : Math.Max(0, Math.Min(volume, 1));
            FadeTo(found, 1, fadeSeconds);
        }

        /// <summary>Fades the music out.</summary>
        public void Stop(float fadeSeconds = 0.5f)
        {
            if (current < 0) return;
            var leaving = current;
            current = -1;
            FadeTo(leaving, 0, fadeSeconds);
        }

        /// <summary>Moves the fades on by a frame of real time.</summary>
        public void Update(float deltaTime)
        {
            if (!(deltaTime > 0)) return;
            for (var i = 0; i < Decks; i++)
            {
                ref var deck = ref decks[i];
                if (deck.Track.Value <= 0 || deck.Gain == deck.Target) continue;
                var step = deck.Speed * deltaTime;
                deck.Gain = deck.Target > deck.Gain ? Math.Min(deck.Gain + step, deck.Target) : Math.Max(deck.Gain - step, deck.Target);
                Release(i);
            }
        }

        /// <summary>What a deck should be doing now.</summary>
        public MusicDeck Deck(int index)
        {
            if ((uint)index >= Decks) throw new ArgumentOutOfRangeException(nameof(index));
            var deck = decks[index];
            return new MusicDeck(deck.Track, deck.Gain * deck.Volume * volume, deck.Start);
        }

        private int Find(SoundId track)
        {
            for (var i = 0; i < Decks; i++)
                if (decks[i].Track.Value == track.Value) return i;
            return -1;
        }

        private void FadeTo(int index, float target, float seconds)
        {
            ref var deck = ref decks[index];
            deck.Target = target;
            // Written so that NaN and negative durations count as none.
            if (seconds > 0) deck.Speed = 1 / seconds;
            else deck.Gain = target;
            Release(index);
        }

        // A deck that has faded out holds nothing.
        private void Release(int index)
        {
            if (index != current && decks[index].Target == 0 && decks[index].Gain <= 0) decks[index] = default;
        }
    }
}
