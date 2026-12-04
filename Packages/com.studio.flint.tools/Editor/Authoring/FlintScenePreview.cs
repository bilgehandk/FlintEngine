#if UNITY_EDITOR
using System.Collections.Generic;
using Flint.Host;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Flint.Tools
{
    // Draws the entities in the Scene view as the game will show them: turned, tinted and in their sorting order.
    // A gizmo can do none of the three, so the pictures are drawn in one pass over all entities.
    internal static class FlintScenePreview
    {
        private static readonly List<FlintEntity> shown = new List<FlintEntity>();
        private static readonly List<int> order = new List<int>();
        private static Material material;

        [InitializeOnLoadMethod]
        private static void Hook() => SceneView.duringSceneGui += OnSceneGui;

        private static void OnSceneGui(SceneView view)
        {
            if (Event.current.type != EventType.Repaint || !view.drawGizmos) return;
            shown.Clear();
            // In prefab editing only the opened prefab is on the stage.
            var stage = StageUtility.GetCurrentStageHandle();
            foreach (var entity in stage.FindComponentsOfType<FlintEntity>())
                if (entity.isActiveAndEnabled && !SceneVisibilityManager.instance.IsHidden(entity.gameObject))
                    shown.Add(entity);
            GL.PushMatrix();
            GL.MultMatrix(Handles.matrix);
            Draw(shown);
            GL.PopMatrix();
        }

        // The corners of the picture of an entity in the world: bottom left, top left, top right, bottom right.
        internal static void Corners(FlintEntity entity, Vector3[] corners)
        {
            var sprite = entity.sprite;
            var size = (Vector2)sprite.bounds.size;
            var pivot = new Vector2(sprite.pivot.x / sprite.rect.width, sprite.pivot.y / sprite.rect.height);
            var min = -Vector2.Scale(size, pivot);
            var max = min + size;
            var transform = entity.transform;
            var place = Matrix4x4.TRS(transform.position, Quaternion.Euler(0, 0, transform.eulerAngles.z), transform.lossyScale);
            corners[0] = place.MultiplyPoint3x4(new Vector3(min.x, min.y));
            corners[1] = place.MultiplyPoint3x4(new Vector3(min.x, max.y));
            corners[2] = place.MultiplyPoint3x4(new Vector3(max.x, max.y));
            corners[3] = place.MultiplyPoint3x4(new Vector3(max.x, min.y));
        }

        // Draws with the current matrices, lowest sorting order first; equal orders keep the order of the list.
        internal static void Draw(List<FlintEntity> entities)
        {
            order.Clear();
            for (var i = 0; i < entities.Count; i++)
                if (entities[i].sprite != null)
                    order.Add(i);
            order.Sort((a, b) =>
            {
                var by = entities[a].sortingOrder.CompareTo(entities[b].sortingOrder);
                return by != 0 ? by : a.CompareTo(b);
            });

            if (material == null)
                material = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };
            var corners = new Vector3[4];
            foreach (var index in order)
            {
                var entity = entities[index];
                var sprite = entity.sprite;
                var texture = sprite.texture;
                var rect = sprite.rect;
                var uv = new Rect(rect.x / texture.width, rect.y / texture.height, rect.width / texture.width,
                    rect.height / texture.height);
                Corners(entity, corners);
                material.mainTexture = texture;
                material.SetPass(0);
                GL.Begin(GL.QUADS);
                GL.Color(entity.color);
                GL.TexCoord2(uv.xMin, uv.yMin);
                GL.Vertex(corners[0]);
                GL.TexCoord2(uv.xMin, uv.yMax);
                GL.Vertex(corners[1]);
                GL.TexCoord2(uv.xMax, uv.yMax);
                GL.Vertex(corners[2]);
                GL.TexCoord2(uv.xMax, uv.yMin);
                GL.Vertex(corners[3]);
                GL.End();
            }
        }
    }
}
#endif
