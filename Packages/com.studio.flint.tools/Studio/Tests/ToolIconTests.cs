using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

using Object = UnityEngine.Object;

namespace Flint.Studio.Tests
{
    public sealed class ToolIconTests
    {
        [Test]
        public void EveryTool_HasADrawingOfItsOwn_ThatStaysInsideTheIcon()
        {
            var drawings = Enum.GetValues(typeof(SceneTool)).Cast<SceneTool>()
                .Select(tool =>
                {
                    var strokes = ToolIcon.Strokes(tool);
                    Assert.IsNotEmpty(strokes, tool.ToString());
                    foreach (var point in strokes.SelectMany(s => s.Points))
                    {
                        Assert.That(point.x, Is.InRange(0f, 1f), tool.ToString());
                        Assert.That(point.y, Is.InRange(0f, 1f), tool.ToString());
                    }

                    return string.Join(";", strokes.Select(s => s.Filled + ":" + string.Join(" ", s.Points.Select(p => p.ToString("F2")))));
                })
                .ToList();

            CollectionAssert.AllItemsAreUnique(drawings);
        }

        [UnityTest]
        public IEnumerator TheToolRail_ShowsADrawingAndTheKeyOfEveryTool()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            var window = ScriptableObject.CreateInstance<StudioWindow>();
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 8; i++) yield return null;
            try
            {
                var tools = window.rootVisualElement.Query<ToolbarToggle>(className: "tool").ToList();
                var icons = tools.Select(t => t.Q<ToolIcon>()).ToList();

                Assert.AreEqual(Enum.GetValues(typeof(SceneTool)).Length, tools.Count);
                CollectionAssert.AreEqual(Enum.GetValues(typeof(SceneTool)), icons.Select(i => i.Tool).ToArray());
                foreach (var icon in icons) Assert.GreaterOrEqual(icon.resolvedStyle.width, 18);
                Assert.AreEqual("W", tools[1].Q<Label>(className: "tool-key").text);
                Assert.AreEqual("Move  (W)", tools[1].tooltip);
            }
            finally
            {
                window.DiscardChanges();
                window.Close();
            }
        }
    }
}
