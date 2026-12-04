using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>Compiles the human readable mixer to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.mixer", "version": 1, "buses": [ { "name": "music", "volume": 0.8, "muted": false,
    /// "lowPass": 8000, "duck": { "by": "voice", "volume": 0.3, "attack": 0.1, "release": 0.6 } } ],
    /// "sounds": { "hello": "voice" } }</c>. Only a bus's name is required. The bus "master" is always there, every other
    /// bus plays through it, and so do sounds that are not listed. Music plays through the bus "music" if there is one.
    /// </remarks>
    public static class MixerJson
    {
        /// <summary>Compiles a mixer. Errors name the line.</summary>
        public static byte[] Compile(string json) => Parse(json).ToBytes();

        /// <summary>Reads the mixer of a text. Errors name the line.</summary>
        public static MixerAsset Parse(string json)
        {
            var root = JsonDocument.Open(json, "flint.mixer", "buses", "sounds");
            var buses = new List<BusSettings> { BusSettings.Named(AudioMixer.Master) };
            var index = new Dictionary<string, int>(StringComparer.Ordinal) { { AudioMixer.Master, 0 } };
            var ducks = new List<(int bus, JsonValue duck)>();
            var written = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in JsonDocument.Require(root, "buses", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(item, "a bus", "name", "volume", "muted", "lowPass", "duck");
                var name = JsonDocument.Require(item, "name", JsonKind.String).Text;
                if (!written.Add(name)) throw new FlintAssetException($"Line {item.Line}: bus '{name}' is written twice.");
                var bus = BusSettings.Named(name);
                bus.Volume = Number(item, "volume", bus.Volume);
                bus.LowPass = Number(item, "lowPass", 0);
                if (item.Member("muted") != null) bus.Muted = JsonDocument.Require(item, "muted", JsonKind.Boolean).Boolean;
                var at = name == AudioMixer.Master ? 0 : buses.Count;
                if (at == 0) buses[0] = bus;
                else
                {
                    buses.Add(bus);
                    index[name] = at;
                }

                if (item.Member("duck") != null) ducks.Add((at, JsonDocument.Require(item, "duck", JsonKind.Object)));
            }

            // Afterwards, so that a bus may be ducked by one written below it.
            foreach (var (at, duck) in ducks)
            {
                JsonDocument.RequireKeys(duck, "a duck", "by", "volume", "attack", "release");
                var bus = buses[at];
                bus.DuckBy = Bus(index, JsonDocument.Require(duck, "by", JsonKind.String));
                bus.DuckVolume = Number(duck, "volume", 1);
                bus.Attack = Number(duck, "attack", 0);
                bus.Release = Number(duck, "release", 0);
                buses[at] = bus;
            }

            var sounds = new List<KeyValuePair<string, int>>();
            if (root.Member("sounds") != null)
                foreach (var member in JsonDocument.Require(root, "sounds", JsonKind.Object).Members)
                    sounds.Add(new KeyValuePair<string, int>(member.Key, Bus(index, member.Value)));
            return new MixerAsset(buses.ToArray(), sounds.ToArray());
        }

        private static float Number(JsonValue parent, string key, float fallback) =>
            parent.Member(key) == null ? fallback : JsonDocument.Number(parent.Member(key), key);

        private static int Bus(Dictionary<string, int> index, JsonValue name) =>
            name.Kind == JsonKind.String && index.TryGetValue(name.Text, out var found)
                ? found
                : throw new FlintAssetException($"Line {name.Line}: there is no bus '{name.Text}'.");
    }
}
