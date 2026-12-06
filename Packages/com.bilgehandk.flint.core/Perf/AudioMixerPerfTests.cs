using System;
using System.Text;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class AudioMixerPerfTests
    {
        // A frame of the fullest mixer: 32 buses, ducked by one another, and the gain and filter of 256 voices.
        [Test, Performance, Category("Performance")]
        public void Mixer_FrameOf256Voices()
        {
            var json = new StringBuilder("{ \"format\": \"flint.mixer\", \"version\": 1, \"buses\": [ { \"name\": \"b0\", \"lowPass\": 900 }");
            for (var i = 1; i < MixerAsset.MaxBuses - 1; i++)
                json.Append($", {{ \"name\": \"b{i}\", \"duck\": {{ \"by\": \"b{i - 1}\", \"volume\": 0.5, \"attack\": 0.1, \"release\": 0.1 }} }}");
            json.Append(" ] }");
            var mixer = new AudioMixer();
            mixer.Configure(MixerAsset.Load(MixerJson.Compile(json.ToString())), SoundCatalog.Empty);
            var buses = new BusId[256];
            for (var i = 0; i < buses.Length; i++) buses[i] = mixer.Find("b" + i % (MixerAsset.MaxBuses - 1));
            var frame = 0;
            var heard = 0f;

            Action step = () =>
            {
                mixer.Update(0.016f, (++frame & 16) == 0 ? 0x55555555u : 0xaaaaaaaau);
                for (var i = 0; i < buses.Length; i++) heard += mixer.Gain(buses[i]) + mixer.LowPass(buses[i]);
            };

            PerfGate.Measure("audio.mixer.frame", 0.1, step, samples: 100);
            Assert.Greater(heard, 0);
        }
    }
}
