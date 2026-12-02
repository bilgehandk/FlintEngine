using System;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;
using Collider2D = Flint.Core.Collider2D;

namespace Flint.Host
{
    /// <summary>
    /// Plays a scene authored in the editor. Every entity gets fresh copies of its scripts, so playing never changes the
    /// baked data and <see cref="FlintGame.Restart"/> brings the scene back as it was drawn up.
    /// </summary>
    public sealed class FlintSceneApp : FlintGame
    {
        private readonly FlintLevelData level;
        private readonly Camera2D camera;

        /// <summary>Creates the game of a baked scene.</summary>
        public FlintSceneApp(IAssetProvider assets, ISaveStore save, GameFiles files, FlintLevelData level, Camera2D camera)
            : base(assets, save, files)
        {
            this.level = level ?? throw new ArgumentNullException(nameof(level));
            this.camera = camera;
        }

        /// <inheritdoc />
        protected override void OnLoad()
        {
            Scene.Camera = camera;
            for (var i = 0; i < level.prefabs.Count; i++)
                Scene.RegisterPrefab(level.prefabs[i].guid, Recipe(level.prefabs[i].entity));
            for (var i = 0; i < level.entities.Count; i++)
            {
                var data = level.entities[i];
                Scene.Instantiate(Recipe(data), new float2(data.position.x, data.position.y));
            }
        }

        private FlintPrefab Recipe(FlintEntityData data)
        {
            var prefab = new FlintPrefab(string.IsNullOrEmpty(data.tag) ? null : data.tag);
            var scale = new float2(data.scale.x, data.scale.y);
            if (!string.IsNullOrEmpty(data.sprite))
            {
                var sprite = Scene.NewSprite(data.sprite, (short)data.layer);
                var c = data.color;
                sprite.Color = (uint)(c.r | c.g << 8 | c.b << 16 | c.a << 24);
                sprite.Scale = scale;
                sprite.Rotation = math.radians(data.rotation);
                prefab.With(sprite);
            }

            var size = math.abs(scale);
            var collision = data.collision;
            if (collision.shape != FlintShape.None)
            {
                var collider = collision.shape == FlintShape.Circle
                    ? Collider2D.Circle(collision.radius * math.cmax(size), collision.layers, collision.mask)
                    : Collider2D.Box(new float2(collision.size.x, collision.size.y) * 0.5f * size, collision.layers, collision.mask);
                collider.Offset = new float2(collision.offset.x, collision.offset.y) * scale;
                prefab.With(collider);
            }

            if (data.tileBody) prefab.With(new TileBody2D { HalfSize = new float2(data.bodySize.x, data.bodySize.y) * 0.5f * size });
            if (data.velocity != Vector2.zero) prefab.With(new Velocity2D { Value = new float2(data.velocity.x, data.velocity.y) });
            if (!string.IsNullOrEmpty(data.animation))
            {
                if (Scene.Clips == null) throw new InvalidOperationException($"'{data.name}' plays a clip, but the scene names no animations.");
                prefab.With(SpriteAnimation2D.Play(Scene.Clips.Find(data.animation)));
            }

            for (var i = 0; i < data.behaviours.Count; i++)
            {
                var template = data.behaviours[i];
                var type = template.GetType();
                var values = JsonUtility.ToJson(template);
                prefab.WithBehaviour(() => (FlintBehaviour)Activator.CreateInstance(type, true),
                    copy => JsonUtility.FromJsonOverwrite(values, copy));
            }

            return prefab;
        }
    }
}
