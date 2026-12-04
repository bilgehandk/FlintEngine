#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.Host;
using UnityEditor;
using UnityEngine;

namespace Flint.Tools
{
    // The Inspector of a Flint entity: the usual fields, then its scripts, which can be added from a menu or dragged in.
    [CustomEditor(typeof(FlintEntity))]
    internal sealed class FlintEntityEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "m_Script", "behaviours");
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Scripts", EditorStyles.boldLabel);
            var scripts = serializedObject.FindProperty("behaviours");
            var removed = -1;
            for (var i = 0; i < scripts.arraySize; i++)
            {
                var element = scripts.GetArrayElementAtIndex(i);
                var type = element.managedReferenceValue?.GetType();
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(type == null ? "Missing script" : ObjectNames.NicifyVariableName(type.Name));
                        if (GUILayout.Button("Remove", GUILayout.Width(70))) removed = i;
                    }

                    if (type != null) DrawFields(element);
                }
            }

            if (removed >= 0) scripts.DeleteArrayElementAtIndex(removed);
            serializedObject.ApplyModifiedProperties();
            AddArea((FlintEntity)target);
        }

        private static void DrawFields(SerializedProperty element)
        {
            var end = element.GetEndProperty();
            var child = element.Copy();
            if (!child.NextVisible(true)) return;
            while (!SerializedProperty.EqualContents(child, end))
            {
                EditorGUILayout.PropertyField(child, true);
                if (!child.NextVisible(false)) break;
            }
        }

        private void AddArea(FlintEntity entity)
        {
            var area = GUILayoutUtility.GetRect(0, 36, GUILayout.ExpandWidth(true));
            if (GUI.Button(area, "Add Script (or drag one here)"))
            {
                var menu = new GenericMenu();
                foreach (var type in FlintAuthoring.ScriptTypes())
                {
                    var chosen = type;
                    menu.AddItem(new GUIContent(type.FullName.Replace('.', '/')), false, () => FlintAuthoring.AddScript(entity, chosen));
                }

                menu.DropDown(area);
            }

            var current = Event.current;
            if (current.type != EventType.DragUpdated && current.type != EventType.DragPerform || !area.Contains(current.mousePosition)) return;
            var dragged = new List<Type>();
            foreach (var item in DragAndDrop.objectReferences)
                if (item is MonoScript script && FlintAuthoring.IsScript(script.GetClass()))
                    dragged.Add(script.GetClass());
            if (dragged.Count == 0) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                foreach (var type in dragged) FlintAuthoring.AddScript(entity, type);
            }

            current.Use();
        }

        // The picture is drawn by FlintScenePreview; here it gets an unseen shape to be clicked, and its collider.
        [DrawGizmo(GizmoType.NonSelected | GizmoType.Selected | GizmoType.Pickable)]
        private static void DrawEntity(FlintEntity entity, GizmoType kind)
        {
            var at = entity.transform.position;
            var scale = entity.transform.lossyScale;
            var sprite = entity.sprite;
            if (sprite != null)
            {
                var bounds = sprite.bounds;
                Gizmos.matrix = Matrix4x4.TRS(at, Quaternion.Euler(0, 0, entity.transform.eulerAngles.z), scale);
                Gizmos.color = Color.clear;
                Gizmos.DrawCube(bounds.center, new Vector3(bounds.size.x, bounds.size.y, 0.01f));
                Gizmos.matrix = Matrix4x4.identity;
            }

            if ((kind & GizmoType.Selected) == 0) return;
            var collision = entity.collision;
            var centre = at + Vector3.Scale(collision.offset, scale);
            Gizmos.color = Color.green;
            if (collision.shape == FlintShape.Box) Gizmos.DrawWireCube(centre, Vector3.Scale(collision.size, scale));
            else if (collision.shape == FlintShape.Circle)
                Gizmos.DrawWireSphere(centre, collision.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
        }
    }

    [CustomPropertyDrawer(typeof(FlintPrefabRef))]
    internal sealed class FlintPrefabRefDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var guid = property.FindPropertyRelative("guid");
            var current = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid.stringValue));
            using (new EditorGUI.PropertyScope(position, label, property))
            {
                var chosen = (GameObject)EditorGUI.ObjectField(position, label, current, typeof(GameObject), false);
                if (chosen == current) return;
                if (chosen == null) guid.stringValue = string.Empty;
                else if (chosen.TryGetComponent(out FlintEntity _)) guid.stringValue = FlintAuthoring.Reference(chosen).guid;
                else Debug.LogWarning($"{chosen.name} has no Flint Entity component, so it cannot be instantiated.");
            }
        }
    }
}
#endif
