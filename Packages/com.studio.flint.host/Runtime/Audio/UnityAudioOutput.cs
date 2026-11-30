using System;
using System.Collections.Generic;
using Flint.Core;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// A fixed set of 2D audio sources on one game object, one per voice. No game object is created per sound.
    /// </summary>
    public sealed class UnityAudioOutput : IAudioOutput, IDisposable
    {
        private readonly AudioClip[] clips;
        private AudioSource[] sources;

        /// <summary>
        /// Adds <paramref name="voices"/> audio sources to <paramref name="owner"/>. The clips, which need distinct
        /// names, become the <see cref="Catalog"/> in order.
        /// </summary>
        public UnityAudioOutput(GameObject owner, IReadOnlyList<AudioClip> clips, int voices)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (clips == null) throw new ArgumentNullException(nameof(clips));
            if (voices < 1) throw new ArgumentOutOfRangeException(nameof(voices));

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
            for (var i = 0; i < voices; i++)
            {
                var source = owner.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0;
                sources[i] = source;
            }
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

        /// <summary>Removes the audio sources.</summary>
        public void Dispose()
        {
            if (sources == null) return;
            foreach (var source in sources)
            {
                if (source == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(source);
                else UnityEngine.Object.DestroyImmediate(source);
            }

            sources = null;
        }
    }
}
