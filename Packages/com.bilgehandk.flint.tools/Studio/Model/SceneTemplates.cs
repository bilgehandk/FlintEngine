using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>A starting point for a new scene.</summary>
    public sealed class SceneTemplateInfo
    {
        internal SceneTemplateInfo(string id, string title, string description)
        {
            Id = id;
            Title = title;
            Description = description;
        }

        /// <summary>Identifier, also the default file name.</summary>
        public string Id { get; }
        /// <summary>Name shown in menus.</summary>
        public string Title { get; }
        /// <summary>What the layout contains.</summary>
        public string Description { get; }
    }

    /// <summary>
    /// Starting layouts for common 2D genres, made of placeholder "starter" sprites. They are level layouts, not game
    /// rules: the entity called <c>player</c> can be steered in play mode.
    /// </summary>
    public static class SceneTemplates
    {
        private const string Player = "starter-player";
        private const string Wall = "starter-wall";
        private const string Coin = "starter-coin";
        private const string Card = "starter-card";
        private const string Enemy = "starter-enemy";

        /// <summary>The sprites the templates use.</summary>
        public static IReadOnlyList<string> StarterSprites { get; } = new[] { Player, Wall, Coin, Card, Enemy };

        /// <summary>The available templates.</summary>
        public static IReadOnlyList<SceneTemplateInfo> All { get; } = new[]
        {
            new SceneTemplateInfo("empty", "Empty scene", "A scene without entities."),
            new SceneTemplateInfo("hyper-casual", "Hyper casual lane", "A portrait lane with side walls, a player at the bottom and falling coins."),
            new SceneTemplateInfo("platformer", "Pixel platformer", "A ground, two ledges, a player, coins and a walking enemy."),
            new SceneTemplateInfo("cards", "Card table", "A hand of five cards, three opposing cards and a pointer called player."),
            new SceneTemplateInfo("rpg", "Top-down RPG room", "A walled room with Y sorted characters and a treasure."),
            new SceneTemplateInfo("action", "Action arena", "A player in the middle of enemies that drift towards it."),
        };

        /// <summary>The scene text of a template.</summary>
        public static string Build(string id, ComponentSchema schema)
        {
            var document = SceneDocument.Empty(schema);
            Action<SceneEdit> layout = id switch
            {
                "empty" => edit => { },
                "hyper-casual" => HyperCasual,
                "platformer" => Platformer,
                "cards" => Cards,
                "rpg" => Rpg,
                "action" => Arena,
                _ => throw new ArgumentException($"There is no template '{id}'.", nameof(id)),
            };
            document.Change("Template", layout);
            return document.ToJson();
        }

        /// <summary>The tilemap text of a template, or null when it has no tiles.</summary>
        public static string BuildTiles(string id)
        {
            var map = TilemapDocument.Empty();
            Action<int> layout = id switch
            {
                "hyper-casual" => wall =>
                {
                    map.Rectangle(new int2(-4, -7), new int2(-4, 7), wall);
                    map.Rectangle(new int2(4, -7), new int2(4, 7), wall);
                },
                "platformer" => wall =>
                {
                    map.Rectangle(new int2(-9, -3), new int2(9, -3), wall);
                    map.Rectangle(new int2(-3, 0), new int2(0, 0), wall);
                    map.Rectangle(new int2(3, 2), new int2(6, 2), wall);
                },
                "rpg" => wall =>
                {
                    map.Rectangle(new int2(-8, -5), new int2(8, 5), wall);
                    map.Rectangle(new int2(-7, -4), new int2(7, 4), -1);
                },
                _ => null,
            };
            if (layout == null) return null;
            layout(map.AddKind(Wall, true));
            return map.ToJson();
        }

        /// <summary>
        /// Writes a new scene file, and its tilemap when the template has one, under the template's name, numbered when
        /// either file exists.
        /// </summary>
        public static string Create(string sourceFolder, string id, ComponentSchema schema)
        {
            var text = Build(id, schema);
            var tiles = BuildTiles(id);
            Directory.CreateDirectory(sourceFolder);
            var path = Path.Combine(sourceFolder, id + ".scene.json");
            for (var number = 2; File.Exists(path) || File.Exists(StudioSession.TilesPathOf(path)); number++)
                path = Path.Combine(sourceFolder, $"{id}-{number}.scene.json");
            File.WriteAllText(path, text);
            if (tiles != null) File.WriteAllText(StudioSession.TilesPathOf(path), tiles);
            return path;
        }

        private static void HyperCasual(SceneEdit edit)
        {
            Place(edit, Player, 0, -5, "player", layer: 1);
            for (var i = 0; i < 4; i++) Place(edit, Coin, i % 2 == 0 ? -1.5f : 1.5f, 1 + 2 * i, velocity: -1.5f);
        }

        private static void Platformer(SceneEdit edit)
        {
            Place(edit, Player, -6, -2, "player", layer: 1);
            Place(edit, Coin, -1.5f, 1.5f);
            Place(edit, Coin, 4.5f, 3.5f);
            Place(edit, Enemy, 6, -2, velocityX: -1);
        }

        private static void Cards(SceneEdit edit)
        {
            Place(edit, Coin, 0, 0, "player", layer: 2);
            for (var i = 0; i < 5; i++) Place(edit, Card, -4 + 2 * i, -3.5f, layer: 1);
            for (var i = 0; i < 3; i++) Place(edit, Card, -2 + 2 * i, 3.5f, tint: "#FF9090");
        }

        private static void Rpg(SceneEdit edit)
        {
            Place(edit, Player, -3, 0, "player", ySort: true);
            Place(edit, Enemy, 3, 1, ySort: true);
            Place(edit, Enemy, 4, -2, ySort: true);
            Place(edit, Coin, 6, 3, ySort: true);
        }

        private static void Arena(SceneEdit edit)
        {
            Place(edit, Player, 0, 0, "player", layer: 1);
            for (var i = 0; i < 8; i++)
            {
                var angle = i * Math.PI / 4;
                float x = (float)Math.Round(Math.Cos(angle), 3), y = (float)Math.Round(Math.Sin(angle), 3);
                Place(edit, Enemy, 8 * x, 8 * y, velocityX: -0.8f * x, velocity: -0.8f * y);
            }
        }

        private static void Place(SceneEdit edit, string sprite, float x, float y, string name = null, int layer = 0,
            bool ySort = false, float velocityX = 0, float velocity = 0, string tint = null)
        {
            var id = edit.Add(name);
            edit.AddComponent(id, "flint.position");
            edit.Set(id, "flint.position", "Value", SceneValue.Vector(x, y));
            edit.AddComponent(id, "flint.sprite");
            edit.Set(id, "flint.sprite", "Sprite", SceneValue.Text(sprite));
            if (layer != 0) edit.Set(id, "flint.sprite", "Layer", SceneValue.Number(layer));
            if (ySort) edit.Set(id, "flint.sprite", "Flags", SceneValue.Text(nameof(SpriteFlags.YSort)));
            if (tint != null) edit.Set(id, "flint.sprite", "Color", SceneValue.Text(tint));
            if (sprite != Card)
            {
                edit.AddComponent(id, "flint.collider");
                edit.Set(id, "flint.collider", "HalfSize", SceneValue.Vector(0.45f, 0.45f));
            }

            if (velocityX == 0 && velocity == 0) return;
            edit.AddComponent(id, "flint.velocity");
            edit.Set(id, "flint.velocity", "Value", SceneValue.Vector(velocityX, velocity));
        }
    }
}
