#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Flint.Core;
using Flint.Host;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>
    /// Starts a game in an empty project: two scripts, a small atlas with a font, and a scene put together from Flint
    /// entities that plays at once. It uses the folders the content compiler knows, and never overwrites a file.
    /// </summary>
    public static class NewGame
    {
        /// <summary>The scene that is made.</summary>
        public const string ScenePath = "Assets/Game/Scenes/Game.unity";
        private const string PrefabPath = "Assets/Game/Prefabs/Coin.prefab";
        private const string MaterialPath = "Assets/Game/Materials/FlintSprite.mat";
        private const string Atlas = "Assets/Game/Source/game.atlas/";
        private const string Texture = "Assets/Game/Generated/game.png";
        private const string Templates = "Packages/com.bilgehandk.flint.tools/Editor/Templates/";
        private const string Pending = "Flint.NewGame.Pending";
        private const int Side = 16;

        private const string AtlasJson =
            "{ \"pixelsPerUnit\": 16, \"padding\": 2, \"filter\": \"bilinear\",\n" +
            "  \"fonts\": [{ \"name\": \"ui\", \"file\": \"Packages/com.bilgehandk.flint.tools/Fonts/NotoSans-Regular.ttf\", \"size\": 48 }] }\n";

        /// <summary>
        /// Writes the files of a new game, compiles its content and, once the scripts are compiled, makes and opens the
        /// scene.
        /// </summary>
        [MenuItem("Flint/New 2D Game")]
        public static void Create()
        {
            // The new scene replaces the open one.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Prepare();
            SessionState.SetBool(Pending, true);
            AssetDatabase.Refresh();
            // Nothing to compile means no reload will come to finish the work.
            EditorApplication.delayCall += Resume;
        }

        /// <summary>Batch mode, first run: the files and the content.</summary>
        public static void Prepare()
        {
            Write(".");
            AssetDatabase.Refresh();
            ContentCompiler.CompileGame();
        }

        /// <summary>Batch mode, second run, when the scripts are compiled: the coin prefab and the scene.</summary>
        public static void Finish()
        {
            var hero = ScriptType("Game.Hero");
            var keeper = ScriptType("Game.Keeper");
            FlintAuthoring.ImportAtlasSprites(Atlas.TrimEnd('/'));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var coin = Entity("Coin", "coin", Vector2.zero, 1);
            coin.entityTag = "coin";
            coin.collision = new FlintColliderData { shape = FlintShape.Circle, radius = 0.4f, layers = 4, mask = 1 };
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var prefab = PrefabUtility.SaveAsPrefabAsset(coin.gameObject, PrefabPath);
            UnityEngine.Object.DestroyImmediate(coin.gameObject);

            var root = FlintAuthoring.CreateSceneObjects(MaterialPath);
            root.atlas = "game.atlas.bytes";
            root.font = "ui.font.bytes";
            root.fontName = "ui";
            root.capacity = 256;
            root.viewCamera.backgroundColor = new Color32(24, 28, 44, 255);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Texture)
                                   ?? throw new FileNotFoundException($"There is no texture {Texture}: compile the content first.");

            var player = Entity("Hero", "hero", Vector2.zero, 2);
            player.entityTag = "player";
            player.collision = new FlintColliderData { shape = FlintShape.Box, size = new Vector2(0.8f, 0.8f), layers = 1, mask = 4 };
            FlintAuthoring.AddScript(player, hero);

            var rules = new GameObject("Keeper").AddComponent<FlintEntity>();
            rules.entityTag = "keeper";
            var script = FlintAuthoring.AddScript(rules, keeper);
            keeper.GetField("coin").SetValue(script, FlintAuthoring.Reference(prefab));

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
#if !ENABLE_LEGACY_INPUT_MANAGER
            Debug.LogWarning(UnityInputBackend.Switched);
#endif
        }

        /// <summary>
        /// Writes the scripts and the art under <paramref name="projectFolder"/> and returns their paths inside it. If
        /// one of them is there already nothing is written.
        /// </summary>
        public static IReadOnlyList<string> Write(string projectFolder)
        {
            if (string.IsNullOrEmpty(projectFolder)) throw new ArgumentException("There is no folder.", nameof(projectFolder));
            var files = new (string path, byte[] bytes)[]
            {
                ("Assets/Game/Scripts/Hero.cs", File.ReadAllBytes(TemplatePath("Hero.cs.txt"))),
                ("Assets/Game/Scripts/Keeper.cs", File.ReadAllBytes(TemplatePath("Keeper.cs.txt"))),
                (Atlas + "atlas.json", Encoding.UTF8.GetBytes(AtlasJson)),
                (Atlas + "hero.png", Picture(HeroPixel)),
                (Atlas + "coin.png", Picture(CoinPixel)),
                (Atlas + "pixel.png", Picture((x, y) => new Color32(255, 255, 255, 255))),
            };

            var present = new List<string>();
            foreach (var file in files)
                if (File.Exists(Path.Combine(projectFolder, file.path)))
                    present.Add(file.path);
            if (present.Count > 0)
                throw new InvalidOperationException($"A new game was not made: {string.Join(", ", present)} is there already.");

            var written = new List<string>(files.Length);
            foreach (var file in files)
            {
                var path = Path.Combine(projectFolder, file.path);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, file.bytes);
                written.Add(file.path);
            }

            return written;
        }

        /// <summary>Where a script template of the package lies on disk.</summary>
        internal static string TemplatePath(string name) => Path.GetFullPath(FileUtil.GetPhysicalPath(Templates + name));

        [MenuItem("Assets/Create/Flint/Behaviour", false, 80)]
        private static void CreateBehaviour() =>
            ProjectWindowUtil.CreateScriptAssetFromTemplateFile(TemplatePath("Behaviour.cs.txt"), "NewBehaviour.cs");

        [InitializeOnLoadMethod]
        private static void ResumeAfterReload()
        {
            if (SessionState.GetBool(Pending, false)) EditorApplication.delayCall += Resume;
        }

        private static void Resume()
        {
            if (!SessionState.GetBool(Pending, false) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            // Not compiled yet, or the scripts have errors: the reload after they compile comes back here.
            if (!HasScript("Game.Hero") || !HasScript("Game.Keeper")) return;
            SessionState.EraseBool(Pending);
            Finish();
        }

        private static bool HasScript(string name) => FindScript(name) != null;

        private static Type ScriptType(string name) => FindScript(name)
            ?? throw new InvalidOperationException($"There is no script {name}: wait until Unity has compiled, and fix its errors.");

        private static Type FindScript(string name)
        {
            foreach (var type in FlintAuthoring.ScriptTypes())
                if (type.FullName == name)
                    return type;
            return null;
        }

        private static FlintEntity Entity(string name, string art, Vector2 at, int order)
        {
            var entity = new GameObject(name).AddComponent<FlintEntity>();
            entity.transform.position = at;
            entity.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Atlas + art + ".png")
                            ?? throw new FileNotFoundException($"There is no sprite {art} in {Atlas}.");
            entity.sortingOrder = order;
            return entity;
        }

        private static byte[] Picture(Func<int, int, Color32> pixel)
        {
            var colors = new Color32[Side * Side];
            for (var y = 0; y < Side; y++)
            for (var x = 0; x < Side; x++)
                colors[y * Side + x] = pixel(x, y);
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(colors);
                return texture.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        // A square with round corners and two eyes.
        private static Color32 HeroPixel(int x, int y)
        {
            var corner = (x == 0 || x == Side - 1) && (y == 0 || y == Side - 1);
            if (corner) return default;
            if (y >= 8 && y <= 11 && (x == 4 || x == 5 || x == 10 || x == 11)) return new Color32(30, 30, 46, 255);
            return new Color32(104, 196, 255, 255);
        }

        // A disc with a lighter middle.
        private static Color32 CoinPixel(int x, int y)
        {
            var dx = x - 7.5f;
            var dy = y - 7.5f;
            var distance = dx * dx + dy * dy;
            if (distance > 56) return default;
            return distance > 20 ? new Color32(230, 160, 32, 255) : new Color32(255, 214, 90, 255);
        }
    }
}
#endif
