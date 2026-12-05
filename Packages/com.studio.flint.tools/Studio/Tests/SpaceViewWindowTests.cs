using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Flint.Core3D;
using NUnit.Framework;
using UnityEditor.UIElements;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    // The 3D scene view of the real window, driven like a user would. Needs a graphics device.
    public sealed class SpaceViewWindowTests
    {
        private const string Scene = "Temp/FlintStudioSpace.scene.json";
        private const string Text = "{\n  \"format\": \"flint.scene\",\n  \"version\": 1,\n  \"entities\": [\n"
            + "    {\"name\": \"ruby\", \"components\": {\"flint3d.position\": {\"Value\": [-1.5, 0, 0]}, \"flint3d.mesh\": {\"Mesh\": \"jewel3d-ruby\"}}},\n"
            + "    {\"name\": \"topaz\", \"components\": {\"flint3d.position\": {\"Value\": [1.5, 0, 0]}, \"flint3d.mesh\": {\"Mesh\": \"jewel3d-topaz\"}}},\n"
            + "    {\"name\": \"lost\", \"components\": {\"flint3d.position\": {\"Value\": [0, 0, 2]}, \"flint3d.mesh\": {\"Mesh\": \"nowhere\"}}}\n  ]\n}\n";

        private StudioWindow window;

        private IEnumerator Open(string text = Text)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            File.WriteAllText(Scene, text);
            window = ScriptableObject.CreateInstance<StudioWindow>();
            typeof(StudioWindow).GetField("scenePath", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(window, Scene);
            window.position = new Rect(10, 10, 1200, 700);
            window.Show();
            for (var i = 0; i < 20 && (window.Session == null || float.IsNaN(View.contentRect.width) || View.contentRect.width < 2); i++) yield return null;
            for (var i = 0; i < 5; i++) yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null)
            {
                window.DiscardChanges();
                while (window.Session != null && window.Session.CanUndo) window.Session.Undo();
                window.Close();
                window = null;
            }

            File.Delete(Scene);
            File.Delete(StudioSession.TilesPathOf(Scene));
            File.Delete(StudioSession.TimelinePathOf(Scene));
        }

        private SceneViewPanel View => (SceneViewPanel)typeof(StudioWindow).GetField("scene", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
        private string Status => ((Label)typeof(StudioWindow).GetField("status", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window)).text;
        private int Id(string name) => window.Session.Document.Entities.Single(e => e.Name == name).Id;
        private void Run(string command) => window.CreateCommands().Single(c => c.Name == command).Run();
        private float2 PanelSize => new float2(View.contentRect.width, View.contentRect.height);

        private SpaceEntity Read(string name)
        {
            Assert.IsTrue(SceneSpace.TryRead(window.Session.Document, Id(name), out var entity));
            return entity;
        }

        private float2 Local(float3 world)
        {
            Assert.IsTrue(Gizmo3D.TryProject(View.Space.Orbit.Camera, PanelSize, world, out var at));
            return at;
        }

        private Vector2 InWindow(float2 local) => View.worldBound.position + (Vector2)local;

        private void Mouse(EventType type, float2 local, int button = 0, EventModifiers modifiers = EventModifiers.None)
        {
            if (type == EventType.MouseDown) TestPointer.ReleaseButtons(window);
            window.SendEvent(new Event { type = type, mousePosition = InWindow(local), button = button, clickCount = 1, modifiers = modifiers });
        }

        private void Drag(float2 from, float2 to, int button = 0, EventModifiers modifiers = EventModifiers.None)
        {
            Mouse(EventType.MouseDown, from, button, modifiers);
            Mouse(EventType.MouseDrag, math.lerp(from, to, 0.5f), button, modifiers);
            Mouse(EventType.MouseDrag, to, button, modifiers);
            Mouse(EventType.MouseUp, to, button, modifiers);
        }

        private void Click(float2 at, EventModifiers modifiers = EventModifiers.None)
        {
            Mouse(EventType.MouseDown, at, 0, modifiers);
            Mouse(EventType.MouseUp, at, 0, modifiers);
        }

        // The colour the view shows at a point of the panel.
        private Color32 Seen(float2 local)
        {
            var target = (RenderTexture)View.Picture;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = previous;
            var uv = local / PanelSize;
            Color32 color = picture.GetPixel((int)(uv.x * target.width), (int)((1 - uv.y) * target.height));
            Object.DestroyImmediate(picture);
            return color;
        }

        private TimelinePanel Animator => (TimelinePanel)typeof(StudioWindow).GetField("timeline", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);

        private IEnumerator Animate(string name)
        {
            window.Session.Select(Id(name));
            window.Session.AddTimeline(Id(name));
            ((TabPanel)Animator.GetFirstAncestorOfType<TabPanel>()).Show(Animator);
            for (var i = 0; i < 5; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator TheGrid_LiesOnTheGround_AndWhatStandsInFrontHidesIt()
        {
            yield return Open();
            // Both on the line z = 0 of the grid: one point of bare ground, one covered by a gem.
            var bare = Local(new float3(3.5f, 0, 0));
            var covered = Local(new float3(-1.5f, 0, 0));
            var lit = Seen(bare);
            var gem = Seen(covered);

            View.Grid = false;
            View.Redraw();
            yield return null;

            Assert.Greater(lit.r, Seen(bare).r + 20, "the picture itself draws the grid");
            Assert.AreEqual(Seen(covered), gem, "the grid is not painted over the gem");
        }

        [UnityTest]
        public IEnumerator ThePicture_IsOpaque_SoThatNothingBehindThePanelShowsThrough()
        {
            yield return Open(Text.Replace("\"Mesh\": \"jewel3d-ruby\"}",
                "\"Mesh\": \"jewel3d-ruby\"}, \"flint3d.blob-shadow\": {\"Radius\": 1, \"Strength\": 0.5, \"Ground\": -0.6}"));

            var target = (RenderTexture)View.Picture;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = previous;
            var lowest = picture.GetPixels32().Min(pixel => pixel.a);
            Object.DestroyImmediate(picture);

            Assert.AreEqual(255, lowest);
        }

        [UnityTest]
        public IEnumerator TheAnimator_OffersTheTracksOfSpace_ForAnEntityThatIsThere()
        {
            yield return Open();

            yield return Animate("ruby");

            Assert.AreEqual(DisplayStyle.Flex, Animator.Q<TimelineLane>("lane-position.z").parent.resolvedStyle.display);
            Assert.AreEqual(DisplayStyle.Flex, Animator.Q<TimelineLane>("lane-scale.z").parent.resolvedStyle.display);
            Assert.AreEqual(DisplayStyle.None, Animator.Q<TimelineLane>("lane-alpha").parent.resolvedStyle.display);
        }

        [UnityTest]
        public IEnumerator ThePoseOfTheClip_IsShown_AndRecordingADragWritesKeys()
        {
            yield return Open();
            yield return Animate("ruby");
            var clip = Animator.Clip;
            window.Session.Timeline.SetKey(clip, Flint.Core.TimelineProperty.PositionZ, 0, -2);
            for (var i = 0; i < 5; i++) yield return null;
            var posed = new float3(-1.5f, 0, -2);

            var ruby = Seen(Local(posed));
            Assert.Greater(ruby.r, ruby.b + 30, $"drawn where the clip has it: {ruby}");
            // The pose is that of the selected entity's clip: a click that takes it out of the selection must hit it there.
            Click(Local(posed), EventModifiers.Shift);
            CollectionAssert.IsEmpty(window.Session.Selection, "and picked there");
            window.Session.Select(Id("ruby"));
            for (var i = 0; i < 3; i++) yield return null;

            Animator.Recording = true;
            Drag(Local(posed), Local(posed + new float3(1, 0, 0)));

            Assert.AreEqual(1, window.Session.Timeline.ValueAt(clip, Flint.Core.TimelineProperty.PositionX, 0), 0.1f);
            Assert.AreEqual(-2, window.Session.Timeline.ValueAt(clip, Flint.Core.TimelineProperty.PositionZ, 0), 0.1f);
            Assert.AreEqual(new float3(-1.5f, 0, 0), Read("ruby").Position, "the scene stays");
        }

        [UnityTest]
        public IEnumerator APrefabOfSpace_IsPlacedInTheSpaceView()
        {
            yield return Open();
            // Prefabs of a scene are those of its source folder.
            var path = window.Session.SavePrefab(Id("ruby"), "Assets/Game/Source");
            try
            {
                Run("View: 3D");
                Assert.IsFalse(View.ThreeD);

                window.PlacePrefab(path, float2.zero);

                Assert.IsTrue(View.ThreeD, "a prefab of space is looked at in space");
                Assert.AreEqual(1, window.Session.Selection.Count, Status);
                Assert.IsTrue(SceneSpace.TryRead(window.Session.Document, window.Session.Selection[0], out var read));
                Assert.AreEqual(0, read.Position.y);
            }
            finally
            {
                File.Delete(path);
                if (File.Exists(path + ".meta")) File.Delete(path + ".meta");
            }
        }

        [UnityTest]
        public IEnumerator ASceneInSpace_OpensInTheSpaceView_FramedAndDrawn()
        {
            yield return Open();

            Assert.IsTrue(View.ThreeD);
            var ruby = Seen(Local(new float3(-1.5f, 0, 0)));
            Assert.Greater(ruby.r, ruby.b + 30, $"the ruby is red: {ruby}");
            var topaz = Seen(Local(new float3(1.5f, 0, 0)));
            Assert.Greater(topaz.r + topaz.g, topaz.b * 2 + 60, $"the topaz is yellow: {topaz}");
            var empty = Seen(new float2(5, 5));
            Assert.AreEqual(new Color32(22, 24, 31, 255), empty);
            // Everything fits in the picture.
            foreach (var name in new[] { "ruby", "topaz", "lost" })
                Assert.IsTrue(math.all(Local(Read(name).Position) > 0 & Local(Read(name).Position) < PanelSize), name);
        }

        [UnityTest]
        public IEnumerator Clicking_SelectsWhatIsUnderThePointer_AlsoAnEntityWhoseMeshIsMissing()
        {
            yield return Open();

            Click(Local(new float3(-1.5f, 0, 0)));
            CollectionAssert.AreEqual(new[] { Id("ruby") }, window.Session.Selection);
            Click(Local(new float3(1.5f, 0, 0)), EventModifiers.Shift);
            CollectionAssert.AreEqual(new[] { Id("ruby"), Id("topaz") }, window.Session.Selection);
            Click(Local(new float3(0, 0, 2)));
            CollectionAssert.AreEqual(new[] { Id("lost") }, window.Session.Selection);
            Click(new float2(5, 5));
            CollectionAssert.IsEmpty(window.Session.Selection);
            Drag(new float2(3, 3), PanelSize - 3);
            Assert.AreEqual(3, window.Session.Selection.Count, "an area");
        }

        [UnityTest]
        public IEnumerator Dragging_MovesOverTheGround_AsOneUndoStep_AndUprightWithShift()
        {
            yield return Open();
            var start = new float3(-1.5f, 0, 0);

            Drag(Local(start), Local(start + new float3(0, 0, -1)));

            var moved = Read("ruby").Position;
            Assert.AreEqual(-1.5f, moved.x, 0.05f);
            Assert.AreEqual(0, moved.y);
            Assert.AreEqual(-1, moved.z, 0.05f);
            Assert.AreEqual(1.5f, Read("topaz").Position.x);
            window.Session.Undo();
            Assert.AreEqual(0, Read("ruby").Position.z);
        }

        [UnityTest]
        public IEnumerator TheHandles_MoveAlongAnAxis_TurnAboutTheUprightOneAndScale()
        {
            yield return Open();
            Click(Local(new float3(-1.5f, 0, 0)));
            Run("Tool: Move");
            GizmoArms Arms()
            {
                Assert.IsTrue(Gizmo3D.TryArms(View.Space.Orbit.Camera, PanelSize, Read("ruby").Position, out var arms));
                return arms;
            }

            var at = Arms();
            var tip = math.lerp(at.Center, at.Y, 0.9f);
            Drag(tip, tip + (at.Y - at.Center));
            var lifted = Read("ruby").Position;
            Assert.AreEqual(-1.5f, lifted.x);
            Assert.AreEqual(0, lifted.z);
            Assert.Greater(lifted.y, 0.2f);
            window.Session.Undo();

            Run("Tool: Rotate");
            at = Arms();
            var right = at.Center + new float2(Gizmo.Radius, 0);
            // A quarter of the way round, clockwise as seen from above.
            Drag(right, at.Center + new float2(0, Gizmo.Radius));
            var turned = math.mul(Read("ruby").Rotation, new float3(0, 0, 1));
            Assert.AreEqual(1, turned.x, 0.02f, turned.ToString());
            window.Session.Undo();

            Run("Tool: Scale");
            at = Arms();
            var end = math.lerp(at.Center, at.X, 0.9f);
            Drag(end, end + (at.X - at.Center));
            var size = Read("ruby").Scale;
            Assert.AreEqual(2, size.x, 0.1f);
            Assert.AreEqual(1, size.y);
            window.Session.Undo();
            at = Arms();
            Drag(at.Center, at.Center + new float2(Gizmo.Arm, -Gizmo.Arm));
            size = Read("ruby").Scale;
            Assert.AreEqual(size.x, size.z);
            Assert.Greater(size.x, 1.5f);
        }

        [UnityTest]
        public IEnumerator TheRightButtonOrbits_TheMiddleOnePans_TheWheelComesCloser_AndFFrames()
        {
            yield return Open();
            var before = View.Space.Orbit;
            var middle = PanelSize * 0.5f;

            Drag(middle, middle + new float2(80, 30), 1);
            Assert.AreNotEqual(before.Yaw, View.Space.Orbit.Yaw);
            Assert.Greater(View.Space.Orbit.Pitch, before.Pitch, "dragging down looks from higher up");
            Assert.AreEqual(before.Target, View.Space.Orbit.Target);

            Drag(middle, middle + new float2(80, 0), 2);
            Assert.AreNotEqual(before.Target, View.Space.Orbit.Target);

            window.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition = InWindow(middle), delta = new Vector2(0, -3) });
            Assert.Less(View.Space.Orbit.Distance, before.Distance);

            Click(new float2(5, 5));
            View.Frame(false);
            Assert.IsTrue(math.all(Local(new float3(1.5f, 0, 0)) > 0 & Local(new float3(1.5f, 0, 0)) < PanelSize));
            Assert.IsEmpty(window.Session.Selection);
            window.Session.Select(Id("topaz"));
            View.Frame(true);
            Assert.Less(math.distance(View.Space.Orbit.Target, new float3(1.5f, 0, 0)), 0.5f);
        }

        [UnityTest]
        public IEnumerator TheViewSwitches_AndFlatScenesStayFlat()
        {
            yield return Open("{\"format\": \"flint.scene\", \"version\": 1, \"entities\": [{\"name\": \"flat\", \"components\": {\"flint.position\": {}}}]}");
            Assert.IsFalse(View.ThreeD);

            Run("View: 3D");
            Assert.IsTrue(View.ThreeD);
            Run("Tool: Paint");
            Click(PanelSize * 0.5f);
            StringAssert.Contains("2D", Status);
            Run("View: 3D");
            Assert.IsFalse(View.ThreeD);
        }

        [UnityTest]
        public IEnumerator TheInspector_EditsPlaceTurnSizeAndMesh()
        {
            yield return Open();
            window.Session.Select(Id("ruby"));
            yield return null;
            var inspector = (InspectorPanel)typeof(StudioWindow).GetField("inspector", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
            FloatField Number(string tooltip) => inspector.Query<FloatField>().Where(f => f.tooltip == tooltip).First();

            Number("position z").value = 2.5f;
            Assert.AreEqual(new float3(-1.5f, 0, 2.5f), Read("ruby").Position);
            Number("turn y").value = 90;
            Assert.AreEqual(1, math.mul(Read("ruby").Rotation, new float3(0, 0, 1)).x, 1e-3f);
            Assert.AreEqual(90, Number("turn y").value, 0.01f);
            Number("turn x").value = 30;
            Assert.AreEqual(90, Number("turn y").value, 0.01f, "the other angles stay");
            Number("size y").value = 3;
            Assert.AreEqual(new float3(1, 3, 1), Read("ruby").Scale);

            var mesh = inspector.Q<DropdownField>("mesh-name");
            CollectionAssert.Contains(mesh.choices, "jewel3d-topaz");
            Assert.AreEqual("jewel3d-ruby", mesh.value);
            mesh.value = "jewel3d-topaz";
            Assert.AreEqual("jewel3d-topaz", Read("ruby").Mesh);
            mesh.value = "(none)";
            Assert.IsNull(Read("ruby").Mesh);
        }

        [UnityTest]
        public IEnumerator NewEntitiesAndModels_AppearWhereTheViewLooks_AndArrowsNudgeThem()
        {
            yield return Open("{\"format\": \"flint.scene\", \"version\": 1, \"entities\": []}");
            var model = AssetCatalog.Filter(AssetCatalog.Scan("Assets/Game/Source"), "jewel3d-ruby", AssetKind.Model).Single();

            var assets = (AssetsPanel)typeof(StudioWindow).GetField("assets", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
            assets.Choose(model);

            Assert.IsTrue(View.ThreeD, "a model is placed in space");
            var id = window.Session.Selection.Single();
            SceneSpace.TryRead(window.Session.Document, id, out var placed);
            Assert.AreEqual("jewel3d-ruby", placed.Mesh);
            Assert.AreEqual(0, placed.Position.y);
            Run("Add entity");
            SceneSpace.TryRead(window.Session.Document, window.Session.Selection.Single(), out var added);
            Assert.IsNull(added.Mesh);

            View.Focus();
            window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.UpArrow });
            SceneSpace.TryRead(window.Session.Document, window.Session.Selection.Single(), out var nudged);
            Assert.Greater(nudged.Position.z, added.Position.z);
            Assert.AreEqual(added.Position.y, nudged.Position.y);
        }
    }
}
