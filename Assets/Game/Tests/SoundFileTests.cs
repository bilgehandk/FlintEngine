using System;
using System.IO;
using NUnit.Framework;

namespace Game.Tests
{
    /// <summary>What can be checked about the sounds without hearing them.</summary>
    public sealed class SoundFileTests
    {
        private static readonly string[] Files =
            { "Assets/Game/Audio/burst.wav", "Assets/Game/Audio/pickup.wav", "Assets/Game/Audio/theme.wav" };

        // The samples of a mono 16 bit PCM file, from -1 to 1.
        private static float[] Samples(string path)
        {
            var bytes = File.ReadAllBytes(path);
            for (var at = 12; at + 8 <= bytes.Length; at += 8 + BitConverter.ToInt32(bytes, at + 4))
            {
                if (bytes[at] != 'd' || bytes[at + 1] != 'a' || bytes[at + 2] != 't' || bytes[at + 3] != 'a') continue;
                var samples = new float[BitConverter.ToInt32(bytes, at + 4) / 2];
                for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, at + 8 + 2 * i) / 32768f;
                return samples;
            }

            throw new InvalidDataException($"{path} has no data chunk.");
        }

        // A sound that starts or ends away from silence clicks.
        [TestCaseSource(nameof(Files))]
        public void Sound_StartsAndEndsInSilence(string path)
        {
            var samples = Samples(path);
            Assert.Less(Math.Abs(samples[0]), 0.02f, "first sample");
            Assert.Less(Math.Abs(samples[samples.Length - 1]), 0.02f, "last sample");
        }

        [TestCaseSource(nameof(Files))]
        public void Sound_IsAudibleAndDoesNotClip(string path)
        {
            var peak = 0f;
            foreach (var sample in Samples(path)) peak = Math.Max(peak, Math.Abs(sample));
            Assert.Greater(peak, 0.1f);
            Assert.Less(peak, 0.99f);
        }
    }
}
