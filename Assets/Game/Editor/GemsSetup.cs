using System.IO;
using Flint.Core;
using Flint.Host;
using Flint.Tools;
using Game.Gems;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Writes the authored sample: a scene put together from Flint entities, exactly as one would do by hand in the
    /// editor, and the gem prefab its keeper spawns.
    /// </summary>
    public static class GemsSetup
    {
        public const string ScenePath = "Assets/Game/Scenes/Gems.unity";
        public const string PrefabPath = "Assets/Game/Gems/Gem.prefab";
        private const string Art = "Assets/Game/Source/arcade.atlas/";

        [MenuItem("Flint/Set Up Gems (Authored Sample)")]
        public static void Apply()
        {
            ImportArt("hero", "slime", "coin");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var prefab = Gem();

            var root = FlintAuthoring.CreateSceneObjects(ArcadeSetup.MaterialPath);
            root.atlas = "arcade.atlas.bytes";
            root.animations = "arcade.anim.bytes";
            root.font = "arcade.font.bytes";
            root.fontName = "arcade";
            root.tilemap = "arcade.tilemap.bytes";
            root.capacity = 64;
            root.viewCamera.orthographicSize = 7.2f;
            root.viewCamera.backgroundColor = new Color32(14, 12, 20, 255);
            var host = root.GetComponent<FlintHost>();
            host.Sounds = new[] { AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Game/Audio/pickup.wav") };

            var hero = Entity("Hero", "hero", new Vector2(0, 1), 2);
            hero.animationClip = "hero";
            hero.collision = Box(0.7f, 1, 4);
            hero.tileBody = true;
            hero.bodySize = new Vector2(0.7f, 0.7f);
            FlintAuthoring.AddScript(hero, typeof(GemHero));

            Slime("Slime A", new Vector2(-7.5f, 3.5f), new float2(2.4f, -1.8f));
            Slime("Slime B", new Vector2(7.5f, 3.5f), new float2(-1.8f, -2.4f));

            var keeper = new GameObject("Gem Keeper").AddComponent<FlintEntity>();
            keeper.entityTag = "keeper";
            ((GemKeeper)FlintAuthoring.AddScript(keeper, typeof(GemKeeper))).gem = FlintAuthoring.Reference(prefab);

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Flint/Play Gems (Authored Sample)")]
        public static void Play()
        {
            if (EditorApplication.isPlaying) return;
            if (!File.Exists(ScenePath)) Apply();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.EnterPlaymode();
        }

        private static void ImportArt(params string[] names)
        {
            foreach (var name in names)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(Art + name + ".png");
                if (importer.textureType == TextureImporterType.Sprite) continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 16;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
        }

        private static GameObject Gem()
        {
            var source = Entity("Gem", "coin", Vector2.zero, 1);
            source.entityTag = "gem";
            source.animationClip = "coin";
            source.collision = new FlintColliderData { shape = FlintShape.Circle, radius = 0.35f, layers = 4, mask = 1 };
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var prefab = PrefabUtility.SaveAsPrefabAsset(source.gameObject, PrefabPath);
            Object.DestroyImmediate(source.gameObject);
            return prefab;
        }

        private static void Slime(string name, Vector2 at, float2 heading)
        {
            var slime = Entity(name, "slime", at, 1);
            slime.animationClip = "slime";
            slime.tileBody = true;
            slime.bodySize = new Vector2(0.8f, 0.8f);
            ((Bouncer)FlintAuthoring.AddScript(slime, typeof(Bouncer))).heading = heading;
        }

        private static FlintEntity Entity(string name, string art, Vector2 at, int order)
        {
            var entity = new GameObject(name).AddComponent<FlintEntity>();
            entity.transform.position = at;
            entity.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Art + art + ".png")
                            ?? throw new FileNotFoundException($"There is no sprite {art} in {Art}.");
            entity.sortingOrder = order;
            return entity;
        }

        private static FlintColliderData Box(float side, uint layers, uint mask) =>
            new FlintColliderData { shape = FlintShape.Box, size = new Vector2(side, side), layers = layers, mask = mask };
    }
}
