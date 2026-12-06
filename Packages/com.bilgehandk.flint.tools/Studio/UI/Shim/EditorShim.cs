// The editor types the Studio windows are written with, for the application, which has no Unity editor. Each does only
// what those windows ask of it.
#if !UNITY_EDITOR
using System;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace Flint.Studio
{
    /// <summary>A page of the application, standing where the editor has a window.</summary>
    public abstract class EditorWindow : ScriptableObject
    {
        internal static Func<Type, EditorWindow> Opener;

        /// <summary>What the page shows.</summary>
        public VisualElement rootVisualElement { get; } = new VisualElement();
        /// <summary>The name of the page.</summary>
        public GUIContent titleContent { get; set; } = new GUIContent();
        /// <summary>Kept for the windows; the application sizes its pages itself.</summary>
        public Vector2 minSize { get; set; }
        /// <summary>Whether leaving would lose work.</summary>
        public bool hasUnsavedChanges { get; protected set; }
        /// <summary>What to say about that work.</summary>
        public string saveChangesMessage { get; protected set; }

        /// <summary>Saves the unsaved work.</summary>
        public virtual void SaveChanges() => hasUnsavedChanges = false;
        /// <summary>Forgets the unsaved work.</summary>
        public virtual void DiscardChanges() => hasUnsavedChanges = false;
        /// <summary>Runs a command of <see cref="StudioShortcuts"/>, and says whether the page knows it.</summary>
        internal virtual bool Shortcut(string command) => false;

        /// <summary>Opens or brings forward the page of this kind.</summary>
        protected static T GetWindow<T>() where T : EditorWindow => (T)Opener(typeof(T));
    }

    internal sealed class ToolbarButton : Button
    {
        public ToolbarButton() => AddToClassList("unity-toolbar-button");
        public ToolbarButton(Action clicked) : base(clicked) => AddToClassList("unity-toolbar-button");
    }

    internal sealed class ToolbarToggle : Toggle
    {
        public ToolbarToggle() => AddToClassList("unity-toolbar-toggle");
    }

    internal sealed class ToolbarSearchField : TextField
    {
        public ToolbarSearchField() => AddToClassList("search-field");

        public string placeholderText
        {
            get => textEdition.placeholder;
            set => textEdition.placeholder = value;
        }
    }

    internal sealed class ColorField : ColorInput
    {
        public ColorField(string label) : base(label) { }
    }

    /// <summary>Any combination of some names, each with a box of its own.</summary>
    internal sealed class MaskField : BaseField<int>
    {
        private readonly VisualElement boxes;

        public MaskField(string label, System.Collections.Generic.List<string> choices, int mask) : base(label, new VisualElement())
        {
            boxes = this.Q(className: inputUssClassName);
            boxes.style.flexWrap = Wrap.Wrap;
            boxes.style.flexDirection = FlexDirection.Row;
            for (var i = 0; i < choices.Count; i++)
            {
                var bit = 1 << i;
                var box = new Toggle { text = choices[i] };
                box.RegisterValueChangedCallback(e =>
                {
                    e.StopPropagation();
                    value = e.newValue ? value | bit : value & ~bit;
                });
                boxes.Add(box);
            }

            SetValueWithoutNotify(mask);
        }

        public override void SetValueWithoutNotify(int newValue)
        {
            base.SetValueWithoutNotify(newValue);
            if (boxes == null) return;
            var i = 0;
            foreach (var child in boxes.Children()) ((Toggle)child).SetValueWithoutNotify((newValue & 1 << i++) != 0);
        }

        protected override void UpdateMixedValueContent()
        {
            foreach (var child in boxes.Children()) ((Toggle)child).showMixedValue = showMixedValue;
        }
    }

    internal sealed class GenericMenu
    {
        /// <summary>The element menus open over.</summary>
        internal static VisualElement Surface;

        // At least as high as the application draws them.
        private const float ItemHeight = 32, SeparatorHeight = 10, Frame = 12;

        private readonly GenericDropdownMenu menu = new GenericDropdownMenu();
        private float height = Frame;

        public void AddItem(GUIContent content, bool on, Action chosen)
        {
            menu.AddItem(content.text, on, chosen);
            height += ItemHeight;
        }

        public void AddDisabledItem(GUIContent content)
        {
            menu.AddDisabledItem(content.text, false);
            height += ItemHeight;
        }

        public void AddSeparator(string path)
        {
            menu.AddSeparator(path);
            height += SeparatorHeight;
        }

        // A player's menu opened near the foot of the window is squeezed into the room below the pointer and scrolls
        // there, so it is opened high enough for all of it.
        public void DropDown(Rect at)
        {
            var lowest = Surface.panel.visualTree.layout.height - height;
            at.y = Mathf.Max(0, Mathf.Min(at.y, lowest - at.height));
            menu.DropDown(at, Surface, false);
        }
    }

    internal static class ObjectNames
    {
        public static string NicifyVariableName(string name)
        {
            var nice = new StringBuilder(name.Length + 4);
            for (var i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])) nice.Append(' ');
                nice.Append(i == 0 ? char.ToUpperInvariant(name[i]) : name[i]);
            }

            return nice.ToString();
        }
    }
}
#endif
