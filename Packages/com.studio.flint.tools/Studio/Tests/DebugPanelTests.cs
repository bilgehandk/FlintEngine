using System.Collections;
using System.Linq;
using Flint.Core;
using Flint.Host;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Collider2D = Flint.Core.Collider2D;

namespace Flint.Studio.Tests
{
    // The debugger and profiler Studio shows over a playing scene, driven like a user would. Needs a graphics device.
    public sealed class DebugPanelTests
    {
        private sealed class Game : IFlintApp
        {
            public Entity Hero, Wall;

            public void Initialize(World world)
            {
                var positions = world.Register<Position2D>(8);
                var velocities = world.Register<Velocity2D>(8);
                var colliders = world.Register<Collider2D>(8);
                Hero = world.CreateEntity();
                positions.Add(Hero, new Position2D { Value = new float2(1, 2) });
                velocities.Add(Hero, new Velocity2D { Value = new float2(3, 0) });
                colliders.Add(Hero, new Collider2D { Shape = ColliderShape.Circle, HalfSize = 0.5f });
                Wall = world.CreateEntity();
                positions.Add(Wall, new Position2D { Value = 4 });
                colliders.Add(Wall, new Collider2D { HalfSize = 1 });
            }

            public void FixedStep(World world, in InputState input, float deltaTime) { }
            public void Render(World world, RenderFrame frame) => frame.Camera = new Camera2D(0, 5);
        }

        private sealed class Host : EditorWindow { }

        private Game app;
        private HostLoop loop;
        private HostLoop target;
        private DebugPanel panel;
        private EditorWindow window;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            app = new Game();
            loop = target = new HostLoop(app, 8);
            window = ScriptableObject.CreateInstance<Host>();
            window.position = new Rect(10, 10, 800, 600);
            window.Show();
            panel = new DebugPanel(() => target);
            window.rootVisualElement.Add(panel);
            for (var i = 0; i < 3; i++) yield return null;
            loop.Frame(1.0 / 60);
            panel.Refresh();
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            window = null;
            loop?.Dispose();
            loop = null;
        }

        private void Click(string name)
        {
            var button = panel.Q<Button>(name);
            Assert.IsNotNull(button, name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private string Text(string name) => panel.Q<Label>(name).text;

        [UnityTest]
        public IEnumerator TheGame_IsPausedSteppedAndSlowed()
        {
            yield return Open();
            Assert.IsFalse(panel.Q<Button>("debug-step").enabledSelf);

            Click("debug-pause");
            Assert.IsTrue(loop.Paused);
            panel.Refresh();
            Assert.IsTrue(panel.Q<Button>("debug-step").enabledSelf);
            var tick = loop.Tick;
            Click("debug-step");
            loop.Frame(1.0 / 60);
            Assert.AreEqual(tick + 1, loop.Tick);
            Click("debug-pause");
            Assert.IsFalse(loop.Paused);
            panel.Q<DropdownField>("debug-speed").value = "0.25×";
            Assert.AreEqual(0.25f, loop.Speed);
        }

        [UnityTest]
        public IEnumerator TheProfiler_MeasuresWhileThePanelWatches()
        {
            yield return Open();
            Assert.IsNotNull(loop.Profile);
            loop.Frame(1.0 / 60);
            panel.Refresh();

            StringAssert.Contains("2 entities", Text("debug-counts"));
            StringAssert.Contains("Total", Text("debug-timings"));
            StringAssert.Contains("Step", Text("debug-timings"));

            panel.Release();
            Assert.IsNull(loop.Profile, "nothing is measured once nobody looks");
            Assert.AreEqual(1, loop.Speed);
            Assert.IsFalse(loop.Paused);
        }

        [UnityTest]
        public IEnumerator AnEntity_IsPicked_ItsValuesReadAndChanged()
        {
            yield return Open();
            Assert.AreEqual(2, panel.Q("debug-entities").childCount);

            Click("debug-entity-0");
            yield return null;
            var position = panel.Q<TextField>("debug-Position2D-Value");
            Assert.AreEqual("1, 2", position.value);

            position.value = "7, 8";
            Assert.AreEqual(new float2(7, 8), loop.World.Store<Position2D>().Get(app.Hero).Value);
            position.value = "seven";
            Assert.AreEqual("7, 8", position.value, "refused, so it shows what there is");
            loop.World.Store<Position2D>().Get(app.Hero).Value = 9;
            panel.Refresh();
            Assert.AreEqual("9, 9", panel.Q<TextField>("debug-Position2D-Value").value);

            loop.World.DestroyEntity(app.Hero);
            panel.Refresh();
            Assert.AreEqual(1, panel.Q("debug-entities").childCount);
            Assert.IsNull(panel.Q<TextField>("debug-Position2D-Value"));
        }

        [UnityTest]
        public IEnumerator AGameThatIsGone_OrReplaced_IsFollowed()
        {
            yield return Open();
            target = null;
            panel.Refresh();
            Assert.AreEqual(0, panel.Q("debug-entities").childCount);
            Assert.IsFalse(panel.Q<Button>("debug-pause").enabledSelf);

            using var other = new HostLoop(new Game(), 8);
            target = other;
            panel.Refresh();
            Assert.IsNotNull(other.Profile);
            Assert.AreEqual(2, panel.Q("debug-entities").childCount);
            panel.Release();
        }

        [UnityTest]
        public IEnumerator Colliders_AreDrawnOverTheGame_WhenAskedFor()
        {
            yield return Open();
            var overlay = new ColliderOverlay(() => target, () => panel.Selected);
            overlay.StretchToParentSize();
            window.rootVisualElement.Add(overlay);
            Click("debug-entity-0");
            overlay.MarkDirtyRepaint();
            for (var i = 0; i < 3; i++)
            {
                window.Repaint();
                yield return null;
            }

            Assert.AreEqual(2, overlay.Drawn);
            Assert.AreEqual(app.Hero, panel.Selected);
        }

        [UnityTest]
        public IEnumerator TheLayerOverAGame_HoldsPanelAndColliders_AndReleasesOnClose()
        {
            yield return Open();
            panel.Close();
            var layer = new DebugLayer(() => target);
            window.rootVisualElement.Add(layer);
            yield return null;
            layer.Panel.Refresh();
            Assert.IsNotNull(loop.Profile);
            var overlay = layer.Q<ColliderOverlay>();
            layer.Q<Toggle>("debug-colliders").value = false;
            Assert.AreEqual(DisplayStyle.None, overlay.style.display.value);
            layer.Q<Toggle>("debug-colliders").value = true;
            Assert.AreEqual(DisplayStyle.Flex, overlay.style.display.value);
            loop.Paused = true;

            layer.Close();

            Assert.IsNull(loop.Profile);
            Assert.IsFalse(loop.Paused);
            Assert.IsNull(layer.parent);
        }

        [Test]
        public void AWorldPoint_LandsWhereTheCameraShowsIt()
        {
            var camera = new Camera2D(new float2(10, 0), 5);

            Assert.AreEqual(new float2(100, 50), ColliderOverlay.ToPanel(camera, new float2(10, 0), new float2(200, 100)));
            Assert.AreEqual(new float2(0, 0), ColliderOverlay.ToPanel(camera, new float2(0, 5), new float2(200, 100)));
            Assert.AreEqual(new float2(200, 100), ColliderOverlay.ToPanel(camera, new float2(20, -5), new float2(200, 100)));
        }
    }
}
