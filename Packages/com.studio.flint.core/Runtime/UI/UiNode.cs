using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>What a node of a designed screen is.</summary>
    public enum UiNodeKind
    {
        /// <summary>Only holds other nodes.</summary>
        Group,
        /// <summary>A picture or a filled rectangle.</summary>
        Image,
        /// <summary>Text or a number.</summary>
        Text,
        /// <summary>Reports clicks.</summary>
        Button,
        /// <summary>Switches between 0 and 1.</summary>
        Toggle,
        /// <summary>A value the player drags between two bounds.</summary>
        Slider,
        /// <summary>Moves its content with a finger and cuts it to the content's parent.</summary>
        Scroll,
    }

    /// <summary>How a node arranges its children.</summary>
    public enum UiGroupKind
    {
        /// <summary>Every child places itself.</summary>
        None,
        /// <summary>Side by side.</summary>
        Horizontal,
        /// <summary>One below the other.</summary>
        Vertical,
        /// <summary>In cells of one size.</summary>
        Grid,
    }

    /// <summary>How the columns and rows of a grid are counted.</summary>
    public enum UiGridConstraint
    {
        /// <summary>As many columns as fit.</summary>
        Flexible,
        /// <summary>A fixed number of columns.</summary>
        Columns,
        /// <summary>A fixed number of rows.</summary>
        Rows,
    }

    /// <summary>The layout group of a node, with the fields and the meaning of Unity's layout groups.</summary>
    public struct UiGroup
    {
        /// <summary>The way children are arranged.</summary>
        public UiGroupKind Kind;
        /// <summary>Room kept free inside the node: left, right, top, bottom.</summary>
        public float4 Padding;
        /// <summary>Room between children; a horizontal or vertical group uses the value of its direction.</summary>
        public float2 Spacing;
        /// <summary>Where children sit when they do not fill the room.</summary>
        public UiAnchor Alignment;
        /// <summary>Whether the group sets the widths of its children.</summary>
        public bool ControlWidth;
        /// <summary>Whether the group sets the heights of its children.</summary>
        public bool ControlHeight;
        /// <summary>Whether children share spare width.</summary>
        public bool ExpandWidth;
        /// <summary>Whether children share spare height.</summary>
        public bool ExpandHeight;
        /// <summary>Size of a grid cell.</summary>
        public float2 Cell;
        /// <summary>How a grid counts its columns and rows.</summary>
        public UiGridConstraint Constraint;
        /// <summary>The fixed number of columns or rows.</summary>
        public int Count;
    }

    /// <summary>
    /// What a node asks of the layout group around it, like Unity's <c>LayoutElement</c>. A negative value leaves the
    /// choice to the node itself: its own group, or the size of its picture or text.
    /// </summary>
    public struct UiLayoutSize
    {
        /// <summary>The smallest size.</summary>
        public float2 Min;
        /// <summary>The size it would like.</summary>
        public float2 Preferred;
        /// <summary>Its share of spare room.</summary>
        public float2 Flexible;
        /// <summary>The size of its picture or text, used where <see cref="Preferred"/> is not set.</summary>
        public float2 Natural;
        /// <summary>Whether the group around it leaves it alone.</summary>
        public bool Ignored;
    }

    /// <summary>One node of a designed screen. Lengths are in design pixels.</summary>
    public struct UiNode
    {
        /// <summary>Name, for game code to find it.</summary>
        public string Name;
        /// <summary>The position of its parent, which comes before it, or -1 for the screen.</summary>
        public int Parent;
        /// <summary>What it is.</summary>
        public UiNodeKind Kind;
        /// <summary>Where it lies in its parent.</summary>
        public UiRect Rect;
        /// <summary>Whether it starts hidden.</summary>
        public bool Hidden;
        /// <summary>Whether a root covers the whole screen instead of the safe area.</summary>
        public bool CoversScreen;
        /// <summary>Whether it keeps the pointer from the game. Buttons, toggles and sliders always do.</summary>
        public bool Blocks;
        /// <summary>Tint of its picture or color of its text.</summary>
        public uint Color;
        /// <summary>Atlas sprite of its picture; empty for a plain rectangle, null for no picture.</summary>
        public string Sprite;
        /// <summary>Frame of a sliced picture: left, bottom, right, top in world units of the sprite; zero for a plain one.</summary>
        public float4 Border;
        /// <summary>Design pixels that a world unit of a sliced sprite is drawn as.</summary>
        public float SliceScale;
        /// <summary>Whether a picture keeps its proportions inside the rectangle.</summary>
        public bool KeepAspect;
        /// <summary>The text of a text node.</summary>
        public string Text;
        /// <summary>Line height of the text.</summary>
        public float TextHeight;
        /// <summary>Where the text sits: the nine places of its rectangle.</summary>
        public UiAnchor TextAnchor;
        /// <summary>The node whose picture shows the state of a button or toggle; itself when negative.</summary>
        public int Target;
        /// <summary>Tint over the target at rest.</summary>
        public uint Normal;
        /// <summary>Tint over the target while the pointer or the keys are on it.</summary>
        public uint Hover;
        /// <summary>Tint over the target while it is pressed.</summary>
        public uint Pressed;
        /// <summary>Tint over the target while it cannot be used.</summary>
        public uint Disabled;
        /// <summary>Whether it starts unusable.</summary>
        public bool Inactive;
        /// <summary>The starting value of a toggle or slider.</summary>
        public float Value;
        /// <summary>Lower bound of a slider.</summary>
        public float Minimum;
        /// <summary>Upper bound of a slider.</summary>
        public float Maximum;
        /// <summary>Whether a slider moves in whole numbers.</summary>
        public bool Whole;
        /// <summary>The check mark of a toggle, the fill of a slider or the content of a scroll area; negative for none.</summary>
        public int Mark;
        /// <summary>The handle of a slider; negative for none.</summary>
        public int Handle;
        /// <summary>The direction of a slider or scroll area.</summary>
        public UiAxis Axis;
        /// <summary>Whether a slider grows towards the left or the bottom.</summary>
        public bool Reversed;
        /// <summary>How it arranges its children.</summary>
        public UiGroup Group;
        /// <summary>What it asks of the group around it.</summary>
        public UiLayoutSize Size;
        /// <summary>Whether its width follows what its group needs.</summary>
        public bool FitWidth;
        /// <summary>Whether its height follows what its group needs.</summary>
        public bool FitHeight;

        /// <summary>A node with the usual values: white, shown, usable, a slider from 0 to 1.</summary>
        public static UiNode Create(string name, UiNodeKind kind) => new UiNode
        {
            Name = name,
            Kind = kind,
            Parent = -1,
            Rect = UiRect.Stretch,
            Axis = kind == UiNodeKind.Slider ? UiAxis.Horizontal : UiAxis.Vertical,
            Color = uint.MaxValue,
            Sprite = kind == UiNodeKind.Image || kind == UiNodeKind.Button ? string.Empty : null,
            Text = string.Empty,
            TextHeight = 20,
            TextAnchor = UiAnchor.Center,
            Target = -1,
            Mark = -1,
            Handle = -1,
            Normal = uint.MaxValue,
            Hover = 0xFFF5F5F5,
            Pressed = 0xFFC8C8C8,
            Disabled = 0x80C8C8C8,
            Maximum = 1,
            Size = new UiLayoutSize { Min = -1, Preferred = -1, Flexible = -1 },
        };
    }
}
