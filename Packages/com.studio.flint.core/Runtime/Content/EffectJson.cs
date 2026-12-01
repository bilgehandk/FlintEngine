using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>Compiles the human readable effect format to the binary one.</summary>
    /// <remarks>
    /// <c>{ "format": "flint.effects", "version": 1, "effects": [ { "name": "spark", "sprite": "dot", "burst": 12,
    /// "lifetime": [0.2, 0.4], "speed": [2, 5], "colorStart": "#FFD54A", "colorEnd": "#FFD54A00" } ] }</c>.
    /// Only <c>name</c> and <c>sprite</c> are required. <c>lifetime</c>, <c>speed</c>, <c>angle</c> and <c>spin</c> take
    /// one number or [lowest, highest], angles in degrees; <c>size</c> is [at birth, at death]; also <c>rate</c>,
    /// <c>gravity</c> [x, y], <c>drag</c>, <c>layer</c> and <c>radius</c>.
    /// </remarks>
    public static class EffectJson
    {
        private const float Radians = math.PI / 180;

        /// <summary>The values of what an effect does not mention.</summary>
        public static Effect2D Defaults => new Effect2D
        {
            Burst = 10, Lifetime = new float2(0.5f, 1), Speed = new float2(1, 3), Angle = new float2(0, 2 * math.PI),
            Size = new float2(1, 0), ColorStart = uint.MaxValue, ColorEnd = 0x00FFFFFF, Layer = 10,
        };

        /// <summary>Compiles a list of effects. Errors name the line.</summary>
        public static byte[] Compile(string json) => Parse(json).ToBytes();

        /// <summary>Reads the effects of a text. Errors name the line.</summary>
        public static EffectAsset Parse(string json)
        {
            var root = JsonDocument.Open(json, "flint.effects", "effects");
            var effects = new List<NamedEffect>();
            foreach (var item in JsonDocument.Require(root, "effects", JsonKind.Array).Items)
            {
                JsonDocument.RequireKeys(item, "an effect", "name", "sprite", "burst", "rate", "lifetime", "speed", "angle", "gravity",
                    "drag", "size", "spin", "colorStart", "colorEnd", "layer", "radius");
                var effect = Defaults;
                if (item.Member("burst") != null) effect.Burst = Whole(item, "burst", int.MinValue, int.MaxValue);
                if (item.Member("layer") != null) effect.Layer = (short)Whole(item, "layer", short.MinValue, short.MaxValue);
                effect.Rate = Single(item, "rate", effect.Rate);
                effect.Drag = Single(item, "drag", effect.Drag);
                effect.Radius = Single(item, "radius", effect.Radius);
                effect.Lifetime = Pair(item, "lifetime", effect.Lifetime, true);
                effect.Speed = Pair(item, "speed", effect.Speed, true);
                if (item.Member("angle") != null) effect.Angle = Pair(item, "angle", default, true) * Radians;
                if (item.Member("spin") != null) effect.Spin = Pair(item, "spin", default, true) * Radians;
                effect.Gravity = Pair(item, "gravity", effect.Gravity, false);
                effect.Size = Pair(item, "size", effect.Size, false);
                if (item.Member("colorStart") != null)
                    effect.ColorStart = JsonDocument.Color(JsonDocument.Require(item, "colorStart", JsonKind.String));
                if (item.Member("colorEnd") != null)
                    effect.ColorEnd = JsonDocument.Color(JsonDocument.Require(item, "colorEnd", JsonKind.String));
                effects.Add(new NamedEffect(JsonDocument.Require(item, "name", JsonKind.String).Text,
                    JsonDocument.Require(item, "sprite", JsonKind.String).Text, effect));
            }

            try
            {
                return new EffectAsset(effects);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }

        private static int Whole(JsonValue item, string key, int lowest, int highest)
        {
            var value = JsonDocument.Require(item, key, JsonKind.Number);
            if (!int.TryParse(value.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
                || number < lowest || number > highest)
                throw new FlintAssetException($"Line {value.Line}: \"{key}\" must be a whole number from {lowest} to {highest}.");
            return number;
        }

        private static float Single(JsonValue item, string key, float fallback) =>
            item.Member(key) == null ? fallback : JsonDocument.Number(item.Member(key), key);

        // [a, b], or where a single number is allowed, that number twice.
        private static float2 Pair(JsonValue item, string key, float2 fallback, bool oneIsEnough)
        {
            var value = item.Member(key);
            if (value == null) return fallback;
            if (oneIsEnough && value.Kind == JsonKind.Number) return JsonDocument.Number(value, key);
            if (value.Kind != JsonKind.Array || value.Items.Count != 2)
                throw new FlintAssetException($"Line {value.Line}: \"{key}\" needs two numbers.");
            return new float2(JsonDocument.Number(value.Items[0], key), JsonDocument.Number(value.Items[1], key));
        }
    }
}
