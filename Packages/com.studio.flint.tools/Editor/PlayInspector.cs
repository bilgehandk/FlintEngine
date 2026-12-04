#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.Host;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using Collider2D = Flint.Core.Collider2D;

namespace Flint.Tools
{
    /// <summary>
    /// The window that looks into a running Flint game (<em>Flint → Play Inspector</em>): pause it, step it, slow it
    /// down, read what its frames cost, go back,
    /// pick an entity and change its component and script fields, and see the colliders in the Scene view.
    /// </summary>
    public sealed class PlayInspector : EditorWindow
    {
        private const float ListWidth = 220;

        private PlayModel model;
        private Vector2 listScroll;
        private Vector2 detailScroll;
        private int goTo = -1;
        private bool showColliders = true;
        private readonly List<object> parts = new List<object>();

        /// <summary>Opens the window.</summary>
        [MenuItem("Flint/Play Inspector")]
        public static PlayInspector Open()
        {
            var window = GetWindow<PlayInspector>("Play Inspector");
            window.minSize = new Vector2(520, 300);
            window.Show();
            return window;
        }

        // A game to show instead of the one that plays, for tests.
        internal FlintRewind Shown;

        internal PlayModel Model => model;

        // The loop and history of the host of the open scene; a Flint scene has one.
        private HostLoop Target(out FlintRewind history)
        {
            history = Shown;
            if (history != null) return history.Loop;
            var host = Application.isPlaying ? FindAnyObjectByType<FlintHost>() : null;
            if (host == null) return null;
            history = host.History;
            return host.Loop;
        }

        // Stops the game and takes it back to a remembered frame.
        internal void GoBack(int frame)
        {
            var loop = Target(out var history);
            if (history == null) return;
            loop.Paused = true;
            history.Seek(math.clamp(frame, 0, history.Count));
            goTo = -1;
        }

        private void OnEnable()
        {
            model = new PlayModel();
            SceneView.duringSceneGui += DrawColliders;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawColliders;
            model?.Dispose();
            model = null;
        }

        // Ten times a second is enough to read, and costs the game little.
        private void OnInspectorUpdate()
        {
            if (!Application.isPlaying) return;
            Repaint();
            if (showColliders) SceneView.RepaintAll();
        }

        private void OnGUI()
        {
            var loop = Target(out var history);
            // Layout and painting have to see the same lists.
            if (Event.current.type == EventType.Layout) model.Refresh(loop);
            if (loop == null)
            {
                EditorGUILayout.HelpBox("Press Play in a scene with a Flint Host to look into the game.", MessageType.Info);
                return;
            }

            DrawControls(loop, history);
            // Going back replaces the loop; the rest is drawn next time.
            if (Target(out _) != loop) GUIUtility.ExitGUI();
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawList();
                DrawDetails();
            }
        }

