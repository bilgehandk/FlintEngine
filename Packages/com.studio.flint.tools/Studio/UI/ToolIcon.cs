using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>One line or filled shape of a drawing, in a square from (0, 0) top left to (1, 1).</summary>
    internal readonly struct IconStroke
    {
        public IconStroke(bool filled, params Vector2[] points)
        {
            Filled = filled;
            Points = points;
        }

        public bool Filled { get; }
        public Vector2[] Points { get; }
    }

    /// <summary>The picture of a tool, drawn as lines so that it is sharp at every scale and needs no image files.</summary>
    internal sealed class ToolIcon : VisualElement
    {
        private static readonly Color Ink = new Color(0.9f, 0.91f, 0.93f);

        public ToolIcon(SceneTool tool)
        {
            Tool = tool;
            pickingMode = PickingMode.Ignore;
            AddToClassList("tool-icon");
            generateVisualContent += Paint;
        }

        public SceneTool Tool { get; }

        public static IReadOnlyList<IconStroke> Strokes(SceneTool tool)
        {
            switch (tool)
            {
                case SceneTool.Select:
                    return new[] { Filled(.26f, .10f, .26f, .80f, .44f, .64f, .55f, .90f, .68f, .84f, .57f, .59f, .81f, .59f) };
                case SceneTool.Move:
                    return new[]
                    {
                        Line(.50f, .08f, .50f, .92f), Line(.08f, .50f, .92f, .50f), Line(.38f, .20f, .50f, .08f, .62f, .20f),
                        Line(.38f, .80f, .50f, .92f, .62f, .80f), Line(.20f, .38f, .08f, .50f, .20f, .62f), Line(.80f, .38f, .92f, .50f, .80f, .62f),
                    };
                case SceneTool.Rotate:
                    return new[] { Arc(.50f, .52f, .34f, -40, 260), Filled(.58f, .04f, .86f, .24f, .56f, .36f) };
                case SceneTool.Scale:
                    return new[]
                    {
                        Line(.12f, .56f, .44f, .56f, .44f, .88f, .12f, .88f, .12f, .56f), Line(.44f, .56f, .86f, .14f),
                        Line(.60f, .14f, .86f, .14f, .86f, .40f),
                    };
                case SceneTool.Paint:
                    return new[] { Line(.88f, .10f, .52f, .48f), Filled(.44f, .42f, .58f, .56f, .42f, .78f, .12f, .88f, .24f, .60f) };
                case SceneTool.Erase:
                    return new[]
                    {
                        Line(.56f, .14f, .90f, .48f, .52f, .86f, .30f, .86f, .12f, .68f, .12f, .58f, .56f, .14f),
                        Line(.32f, .38f, .66f, .72f), Line(.52f, .86f, .90f, .86f),
                    };
                case SceneTool.Rectangle:
                    return new[]
                    {
                        Line(.14f, .34f, .14f, .18f, .34f, .18f), Line(.66f, .18f, .86f, .18f, .86f, .34f),
                        Line(.86f, .66f, .86f, .82f, .66f, .82f), Line(.34f, .82f, .14f, .82f, .14f, .66f),
                        Line(.44f, .18f, .56f, .18f), Line(.44f, .82f, .56f, .82f), Line(.14f, .44f, .14f, .56f), Line(.86f, .44f, .86f, .56f),
                    };
                default:
                    return new[]
                    {
                        Line(.44f, .20f, .74f, .50f, .44f, .80f, .14f, .50f, .44f, .20f), Line(.30f, .34f, .56f, .08f),
                        Filled(.84f, .56f, .93f, .74f, .84f, .86f, .75f, .74f),
                    };
            }
        }

        private static IconStroke Line(params float[] xy) => new IconStroke(false, Points(xy));
        private static IconStroke Filled(params float[] xy) => new IconStroke(true, Points(xy));

        private static Vector2[] Points(float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (var i = 0; i < points.Length; i++) points[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return points;
        }

        // Degrees run clockwise from the right, as y points down.
        private static IconStroke Arc(float x, float y, float radius, float from, float to)
        {
            const int pieces = 20;
            var points = new Vector2[pieces + 1];
            for (var i = 0; i <= pieces; i++)
            {
                var angle = Mathf.Lerp(from, to, i / (float)pieces) * Mathf.Deg2Rad;
                points[i] = new Vector2(x + radius * Mathf.Cos(angle), y + radius * Mathf.Sin(angle));
            }

            return new IconStroke(false, points);
        }

        private void Paint(MeshGenerationContext context)
        {
            var size = contentRect.size;
            var painter = context.painter2D;
            painter.strokeColor = painter.fillColor = Ink;
            painter.lineWidth = 1.5f;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            foreach (var stroke in Strokes(Tool))
            {
                painter.BeginPath();
                painter.MoveTo(Vector2.Scale(stroke.Points[0], size));
                for (var i = 1; i < stroke.Points.Length; i++) painter.LineTo(Vector2.Scale(stroke.Points[i], size));
                if (stroke.Filled)
                {
                    painter.ClosePath();
                    painter.Fill();
                }
                else painter.Stroke();
            }
        }
    }
}
