using System;

namespace Flint.Core
{
    /// <summary>A wish to hear a sound.</summary>
    public struct SoundRequest
    {
        /// <summary>Which sound.</summary>
        public SoundId Sound;
        /// <summary>Loudness in (0, 1].</summary>
        public float Volume;
        /// <summary>Speed and pitch factor, positive.</summary>
        public float Pitch;
        /// <summary>Higher values win when there are not enough voices.</summary>
        public int Priority;
    }

    /// <summary>
    /// The sounds asked for during one frame. The simulation only records them; the host plays and clears the queue
    /// after rendering. Asking twice for the same sound in a frame plays it once.
    /// </summary>
    public sealed class AudioQueue
    {
        private readonly SoundRequest[] requests;

        /// <summary>Creates a queue for <paramref name="capacity"/> different sounds per frame.</summary>
        public AudioQueue(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            requests = new SoundRequest[capacity];
        }

        /// <summary>Requests waiting to be played.</summary>
        public int Count { get; private set; }
        /// <summary>Requests that found no room since the queue was created.</summary>
        public int Dropped { get; private set; }

        /// <summary>One request.</summary>
        public SoundRequest this[int index] =>
            (uint)index < (uint)Count ? requests[index] : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>
        /// Records a request. Unknown sounds and volumes that are not above zero are ignored; the volume is capped at 1
        /// and an invalid pitch counts as 1. A repeated sound keeps the louder volume with its pitch and the higher
        /// priority. A full queue replaces its least important request only with a more important one.
        /// </summary>
        public void Play(SoundId sound, float volume = 1, float pitch = 1, int priority = 0)
        {
            if (sound.Value <= 0 || !(volume > 0)) return;
            var request = new SoundRequest
            {
                Sound = sound,
                Volume = Math.Min(volume, 1),
                Pitch = pitch > 0 && !float.IsInfinity(pitch) ? pitch : 1,
                Priority = priority,
            };

            var least = 0;
            for (var i = 0; i < Count; i++)
            {
                ref var queued = ref requests[i];
                if (queued.Sound.Value == sound.Value)
                {
                    if (request.Volume > queued.Volume)
                    {
                        queued.Volume = request.Volume;
                        queued.Pitch = request.Pitch;
                    }

                    queued.Priority = Math.Max(queued.Priority, priority);
                    return;
                }

                if (queued.Priority < requests[least].Priority) least = i;
            }

            if (Count < requests.Length)
            {
                requests[Count++] = request;
                return;
            }

            Dropped++;
            if (priority > requests[least].Priority) requests[least] = request;
        }

        /// <summary>Forgets the waiting requests.</summary>
        public void Clear() => Count = 0;
    }
}
