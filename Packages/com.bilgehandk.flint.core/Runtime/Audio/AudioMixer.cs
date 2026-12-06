using System;

namespace Flint.Core
{
    /// <summary>Handle of a bus of an <see cref="AudioMixer"/>. The default value is the master.</summary>
    public readonly struct BusId
    {
        /// <summary>Position among the buses; the master is 0.</summary>
        public readonly int Index;

        internal BusId(int index) => Index = index;
    }

    /// <summary>
    /// How loud and how muffled what plays on each bus is. Every bus plays through the master. A bus may be turned down
    /// while another one plays (ducking). The game changes volumes and cut-offs while it runs; nothing is allocated
    /// after <see cref="Configure"/>.
    /// </summary>
    public sealed class AudioMixer
    {
        /// <summary>The name of the bus everything plays through.</summary>
        public const string Master = "master";
        /// <summary>Music plays through the bus of this name, if there is one.</summary>
        public const string Music = "music";

        private struct Bus
        {
            public BusSettings Settings;
            // 1, or on the way to or from the duck volume.
            public float Duck;
        }

        private Bus[] buses;
        // The bus of every sound of the catalog.
        private byte[] soundBuses = Array.Empty<byte>();

        /// <summary>A mixer with only the master, as loud as it gets.</summary>
        public AudioMixer() => Configure(null, SoundCatalog.Empty);

        /// <summary>Number of buses, the master included.</summary>
        public int BusCount => buses.Length;
        /// <summary>The bus music plays through.</summary>
        public BusId MusicBus { get; private set; }

        /// <summary>Whether any bus has a low pass filter now.</summary>
        public bool HasFilters
        {
            get
            {
                foreach (var bus in buses)
                    if (bus.Settings.LowPass > 0) return true;
                return false;
            }
        }

        /// <summary>
        /// Takes over the buses of a file, or only the master without one. <paramref name="sounds"/> are the sounds the
        /// game can play; names the file lists beyond them are left out. Handles found before are no longer valid.
        /// </summary>
        public void Configure(MixerAsset asset, SoundCatalog sounds)
        {
            if (sounds == null) throw new ArgumentNullException(nameof(sounds));
            var settings = asset?.Buses ?? new[] { BusSettings.Named(Master) };
            buses = new Bus[settings.Length];
            MusicBus = default;
            for (var i = 0; i < settings.Length; i++)
            {
                buses[i] = new Bus { Settings = settings[i], Duck = 1 };
                if (settings[i].Name == Music) MusicBus = new BusId(i);
            }

            soundBuses = new byte[sounds.Count];
            if (asset == null) return;
            foreach (var sound in asset.Sounds)
                if (sounds.TryFind(sound.Key, out var id)) soundBuses[id.Value - 1] = (byte)sound.Value;
        }

        /// <summary>Looks a bus up by name.</summary>
        public bool TryFind(string name, out BusId bus)
        {
            for (var i = 0; i < buses.Length; i++)
            {
                if (!string.Equals(buses[i].Settings.Name, name, StringComparison.Ordinal)) continue;
                bus = new BusId(i);
                return true;
            }

            bus = default;
            return false;
        }

        /// <summary>Looks a bus up by name and throws when it is missing.</summary>
        public BusId Find(string name) =>
            TryFind(name, out var bus) ? bus : throw new ArgumentException($"There is no bus called '{name}'.", nameof(name));

        /// <summary>The name of a bus.</summary>
        public string NameOf(BusId bus) => buses[bus.Index].Settings.Name;

        /// <summary>The bus a sound plays through; the master for one that was not assigned.</summary>
        public BusId BusOf(SoundId sound) =>
            (uint)(sound.Value - 1) < (uint)soundBuses.Length ? new BusId(soundBuses[sound.Value - 1]) : default;

        /// <summary>The volume of the bus by itself, from 0 to 1.</summary>
        public float Volume(BusId bus) => buses[bus.Index].Settings.Volume;

        /// <summary>Sets a bus's volume, held between 0 and 1. A value that is not a number changes nothing.</summary>
        public void SetVolume(BusId bus, float volume)
        {
            if (!float.IsNaN(volume)) buses[bus.Index].Settings.Volume = Math.Max(0, Math.Min(volume, 1));
        }

        /// <summary>Whether the bus is muted.</summary>
        public bool IsMuted(BusId bus) => buses[bus.Index].Settings.Muted;

        /// <summary>Mutes a bus or lets it be heard again; muted sounds keep playing.</summary>
        public void SetMuted(BusId bus, bool muted) => buses[bus.Index].Settings.Muted = muted;

        /// <summary>Muffles a bus: frequencies above <paramref name="cutoff"/> hertz are taken away; 0 or less removes the filter.</summary>
        public void SetLowPass(BusId bus, float cutoff) =>
            buses[bus.Index].Settings.LowPass = cutoff > 0 ? Math.Max(MixerAsset.MinCutoff, Math.Min(cutoff, MixerAsset.MaxCutoff)) : 0;

        /// <summary>The factor on the volume of what plays on the bus now, with mutes, ducking and the master applied.</summary>
        public float Gain(BusId bus)
        {
            var gain = Own(bus.Index);
            return bus.Index == 0 ? gain : gain * Own(0);
        }

        /// <summary>The cut-off in hertz for what plays on the bus, the lower of its own and the master's; 0 without a filter.</summary>
        public float LowPass(BusId bus)
        {
            var own = buses[bus.Index].Settings.LowPass;
            var master = buses[0].Settings.LowPass;
            if (own <= 0) return master;
            return master <= 0 ? own : Math.Min(own, master);
        }

        /// <summary>
        /// Moves ducking on by a frame of real time. Bit n of <paramref name="playing"/> says that something plays on the
        /// bus with <see cref="BusId.Index"/> n.
        /// </summary>
        public void Update(float deltaTime, uint playing)
        {
            if (!(deltaTime > 0)) return;
            for (var i = 0; i < buses.Length; i++)
            {
                ref var bus = ref buses[i];
                var by = bus.Settings.DuckBy;
                if (by < 0) continue;
                var down = (playing & 1u << by) != 0;
                var target = down ? bus.Settings.DuckVolume : 1;
                var time = down ? bus.Settings.Attack : bus.Settings.Release;
                if (time <= 0)
                {
                    bus.Duck = target;
                    continue;
                }

                var step = (1 - bus.Settings.DuckVolume) * deltaTime / time;
                bus.Duck = target > bus.Duck ? Math.Min(bus.Duck + step, target) : Math.Max(bus.Duck - step, target);
            }
        }

        private float Own(int index) => buses[index].Settings.Muted ? 0 : buses[index].Settings.Volume * buses[index].Duck;
    }
}
