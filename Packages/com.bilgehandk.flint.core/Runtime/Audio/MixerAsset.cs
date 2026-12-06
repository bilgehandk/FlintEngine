using System;
using System.Collections.Generic;

namespace Flint.Core
{
    // A bus as a mixer file describes it.
    internal struct BusSettings
    {
        public string Name;
        public float Volume;
        public bool Muted;
        public float LowPass;
        // The index of the bus that turns this one down while it plays, or -1.
        public int DuckBy;
        public float DuckVolume;
        public float Attack;
        public float Release;

        public static BusSettings Named(string name) => new BusSettings { Name = name, Volume = 1, DuckBy = -1, DuckVolume = 1 };
    }

    /// <summary>The buses of a compiled <c>mixer.json</c> and which sounds go through which; see <see cref="AudioMixer"/>.</summary>
    public sealed class MixerAsset
    {
        /// <summary>How many buses, the master included, a mixer may have.</summary>
        public const int MaxBuses = 32;
        /// <summary>The lowest low pass cut-off in hertz; 0 means no filter.</summary>
        public const float MinCutoff = 10;
        /// <summary>The highest low pass cut-off in hertz.</summary>
        public const float MaxCutoff = 22000;

        internal readonly BusSettings[] Buses;
        internal readonly KeyValuePair<string, int>[] Sounds;

        // The first bus is the master. Everything is checked here, for text and binary files alike.
        internal MixerAsset(BusSettings[] buses, KeyValuePair<string, int>[] sounds)
        {
            if (buses.Length < 1 || buses.Length > MaxBuses || buses[0].Name != AudioMixer.Master)
                throw new FlintAssetException($"A mixer has a master and at most {MaxBuses - 1} other buses.");
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < buses.Length; i++)
            {
                var bus = buses[i];
                if (string.IsNullOrEmpty(bus.Name) || !names.Add(bus.Name))
                    throw new FlintAssetException($"Bus {i} has no name or a name that is taken.");
                if (!Unit(bus.Volume)) throw Bad(bus, "a volume from 0 to 1");
                if (!(bus.LowPass == 0 || bus.LowPass >= MinCutoff && bus.LowPass <= MaxCutoff))
                    throw Bad(bus, $"a low pass cut-off of 0 or from {MinCutoff} to {MaxCutoff}");
                if (bus.DuckBy == -1) continue;
                if (i == 0 || (uint)bus.DuckBy >= (uint)buses.Length || bus.DuckBy == i)
                    throw Bad(bus, "another bus to be ducked by, and the master cannot be ducked");
                if (!Unit(bus.DuckVolume) || !(bus.Attack >= 0 && bus.Release >= 0) || float.IsInfinity(bus.Attack + bus.Release))
                    throw Bad(bus, "a duck volume from 0 to 1 and times that are not negative");
            }

            foreach (var sound in sounds)
                if (string.IsNullOrEmpty(sound.Key) || (uint)sound.Value >= (uint)buses.Length)
                    throw new FlintAssetException($"Sound '{sound.Key}' needs a name and a bus.");
            Buses = buses;
            Sounds = sounds;
        }

        /// <summary>The mixer as a content file.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.MixerKind, writer =>
        {
            writer.Int32(Buses.Length);
            foreach (var bus in Buses)
            {
                writer.String(bus.Name);
                writer.Single(bus.Volume);
                writer.Int32(bus.Muted ? 1 : 0);
                writer.Single(bus.LowPass);
                writer.Int32(bus.DuckBy);
                writer.Single(bus.DuckVolume);
                writer.Single(bus.Attack);
                writer.Single(bus.Release);
            }

            writer.Int32(Sounds.Length);
            foreach (var sound in Sounds)
            {
                writer.String(sound.Key);
                writer.Int32(sound.Value);
            }
        });

        /// <summary>Reads a mixer written by <see cref="ToBytes"/>.</summary>
        public static MixerAsset Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.MixerKind);
            var buses = new BusSettings[reader.Count("bus", 30)];
            for (var i = 0; i < buses.Length; i++)
                buses[i] = new BusSettings
                {
                    Name = reader.String(), Volume = reader.Single(), Muted = reader.Int32() != 0, LowPass = reader.Single(),
                    DuckBy = reader.Int32(), DuckVolume = reader.Single(), Attack = reader.Single(), Release = reader.Single(),
                };
            var sounds = new KeyValuePair<string, int>[reader.Count("sound", 6)];
            for (var i = 0; i < sounds.Length; i++) sounds[i] = new KeyValuePair<string, int>(reader.String(), reader.Int32());
            reader.End();
            return new MixerAsset(buses, sounds);
        }

        private static bool Unit(float value) => value >= 0 && value <= 1;

        private static FlintAssetException Bad(in BusSettings bus, string needs) =>
            new FlintAssetException($"Bus '{bus.Name}' needs {needs}.");
    }
}
