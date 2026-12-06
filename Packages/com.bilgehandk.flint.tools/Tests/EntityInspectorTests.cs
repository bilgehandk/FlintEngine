using System;
using Flint.Host;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Flint.Tools.Tests
{
    public sealed class EntityInspectorTests
    {
        private sealed class Canvas : EditorWindow
        {
            public Editor Inspector;
            public Rect Last;

            private void OnGUI()
            {
                if (Inspector == null) return;
                Inspector.OnInspectorGUI();
                if (Event.current.type == EventType.Repaint) Last = GUILayoutUtility.GetLastRect();
            }
        }

        private GameObject holder;
        private FlintEntity entity;
        private Canvas window;
        private Editor editor;

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            holder = new GameObject("Hero");
            entity = holder.AddComponent<FlintEntity>();
            editor = Editor.CreateEditor(entity);
            window = ScriptableObject.CreateInstance<Canvas>();
            window.Inspector = editor;
            window.ShowUtility();
            window.position = new Rect(0, 0, 400, 800);
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null) window.Close();
            if (editor != null) Object.DestroyImmediate(editor);
            if (holder != null) Object.DestroyImmediate(holder);
        }

        private void Paint()
        {
            window.SendEvent(new Event { type = EventType.Layout });
            window.SendEvent(new Event { type = EventType.Repaint });
        }

        [Test]
        public void TheInspectorShowsScripts_AlsoOneThatIsGone_AndChangesNothingByItself()
        {
            var script = (DraggedScript)FlintAuthoring.AddScript(entity, typeof(DraggedScript));
            script.speed = 7;
            entity.behaviours.Add(null);

            Paint();

            Assert.AreEqual(2, entity.behaviours.Count);
            Assert.AreEqual(7, ((DraggedScript)entity.behaviours[0]).speed);
        }

        [Test]
        public void AScriptDraggedOntoTheButton_IsAdded()
        {
            var asset = Array.Find(MonoImporter.GetAllRuntimeMonoScripts(), s => s != null && s.name == nameof(DraggedScript))
                        ?? AssetDatabase.LoadAssetAtPath<MonoScript>("Packages/com.bilgehandk.flint.tools/Tests/DraggedScript.cs");
            Assert.AreEqual(typeof(DraggedScript), asset.GetClass());
            Paint();
            var area = window.Last;
            DragAndDrop.PrepareStartDrag();
            DragAndDrop.objectReferences = new Object[] { asset };

            window.SendEvent(new Event { type = EventType.DragUpdated, mousePosition = area.center });
            Assert.IsEmpty(entity.behaviours, "nothing before it is let go");
            window.SendEvent(new Event { type = EventType.DragPerform, mousePosition = area.center });

            Assert.AreEqual(1, entity.behaviours.Count);
            Assert.IsInstanceOf<DraggedScript>(entity.behaviours[0]);
        }

        [Test]
        public void CompileOnSave_IsSwitchedFromTheMenu()
        {
            var before = ContentAutoCompile.Enabled;
            try
            {
                Assert.IsTrue(EditorApplication.ExecuteMenuItem("Flint/Compile Content On Save"));
                Assert.AreEqual(!before, ContentAutoCompile.Enabled);
            }
            finally
            {
                ContentAutoCompile.Enabled = before;
            }
        }
    }
}
