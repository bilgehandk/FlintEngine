using System;
using System.Collections.Generic;
using System.IO;
using Flint.Core;
using Flint.Host;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>What the editor menus and the Inspector of authored scenes do, callable from code too.</summary>
    public static class FlintAuthoring
    {
        /// <summary>Whether a class can be put on an entity in the editor.</summary>
        public static bool IsScript(Type type) =>
            type != null && !type.IsAbstract && !type.ContainsGenericParameters && typeof(FlintBehaviour).IsAssignableFrom(type)
            && type.IsSerializable && type.GetConstructor(Type.EmptyTypes) != null;

        /// <summary>Every script class of the project, sorted by full name.</summary>
        public static List<Type> ScriptTypes()
        {
            var types = new List<Type>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<FlintBehaviour>())
                if (IsScript(type))
                    types.Add(type);
            types.Sort((a, b) => string.CompareOrdinal(a.FullName, b.FullName));
            return types;
        }

        /// <summary>Puts a new script of a class on an entity, with undo.</summary>
        public static FlintBehaviour AddScript(FlintEntity entity, Type type)
        {
            if (entity == null) throw new ArgumentNullException(nameof(entity));
            if (!IsScript(type))
                throw new ArgumentException("A script is a serializable FlintBehaviour class with a public constructor without parameters.",
                    nameof(type));
            var script = (FlintBehaviour)Activator.CreateInstance(type);
            Undo.RecordObject(entity, "Add Script");
            entity.behaviours.Add(script);
            EditorUtility.SetDirty(entity);
            return script;
        }

        /// <summary>The reference a script field needs to instantiate this prefab.</summary>
        public static FlintPrefabRef Reference(GameObject prefab)
        {
            var path = AssetDatabase.GetAssetPath(prefab);
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Only prefab assets can be referred to.", nameof(prefab));
            return new FlintPrefabRef { guid = AssetDatabase.AssetPathToGUID(path) };
        }

        /// <summary>
        /// Adds a host, a camera and a Flint Scene to the open scene, ready for entities. The material is created at
        /// <paramref name="materialPath"/> when missing; give it the texture of the atlas.
        /// </summary>
        public static FlintSceneRoot CreateSceneObjects(string materialPath)
        {
            var root = new GameObject("Flint Scene").AddComponent<FlintSceneRoot>();
            var host = root.gameObject.AddComponent<FlintHost>();
            host.SpriteMaterial = SceneBootstrap.LoadOrCreateSpriteMaterial(materialPath);
            host.SceneRoot = root;
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.gameObject.AddComponent<AudioListener>();
            host.ViewCamera = camera;
            root.viewCamera = camera;
            return root;
        }

        [MenuItem("GameObject/Flint/Scene", false, 10)]
        private static void CreateScene()
        {
            var root = CreateSceneObjects(SceneBootstrap.SpriteMaterialPath);
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Create Flint Scene");
            Undo.RegisterCreatedObjectUndo(root.viewCamera.gameObject, "Create Flint Scene");
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            Selection.activeGameObject = root.gameObject;
        }

        [MenuItem("GameObject/Flint/Entity", false, 11)]
        private static void CreateEntity(MenuCommand command)
        {
            var item = new GameObject("Entity");
            item.AddComponent<FlintEntity>();
            GameObjectUtility.SetParentAndAlign(item, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(item, "Create Flint Entity");
            Selection.activeGameObject = item;
        }
    }

    // PNG files dropped into an atlas folder become sprites at once, so they can be picked in the Inspector.
    internal sealed class FlintAtlasSpriteImporter : AssetPostprocessor
    {
        [Serializable]
        private sealed class Options
        {
            public float pixelsPerUnit = 16;
        }

        private void OnPreprocessTexture()
        {
            // Only the first time: settings changed by hand are kept.
            if (assetImporter.importSettingsMissing && IsAtlasSource(assetPath)) Apply((TextureImporter)assetImporter, assetPath);
        }

        internal static bool IsAtlasSource(string path) =>
            path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            && Path.GetDirectoryName(path)?.EndsWith(".atlas", StringComparison.OrdinalIgnoreCase) == true;

        internal static void Apply(TextureImporter importer, string path)
        {
            var options = new Options();
            var file = Path.Combine(Path.GetDirectoryName(path), "atlas.json");
            if (File.Exists(file)) JsonUtility.FromJsonOverwrite(File.ReadAllText(file), options);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = options.pixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
        }

        [MenuItem("Assets/Flint/Import Atlas PNGs As Sprites")]
        private static void ImportSelected()
        {
            foreach (var guid in Selection.assetGUIDs) ImportFolder(AssetDatabase.GUIDToAssetPath(guid));
        }

        internal static void ImportFolder(string folder)
        {
            if (!AssetDatabase.IsValidFolder(folder)) return;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!IsAtlasSource(path)) continue;
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                Apply(importer, path);
                importer.SaveAndReimport();
            }
        }
    }
}
