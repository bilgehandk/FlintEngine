using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Flint.Studio.Tests
{
    // The table editor window, driven like a user would. Needs a graphics device.
    public sealed class TableEditorWindowTests
    {
        private const string Folder = "Temp/FlintTableEditor";

        private TableEditorWindow window;

        private IEnumerator Open()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device; tools/test.sh playmode runs it with one.");
            Clean();
            Directory.CreateDirectory(Folder);
            window = ScriptableObject.CreateInstance<TableEditorWindow>();
            typeof(TableEditorWindow).BaseType.GetField("folder", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(window, Folder);
            window.position = new Rect(10, 10, 1000, 600);
            window.Show();
            for (var i = 0; i < 5; i++) yield return null;
            window.New();
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null)
            {
                window.DiscardChanges();
                window.Close();
                window = null;
            }

            Clean();
        }

        private static void Clean()
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }

        private VisualElement Root => window.rootVisualElement;

        private void Click(string name)
        {
            var button = Root.Q<Button>(name);
            Assert.IsNotNull(button, name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private void AddColumn(string name, int type)
        {
            Root.Q<TextField>("new-column").value = name;
            Root.Q<DropdownField>("new-type").index = type;
            Click("add-column");
        }

        [UnityTest]
        public IEnumerator Columns_AndRows_AreAddedTypedAndSaved()
        {
            yield return Open();
            AddColumn("cost", 1);
            AddColumn("rare", 3);
            Click("add-row");
            yield return null;

            Root.Q<TextField>("cell-0-0").value = "fireball";
            Root.Q<TextField>("cell-0-1").value = "4";
            Root.Q<Toggle>("cell-0-2").value = true;
            yield return null;

            Assert.AreEqual("fireball", window.Document.Cell(0, 0));
            Assert.AreEqual("4", window.Document.Cell(0, 1));
            Assert.AreEqual("true", window.Document.Cell(0, 2));
            Assert.AreEqual(string.Empty, Root.Q<TextField>("new-column").value);
            StringAssert.Contains("1 rows · 3 columns", Root.Q<Label>("table-summary").text);
            Assert.IsTrue(window.hasUnsavedChanges);
            window.SaveChanges();
            StringAssert.Contains("fireball", File.ReadAllText(Folder + "/table.table.json"));
        }

        [UnityTest]
        public IEnumerator AValueThatDoesNotFit_IsRefused_AndTheCellGoesBack()
        {
            yield return Open();
            AddColumn("cost", 1);
            Click("add-row");
            yield return null;

            Root.Q<TextField>("cell-0-1").value = "many";
            yield return null;

            Assert.AreEqual("0", window.Document.Cell(0, 1));
            Assert.AreEqual("0", Root.Q<TextField>("cell-0-1").value);
            StringAssert.Contains("not a whole number", Root.Q<Label>(className: "status").text);
        }

        [UnityTest]
        public IEnumerator EditingACell_KeepsTheOtherFields()
        {
            yield return Open();
            AddColumn("cost", 1);
            Click("add-row");
            yield return null;
            var next = Root.Q<TextField>("cell-0-1");

            Root.Q<TextField>("cell-0-0").value = "a";

            Assert.AreSame(next, Root.Q<TextField>("cell-0-1"), "the grid was built again, which would drop the focus");
        }

        [UnityTest]
        public IEnumerator TheChosenRow_IsCopiedMovedAndDeleted_AndUndone()
        {
            yield return Open();
            Click("add-row");
            Click("add-row");
            window.Select(0, -1);
            Assert.IsTrue(Root.Q("row-0").ClassListContains("chosen"));

            Click("copy-row");
            Assert.AreEqual(3, window.Document.RowCount);
            Assert.AreEqual(1, window.Row);
            Click("row-down");
            Assert.AreEqual(2, window.Row);
            Click("row-up");
            Assert.AreEqual(1, window.Row);
            Click("delete-row");
            Assert.AreEqual(2, window.Document.RowCount);

            window.Document.Undo();
            Assert.AreEqual(3, window.Document.RowCount);
            Click("pick-2");
            Assert.AreEqual(2, window.Row);
        }

        [UnityTest]
        public IEnumerator TheChosenColumn_IsRenamedRetypedAndRemoved_ButNeverTheId()
        {
            yield return Open();
            AddColumn("cost", 1);
            Click("column-0");
            Assert.IsFalse(Root.Q<Button>("delete-column").enabledSelf);

            Click("column-1");
            Root.Q<TextField>("column-name").value = "price";
            Assert.AreEqual("price", window.Document.ColumnName(1));
            Root.Q<DropdownField>("column-type").index = 2;
            Assert.AreEqual(Flint.Core.ColumnType.Number, window.Document.TypeOf(1));
            Root.Q<TextField>("column-name").value = "id";
            Assert.AreEqual("price", window.Document.ColumnName(1), "two columns cannot share a name");

            Click("delete-column");
            Assert.AreEqual(1, window.Document.ColumnCount);
            Assert.AreEqual(-1, window.Column);
        }

        [UnityTest]
        public IEnumerator OpeningAFile_ShowsIt_AndForgetsTheChoice()
        {
            yield return Open();
            Click("add-row");
            window.SaveChanges();
            File.WriteAllText(Folder + "/cards.table.json", File.ReadAllText(Folder + "/table.table.json"));
            window.Select(0, 0);

            TableEditorWindow.OpenFile(Folder + "/cards.table.json");
            yield return null;

            Assert.AreEqual("cards.table.json", Root.Q<DropdownField>("file").value);
            Assert.AreEqual(-1, window.Row);
        }
    }
}
