#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Flint.Core;
using Flint.Host;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Flint.Tools
{
    /// <summary>Turns the <see cref="FlintEntity"/> objects of a scene into the data a game plays.</summary>
    public static class FlintBaker
    {
        private const int DeepestField = 10;

        /// <summary>Bakes entities in the given order, together with every prefab their scripts refer to.</summary>
        public static FlintLevelData Bake(IEnumerable<FlintEntity> entities)
        {
            if (entities == null) throw new ArgumentNullException(nameof(entities));
            var level = new FlintLevelData();
            var known = new HashSet<string>(StringComparer.Ordinal);
            var waiting = new Queue<(string Guid, string From)>();
            foreach (var entity in entities) level.entities.Add(Read(entity, waiting));
            while (waiting.Count > 0)
            {
                var (guid, from) = waiting.Dequeue();
                if (!known.Add(guid)) continue;
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset == null || !asset.TryGetComponent(out FlintEntity root))
                    throw new FlintAssetException($"'{from}' refers to a prefab that is missing or has no Flint Entity.");
                if (asset.GetComponentsInChildren<FlintEntity>(true).Length > 1)
                    throw new FlintAssetException($"Prefab '{asset.name}' has child entities, which are not supported yet.");
                level.prefabs.Add(new FlintPrefabData { guid = guid, entity = Read(root, waiting) });
            }

            return level;
        }

        /// <summary>
        /// Bakes a scene that has a <see cref="FlintSceneRoot"/> and removes the authoring components. Unity calls this
        /// for the copy of a scene it plays or builds; the scene being edited keeps its objects.
        /// </summary>
        public static void BakeScene(Scene scene)
        {
            FlintSceneRoot root = null;
            var entities = new List<FlintEntity>();
            foreach (var item in scene.GetRootGameObjects())
            {
                foreach (var found in item.GetComponentsInChildren<FlintSceneRoot>(false))
                {
                    if (root != null) throw new FlintAssetException($"Scene '{scene.name}' has two Flint Scene components.");
                    root = found;
                }

                entities.AddRange(item.GetComponentsInChildren<FlintEntity>(false));
            }

            if (root == null) return;
            root.level = Bake(entities);
            // Only the saved scene needs them; the player gets the baked data.
            root.prefabAssets = null;
            if (root.viewCamera != null)
            {
                root.cameraCenter = root.viewCamera.transform.position;
                root.cameraHalfHeight = root.viewCamera.orthographicSize;
            }

            // Inactive entities are not part of the game, but must not stay either. Children go before their parents.
            foreach (var item in scene.GetRootGameObjects())
            {
                var all = item.GetComponentsInChildren<FlintEntity>(true);
                for (var i = all.Length - 1; i >= 0; i--)
                {
                    var holder = all[i].gameObject;
                    UnityEngine.Object.DestroyImmediate(all[i]);
                    if (holder.transform.childCount == 0 && holder.GetComponents<Component>().Length == 1)
                        UnityEngine.Object.DestroyImmediate(holder);
                }
            }
        }

        private static FlintEntityData Read(FlintEntity source, Queue<(string, string)> waiting)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var transform = source.transform;
            var data = new FlintEntityData
            {
                name = source.name,
                tag = source.entityTag,
                position = transform.position,
                rotation = transform.eulerAngles.z,
                scale = transform.lossyScale,
                sprite = source.sprite == null ? string.Empty : source.sprite.name,
                color = source.color,
                layer = source.sortingOrder,
                animation = source.animationClip,
                collision = JsonUtility.FromJson<FlintColliderData>(JsonUtility.ToJson(source.collision)),
                tileBody = source.tileBody,
                bodySize = source.bodySize,
                velocity = source.velocity,
            };
            foreach (var behaviour in source.behaviours)
            {
                if (behaviour == null)
                    throw new FlintAssetException($"'{source.name}' has an empty script slot, or a script whose class was renamed or removed.");
                var copy = (FlintBehaviour)Activator.CreateInstance(behaviour.GetType(), true);
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(behaviour), copy);
                data.behaviours.Add(copy);
                FindPrefabs(copy, source.name, waiting, new HashSet<object>(), 0);
            }

            return data;
        }

        // Looks into every serialized field, however deep: classes, structs, arrays and lists.
        private static void FindPrefabs(object holder, string from, Queue<(string, string)> waiting, HashSet<object> seen, int depth)
        {
            if (holder == null || depth > DeepestField) return;
            if (holder is FlintPrefabRef reference)
            {
                if (reference.IsSet) waiting.Enqueue((reference.guid, from));
                return;
            }

            var type = holder.GetType();
            if (type.IsPrimitive || type.IsEnum || holder is string || holder is UnityEngine.Object) return;
            if (!type.IsValueType && !seen.Add(holder)) return;
            if (holder is IEnumerable many)
            {
                foreach (var one in many) FindPrefabs(one, from, waiting, seen, depth + 1);
                return;
            }

            for (; type != null && type != typeof(object) && type != typeof(FlintBehaviour); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!field.IsNotSerialized && (field.IsPublic || field.IsDefined(typeof(SerializeField)) || field.IsDefined(typeof(SerializeReference))))
                        FindPrefabs(field.GetValue(holder), from, waiting, seen, depth + 1);
        }

        // Keeps in each root which prefab assets its scene needs, so that Unity builds the scene again when one changes.
        internal static void RememberPrefabs(Scene scene)
        {
            foreach (var item in scene.GetRootGameObjects())
                foreach (var root in item.GetComponentsInChildren<FlintSceneRoot>(false))
                {
                    var entities = new List<FlintEntity>();
                    foreach (var other in scene.GetRootGameObjects()) entities.AddRange(other.GetComponentsInChildren<FlintEntity>(false));
                    var needed = new List<GameObject>();
                    try
                    {
                        foreach (var prefab in Bake(entities).prefabs)
                            needed.Add(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(prefab.guid)));
                    }
                    catch (FlintAssetException exception)
                    {
                        // Saving must work on an unfinished scene; baking reports this when it is played or built.
                        Debug.LogWarning(exception.Message);
                        continue;
                    }

                    root.prefabAssets = needed;
                }
        }

        [InitializeOnLoadMethod]
        private static void WatchSaving() => EditorSceneManager.sceneSaving += (scene, _) => RememberPrefabs(scene);

        private sealed class Processor : IProcessSceneWithReport
        {
            public int callbackOrder => 0;

            public void OnProcessScene(Scene scene, BuildReport report) => BakeScene(scene);
        }
    }
}
#endif
