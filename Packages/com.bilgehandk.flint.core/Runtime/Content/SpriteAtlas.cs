using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>A sprite with the name it is referred to in content.</summary>
    public readonly struct NamedSprite
    {
        /// <summary>Unique name inside its library.</summary>
        public readonly string Name;
        /// <summary>Rectangle, size and pivot.</summary>
        public readonly SpriteInfo Info;

        /// <summary>Creates a named sprite.</summary>
        public NamedSprite(string name, in SpriteInfo info)
        {
            Name = name;
            Info = info;
        }
    }

    /// <summary>The sprite metadata of one texture atlas. The texture itself stays an engine asset.</summary>
    public sealed class SpriteAtlas
    {
        private const int MaxSide = 16384;
        private readonly NamedSprite[] sprites;

        /// <summary>Creates an atlas. Names must be unique and rectangles inside the texture.</summary>
        public SpriteAtlas(int width, int height, IReadOnlyList<NamedSprite> sprites)
        {
            if (width < 1 || height < 1 || width > MaxSide || height > MaxSide)
                throw new ArgumentException($"Atlas size {width}x{height} is outside 1..{MaxSide}.");
            if (sprites == null) throw new ArgumentNullException(nameof(sprites));

            this.sprites = new NamedSprite[sprites.Count];
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < sprites.Count; i++)
            {
                var sprite = sprites[i];
                if (string.IsNullOrEmpty(sprite.Name)) throw new ArgumentException($"Sprite {i} has no name.");
                if (!names.Add(sprite.Name)) throw new ArgumentException($"Sprite name '{sprite.Name}' appears twice.");
                var uv = sprite.Info.Uv;
                // Written positively, so that NaN fails.
                if (!math.all(uv.xy >= 0 & uv.zw <= 1 & uv.xy <= uv.zw))
                    throw new ArgumentException($"Sprite '{sprite.Name}' lies outside the texture.");
                if (!math.all(math.isfinite(sprite.Info.Size) & math.isfinite(sprite.Info.Pivot)))
                    throw new ArgumentException($"Sprite '{sprite.Name}' has a size or pivot that is not finite.");
                this.sprites[i] = sprite;
            }

            Width = width;
            Height = height;
        }

        /// <summary>Texture width in pixels.</summary>
        public int Width { get; }
        /// <summary>Texture height in pixels.</summary>
        public int Height { get; }
        /// <summary>The sprites in file order.</summary>
        public IReadOnlyList<NamedSprite> Sprites => sprites;

        /// <summary>Serializes to the binary atlas format. The page of a sprite is not stored.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.AtlasKind, writer =>
        {
            writer.Int32(Width);
            writer.Int32(Height);
            writer.Int32(sprites.Length);
            foreach (var sprite in sprites)
            {
                writer.String(sprite.Name);
                var info = sprite.Info;
                for (var i = 0; i < 4; i++) writer.Single(info.Uv[i]);
                writer.Single(info.Size.x);
                writer.Single(info.Size.y);
                writer.Single(info.Pivot.x);
                writer.Single(info.Pivot.y);
            }
        });

        /// <summary>Reads the binary atlas format. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static SpriteAtlas Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.AtlasKind);
            var width = reader.Int32();
            var height = reader.Int32();
            var sprites = new NamedSprite[reader.Count("sprite", 2 + 8 * sizeof(float))];
            for (var i = 0; i < sprites.Length; i++)
            {
                var name = reader.String();
                var info = new SpriteInfo
                {
                    Uv = new float4(reader.Single(), reader.Single(), reader.Single(), reader.Single()),
                    Size = new float2(reader.Single(), reader.Single()),
                    Pivot = new float2(reader.Single(), reader.Single()),
                };
                sprites[i] = new NamedSprite(name, info);
            }

            reader.End();
            try
            {
                return new SpriteAtlas(width, height, sprites);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }
    }
}