        private void DrawControls(HostLoop loop, FlintRewind history)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                loop.Speed = EditorGUILayout.Slider("Speed", loop.Speed, 0, 4);
            }

            EditorGUILayout.LabelField(Timings(loop), EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                loop.Paused = GUILayout.Toggle(loop.Paused, loop.Paused ? "Paused" : "Pause", EditorStyles.toolbarButton, GUILayout.Width(60));
                using (new EditorGUI.DisabledScope(!loop.Paused))
                    if (GUILayout.Button("Step", EditorStyles.toolbarButton, GUILayout.Width(50))) loop.StepOnce();
                GUILayout.Label($"step {loop.Tick}", EditorStyles.miniLabel, GUILayout.Width(80));
                GUILayout.Label($"{loop.World.EntityCount} entities", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                showColliders = GUILayout.Toggle(showColliders, "Colliders in Scene view", EditorStyles.toolbarButton);
            }

            if (history == null)
            {
                EditorGUILayout.LabelField("No history: the app cannot be made again (see Flint App Asset → CreateApp).", EditorStyles.miniLabel);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                var count = history.Count;
                var chosen = EditorGUILayout.IntSlider("Frame", goTo < 0 ? count : math.min(goTo, count), 0, count);
                goTo = chosen == count ? -1 : chosen;
                if (GUILayout.Button("−1 s", GUILayout.Width(50))) GoBack(count - 60);
                using (new EditorGUI.DisabledScope(goTo < 0))
                    if (GUILayout.Button("Go back", GUILayout.Width(70))) GoBack(goTo);
            }

            if (history.Full) EditorGUILayout.HelpBox("The history is full; what happens now is not remembered.", MessageType.Warning);
        }

        // Starts measuring a loop that nobody measured yet, and says what its frames cost on average.
        internal string Timings(HostLoop loop)
        {
            loop.Profile ??= new FrameProfile(180);
            var average = loop.Profile.Average();
            var worst = loop.Profile.Worst();
            return $"ms, average (worst) — Step {average.Step:0.00} ({worst.Step:0.00}) · Render {average.Render:0.00} ({worst.Render:0.00}) · "
                   + $"Total {average.Total:0.00} ({worst.Total:0.00}) · {loop.Profile.Last.Quads} quads, {loop.Profile.Last.Batches} batches";
        }

        private void DrawList()
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(ListWidth)))
            {
                model.Filter = EditorGUILayout.TextField(model.Filter, EditorStyles.toolbarSearchField);
                listScroll = EditorGUILayout.BeginScrollView(listScroll);
                foreach (var entity in model.Entities)
                    if (GUILayout.Toggle(model.Selected == entity, model.Label(entity), "Button") && model.Selected != entity)
                    {
                        model.Selected = entity;
                        GUI.FocusControl(null);
                    }

                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawDetails()
        {
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            if (model.Selected == Entity.Null) EditorGUILayout.LabelField("Pick an entity.");
            foreach (var script in model.Scripts)
            {
                EditorGUILayout.LabelField(script.GetType().Name, EditorStyles.boldLabel);
                script.Enabled = EditorGUILayout.Toggle("Enabled", script.Enabled);
                DrawFields(script);
                EditorGUILayout.Space();
            }

            foreach (var component in model.Components)
            {
                EditorGUILayout.LabelField(component.GetType().Name, EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                // The copy is boxed, so setting its fields changes the box that is then written back.
                DrawFields(component);
                if (EditorGUI.EndChangeCheck()) model.Write(component);
                EditorGUILayout.Space();
            }

            EditorGUILayout.EndScrollView();
        }

        private static void DrawFields(object target)
        {
            foreach (var field in PlayModel.FieldsOf(target.GetType()))
            {
                var label = ObjectNames.NicifyVariableName(field.Name);
                var value = field.GetValue(target);
                EditorGUI.BeginChangeCheck();
                var changed = DrawValue(label, field.FieldType, value);
                if (EditorGUI.EndChangeCheck()) field.SetValue(target, changed);
            }
        }

        // Values of other types are shown as text and left alone.
        private static object DrawValue(string label, Type type, object value)
        {
            if (type == typeof(int)) return EditorGUILayout.IntField(label, (int)value);
            if (type == typeof(float)) return EditorGUILayout.FloatField(label, (float)value);
            if (type == typeof(uint)) return DrawNumber(label, (uint)value);
            if (type == typeof(SpriteId))
            {
                EditorGUILayout.LabelField(label, ((SpriteId)value).Value == 0 ? "none" : $"sprite {((SpriteId)value).Value - 1}");
                return value;
            }

            if (type == typeof(bool)) return EditorGUILayout.Toggle(label, (bool)value);
            if (type == typeof(string)) return EditorGUILayout.TextField(label, (string)value);
            if (type == typeof(double)) return EditorGUILayout.DoubleField(label, (double)value);
            if (type == typeof(long)) return EditorGUILayout.LongField(label, (long)value);
            if (type == typeof(short)) return (short)math.clamp(EditorGUILayout.IntField(label, (short)value), short.MinValue, short.MaxValue);
            if (type == typeof(ushort)) return (ushort)math.clamp(EditorGUILayout.IntField(label, (ushort)value), 0, ushort.MaxValue);
            if (type == typeof(byte)) return (byte)math.clamp(EditorGUILayout.IntField(label, (byte)value), 0, byte.MaxValue);
            if (type.IsEnum)
                return type.IsDefined(typeof(FlagsAttribute), false)
                    ? EditorGUILayout.EnumFlagsField(label, (Enum)value)
                    : EditorGUILayout.EnumPopup(label, (Enum)value);
            if (type == typeof(float2)) return (float2)EditorGUILayout.Vector2Field(label, (float2)value);
            if (type == typeof(Vector2)) return EditorGUILayout.Vector2Field(label, (Vector2)value);
            if (type == typeof(Color32)) return (Color32)EditorGUILayout.ColorField(label, (Color32)value);
            if (type == typeof(Color)) return EditorGUILayout.ColorField(label, (Color)value);
            EditorGUILayout.LabelField(label, value?.ToString() ?? "null");
            return value;
        }

        // Packed colours (red in the lowest byte) are picked as colours, other numbers typed.
        private static uint DrawNumber(string label, uint value)
        {
            if (!label.EndsWith("Color", StringComparison.Ordinal))
                return (uint)math.clamp(EditorGUILayout.LongField(label, value), 0, uint.MaxValue);
            var picked = (Color32)EditorGUILayout.ColorField(label,
                new Color32((byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)));
            return picked.r | (uint)picked.g << 8 | (uint)picked.b << 16 | (uint)picked.a << 24;
        }

        // The colliders of the running game, the selected one in yellow.
        private void DrawColliders(SceneView view)
        {
            if (!showColliders || Event.current.type != EventType.Repaint) return;
            var loop = Target(out _);
            if (loop == null) return;
            var world = loop.World;
            using var entities = new NativeList<Entity>(Allocator.Temp);
            world.CollectEntities(entities);
            for (var i = 0; i < entities.Length; i++)
            {
                world.CopyComponents(entities[i], parts);
                Position2D? position = null;
                Collider2D? collider = null;
                foreach (var part in parts)
                {
                    if (part is Position2D at) position = at;
                    else if (part is Collider2D shape) collider = shape;
                }

                if (position == null || collider == null) continue;
                Handles.color = entities[i] == model.Selected ? Color.yellow : Color.green;
                var middle = position.Value.Value + collider.Value.Offset;
                var center = new Vector3(middle.x, middle.y);
                var half = collider.Value.HalfSize;
                if (collider.Value.Shape == ColliderShape.Circle) Handles.DrawWireDisc(center, Vector3.forward, half.x);
                else Handles.DrawWireCube(center, new Vector3(half.x * 2, half.y * 2));
            }
        }
    }
}
#endif
