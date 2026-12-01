using System;
using System.Collections.Generic;
using Flint.Core;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// A fixed set of 2D audio sources on one game object, one per voice, and two looping ones once music is played.
    /// No game object is created per sound.
    /// </summary>
    public sealed class UnityAudioOutput : IAudioOutput, IMusicOutput, IDisposable
    {
        private readonly AudioClip[] clips;
        private AudioSource[] sources;
        private readonly GameObject owner;
        private readonly AudioSource[] music = new AudioSource[MusicPlayer.Decks];
        private readonly int[] started = new int[MusicPlayer.Decks];

        /// <summary>
        /// Adds <paramref name="voices"/> audio sources to <paramref name="owner"/>. The clips, which need distinct
        /// names, become the <see cref="Catalog"/> in order.
        /// </summary>
        public UnityAudioOutput(GameObject owner, IReadOnlyList<AudioClip> clips, int voices)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (clips == null) throw new ArgumentNullException(nameof(clips));
            if (voices < 1) throw new ArgumentOutOfRangeException(nameof(voices));

            this.owner = owner;
            this.clips = new AudioClip[clips.Count];
            var names = new string[clips.Count];
            var lengths = new float[clips.Count];
            for (var i = 0; i < clips.Count; i++)
            {
                if (clips[i] == null) throw new ArgumentException($"Sound {i} has no clip.", nameof(clips));
                this.clips[i] = clips[i];
                names[i] = clips[i].name;
                lengths[i] = clips[i].length;
            }

            // Validates the names before anything is added to the game object.
            Catalog = new SoundCatalog(names, lengths);
            sources = new AudioSource[voices];
            for (var i = 0; i < voices; i++) sources[i] = Source(false);
        }

        /// <summary>Names and lengths of the clips.</summary>
        public SoundCatalog Catalog { get; }

        /// <inheritdoc />
        public void Play(int voice, SoundId sound, float volume, float pitch)
        {
            if (sources == null) return;
            if ((uint)voice >= (uint)sources.Length) throw new ArgumentOutOfRangeException(nameof(voice));
            var index = sound.Value - 1;
            // The source is gone when its game object is being destroyed.
            if ((uint)index >= (uint)clips.Length || sources[voice] == null) return;
            var source = sources[voice];
            source.clip = clips[index];
            source.volume = volume;
            source.pitch = pitch;
            source.Play();
        }

        /// <inheritdoc />
        public void Music(int deck, in MusicDeck state)
        {
            if (sources == null) return;
            if ((uint)deck >= (uint)music.Length) throw new ArgumentOutOfRangeException(nameof(deck));
            var index = state.Track.Value - 1;
            var source = music[deck];
            if ((uint)index >= (uint)clips.Length)
            {
                if (source == null || source.clip == null) return;
                source.Stop();
                source.clip = null;
                started[deck] = 0;
                return;
            }

            if (source == null)
            {
                // The game object may be on its way out.
                if (owner == null) return;
                source = music[deck] = Source(true);
            }

            source.volume = state.Volume;
            if (started[deck] == state.Start) return;
            started[deck] = state.Start;
            source.clip = clips[index];
            source.Play();
        }

        private AudioSource Source(bool loop)
        {
            var source = owner.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0;
            return source;
        }

        /// <summary>Removes the audio sources.</summary>
        public void Dispose()
        {
            if (sources == null) return;
            foreach (var source in sources) Remove(source);
            foreach (var source in music) Remove(source);
            sources = null;
        }

        private static void Remove(AudioSource source)
        {
            if (source == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(source);
            else UnityEngine.Object.DestroyImmediate(source);
        }
    }
}
