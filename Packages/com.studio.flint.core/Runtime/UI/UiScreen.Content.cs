using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <content>The binary form of a screen.</content>
    public sealed partial class UiScreen
    {
        // Three string lengths, the fixed integers and the numbers of a node.
        private const int SmallestNode = 200;

        /// <summary>Serializes the design of the screen; changes made while playing are not part of it.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.ScreenKind, writer =>
        {
            writer.Int32((int)Scaler.Mode);
            writer.Float2(Scaler.Reference);
            writer.Single(Scaler.Match);
            writer.Single(Scaler.ConstantFactor);
            writer.Int32(nodes.Length);
            for (var i = 0; i < nodes.Length; i++)
            {
                var node = nodes[i];
                // Sliders move the anchors of their parts while they are drawn.
                writer.String(node.Name);
                writer.String(node.Text);
                writer.Int32(node.Sprite == null ? 0 : 1);
                writer.String(node.Sprite ?? string.Empty);
                writer.Int32(node.Parent);
                writer.Int32((int)node.Kind);
                writer.Float2(node.Rect.AnchorMin);
                writer.Float2(node.Rect.AnchorMax);
                writer.Float2(node.Rect.Pivot);
                writer.Float2(node.Rect.Position);
                writer.Float2(node.Rect.Size);
                writer.Int32(Flags(node.Hidden, node.CoversScreen, node.Blocks, node.KeepAspect, node.Inactive, node.Whole,
                    node.Reversed, node.FitWidth, node.FitHeight, node.Size.Ignored, node.Group.ControlWidth,
                    node.Group.ControlHeight, node.Group.ExpandWidth, node.Group.ExpandHeight));
                writer.Int32(unchecked((int)node.Color));
                writer.Float2(node.Border.xy);
                writer.Float2(node.Border.zw);
                writer.Single(node.SliceScale);
                writer.Single(node.TextHeight);
                writer.Int32((int)node.TextAnchor);
                writer.Int32(node.Target);
                writer.Int32(unchecked((int)node.Normal));
                writer.Int32(unchecked((int)node.Hover));
                writer.Int32(unchecked((int)node.Pressed));
                writer.Int32(unchecked((int)node.Disabled));
                writer.Single(node.Value);
                writer.Single(node.Minimum);
                writer.Single(node.Maximum);
                writer.Int32(node.Mark);
                writer.Int32(node.Handle);
                writer.Int32((int)node.Axis);
                writer.Int32((int)node.Group.Kind);
                writer.Float2(node.Group.Padding.xy);
                writer.Float2(node.Group.Padding.zw);
                writer.Float2(node.Group.Spacing);
                writer.Int32((int)node.Group.Alignment);
                writer.Float2(node.Group.Cell);
                writer.Int32((int)node.Group.Constraint);
                writer.Int32(node.Group.Count);
                writer.Float2(node.Size.Min);
                writer.Float2(node.Size.Preferred);
                writer.Float2(node.Size.Flexible);
                writer.Float2(node.Size.Natural);
            }
        });

        /// <summary>Reads the binary form. Throws <see cref="FlintAssetException"/> for anything malformed.</summary>
        public static UiScreen Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.ScreenKind);
            var scaler = new UiScaler { Mode = (UiScaleMode)reader.Int32(), Reference = reader.Float2() };
            scaler.Match = reader.Single();
            scaler.ConstantFactor = reader.Single();
            var nodes = new UiNode[reader.Count("node", SmallestNode)];
            for (var i = 0; i < nodes.Length; i++)
            {
                var node = new UiNode { Name = reader.String(), Text = reader.String() };
                var pictured = reader.Int32() != 0;
                var sprite = reader.String();
                node.Sprite = pictured ? sprite : null;
                node.Parent = reader.Int32();
                node.Kind = (UiNodeKind)reader.Int32();
                node.Rect.AnchorMin = reader.Float2();
                node.Rect.AnchorMax = reader.Float2();
                node.Rect.Pivot = reader.Float2();
                node.Rect.Position = reader.Float2();
                node.Rect.Size = reader.Float2();
                var flags = reader.Int32();
                node.Hidden = (flags & 1) != 0;
                node.CoversScreen = (flags & 2) != 0;
                node.Blocks = (flags & 4) != 0;
                node.KeepAspect = (flags & 8) != 0;
                node.Inactive = (flags & 16) != 0;
                node.Whole = (flags & 32) != 0;
                node.Reversed = (flags & 64) != 0;
                node.FitWidth = (flags & 128) != 0;
                node.FitHeight = (flags & 256) != 0;
                node.Size.Ignored = (flags & 512) != 0;
                node.Group.ControlWidth = (flags & 1024) != 0;
                node.Group.ControlHeight = (flags & 2048) != 0;
                node.Group.ExpandWidth = (flags & 4096) != 0;
                node.Group.ExpandHeight = (flags & 8192) != 0;
                node.Color = unchecked((uint)reader.Int32());
                node.Border = new float4(reader.Float2(), reader.Float2());
                node.SliceScale = reader.Single();
                node.TextHeight = reader.Single();
                node.TextAnchor = (UiAnchor)reader.Int32();
                node.Target = reader.Int32();
                node.Normal = unchecked((uint)reader.Int32());
                node.Hover = unchecked((uint)reader.Int32());
                node.Pressed = unchecked((uint)reader.Int32());
                node.Disabled = unchecked((uint)reader.Int32());
                node.Value = reader.Single();
                node.Minimum = reader.Single();
                node.Maximum = reader.Single();
                node.Mark = reader.Int32();
                node.Handle = reader.Int32();
                node.Axis = (UiAxis)reader.Int32();
                node.Group.Kind = (UiGroupKind)reader.Int32();
                node.Group.Padding = new float4(reader.Float2(), reader.Float2());
                node.Group.Spacing = reader.Float2();
                node.Group.Alignment = (UiAnchor)reader.Int32();
                node.Group.Cell = reader.Float2();
                node.Group.Constraint = (UiGridConstraint)reader.Int32();
                node.Group.Count = reader.Int32();
                node.Size.Min = reader.Float2();
                node.Size.Preferred = reader.Float2();
                node.Size.Flexible = reader.Float2();
                node.Size.Natural = reader.Float2();
                nodes[i] = node;
            }

            reader.End();
            try
            {
                return new UiScreen(nodes, scaler);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException(exception.Message, exception);
            }
        }

        private static int Flags(params bool[] values)
        {
            var flags = 0;
            for (var i = 0; i < values.Length; i++)
                if (values[i]) flags |= 1 << i;
            return flags;
        }
    }
}
