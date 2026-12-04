#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Flint.Core;
using TMPro;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Flint.Tools
{
    /// <summary>
    /// Turns a Canvas designed with Unity's UI into a <see cref="UiScreen"/>, which the game draws without any of its
    /// game objects, and into a class that names its widgets. What Flint cannot draw stops the bake with the name of the
    /// object.
    /// </summary>
    public static partial class UiBaker
    {
        // Line height of a font of size one, close to what Unity's fonts use.
        private const float LineHeightPerSize = 1.2f;
        private const string BuiltinSprites = "Resources/unity_builtin_extra";

        private static readonly Regex Markup = new Regex("<[^<>]+>");

        /// <summary>Bakes a canvas. Throws <see cref="FlintAssetException"/> for anything that cannot be drawn.</summary>
        public static UiScreen Bake(Canvas canvas)
        {
            if (canvas == null) throw new ArgumentNullException(nameof(canvas));
            var scaler = Scaler(canvas, out var pixelsPerUnit);
            var found = new List<RectTransform>();
            var parents = new List<int>();
            var scrollbars = new HashSet<GameObject>();
            foreach (var area in canvas.GetComponentsInChildren<ScrollRect>(true))
            {
                if (area.horizontalScrollbar != null) scrollbars.Add(area.horizontalScrollbar.gameObject);
                if (area.verticalScrollbar != null) scrollbars.Add(area.verticalScrollbar.gameObject);
            }

            Gather(canvas.transform, -1, found, parents, scrollbars);
            var indices = new Dictionary<GameObject, int>(found.Count);
            for (var i = 0; i < found.Count; i++) indices.Add(found[i].gameObject, i);

            var nodes = new UiNode[found.Count];
            for (var i = 0; i < nodes.Length; i++)
            {
                var item = found[i];
                try
                {
                    nodes[i] = Read(item, parents[i], indices, scrollbars.Contains(item.gameObject), pixelsPerUnit);
                }
                catch (FlintAssetException exception)
                {
                    throw new FlintAssetException($"{canvas.name}: '{item.name}' {exception.Message}", exception);
                }
            }

            try
            {
                return new UiScreen(nodes, scaler);
            }
            catch (ArgumentException exception)
            {
                throw new FlintAssetException($"{canvas.name}: {exception.Message}", exception);
            }
        }

        /// <summary>
        /// Bakes a canvas into a screen file and, when <paramref name="classPath"/> is given, writes the class that names
        /// its widgets; the class is named after the file.
        /// </summary>
        public static void BakeFiles(Canvas canvas, string screenPath, string classPath = null, string classNamespace = "Game")
        {
            if (string.IsNullOrEmpty(screenPath)) throw new ArgumentException("The screen needs a file.", nameof(screenPath));
            var screen = Bake(canvas);
            var code = classPath == null ? null : GenerateClass(screen, Path.GetFileNameWithoutExtension(classPath), classNamespace);
            Write(screenPath, screen.ToBytes());
            if (code != null) Write(classPath, Encoding.UTF8.GetBytes(code));
        }

        private static void Write(string path, byte[] bytes)
        {
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            // Left alone when nothing changed, so that nothing is imported or compiled again.
            if (File.Exists(path) && ((ReadOnlySpan<byte>)File.ReadAllBytes(path)).SequenceEqual(bytes)) return;
            File.WriteAllBytes(path, bytes);
        }

        [MenuItem("GameObject/Flint/Bake UI Screen", false, 12)]
        private static void BakeSelected()
        {
            var canvas = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<Canvas>() : null;
            if (canvas == null)
            {
                EditorUtility.DisplayDialog("Flint", "Select a Canvas first.", "OK");
                return;
            }

            var name = Identifier(canvas.name) + "Ui";
            var classPath = EditorUtility.SaveFilePanelInProject("The class of the screen", name, "cs", "Where the class goes");
            if (string.IsNullOrEmpty(classPath)) return;
            var screenPath = "Assets/StreamingAssets/Flint/" + canvas.name.ToLowerInvariant().Replace(' ', '-') + ".screen.bytes";
            BakeFiles(canvas, screenPath, classPath);
            AssetDatabase.Refresh();
            Debug.Log($"Flint: baked {canvas.name} into {screenPath} and {classPath}.");
        }

        private static UiScaler Scaler(Canvas canvas, out float pixelsPerUnit)
        {
            pixelsPerUnit = 100;
            if (!canvas.TryGetComponent(out CanvasScaler scaler)) return new UiScaler { Mode = UiScaleMode.ConstantPixelSize, ConstantFactor = 1 };
            pixelsPerUnit = scaler.referencePixelsPerUnit;
            if (scaler.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize)
                return new UiScaler { Mode = UiScaleMode.ConstantPixelSize, ConstantFactor = scaler.scaleFactor };
            if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize)
                throw new FlintAssetException($"{canvas.name}: the scale mode {scaler.uiScaleMode} is not supported.");
            return new UiScaler
            {
                Reference = scaler.referenceResolution,
                Match = scaler.matchWidthOrHeight,
                Mode = scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.Expand ? UiScaleMode.Expand
                    : scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.Shrink ? UiScaleMode.Shrink
                    : UiScaleMode.MatchWidthOrHeight,
            };
        }

        // The objects of the canvas in tree order. A scrollbar stays in the tree, hidden and without its insides.
        private static void Gather(Transform from, int parent, List<RectTransform> found, List<int> parents, HashSet<GameObject> scrollbars)
        {
            foreach (Transform child in from)
            {
                if (!(child is RectTransform rect)) throw new FlintAssetException($"'{child.name}' has no RectTransform.");
                var index = found.Count;
                found.Add(rect);
                parents.Add(parent);
                if (!scrollbars.Contains(child.gameObject)) Gather(child, index, found, parents, scrollbars);
            }
        }

        private static UiNode Read(RectTransform item, int parent, Dictionary<GameObject, int> indices, bool scrollbar, float pixelsPerUnit)
        {
            var node = UiNode.Create(item.name, UiNodeKind.Group);
            node.Parent = parent;
            node.Hidden = !item.gameObject.activeSelf || scrollbar;
            if (Quaternion.Angle(item.localRotation, Quaternion.identity) > 0.01f) throw Refusal("is rotated");
            if (((Vector2)item.localScale - Vector2.one).sqrMagnitude > 1e-6f) throw Refusal("is scaled");
            node.Rect = new UiRect
            {
                AnchorMin = item.anchorMin,
                AnchorMax = item.anchorMax,
                Pivot = item.pivot,
                Position = item.anchoredPosition,
                Size = item.sizeDelta,
            };
            if (scrollbar) return node;

            foreach (var component in item.GetComponents<Component>())
            {
                if (component == null) throw Refusal("has a script that is missing");
                switch (component)
                {
                    case RectTransform _:
                    case CanvasRenderer _:
                        break;
                    case Image image:
                        Picture(ref node, image, pixelsPerUnit);
                        break;
                    case Text text:
                        if (text.supportRichText && Markup.IsMatch(text.text)) throw Refusal("uses rich text");
                        Words(ref node, text.text, text.fontSize, (UiAnchor)(int)text.alignment, text.color, text.raycastTarget,
                            text.enabled, text.preferredWidth, text.preferredHeight);
                        break;
                    case TMP_Text text:
                        if (text.richText && Markup.IsMatch(text.text)) throw Refusal("uses rich text");
                        Words(ref node, text.text, text.fontSize, Anchor(text), text.color, text.raycastTarget, text.enabled,
                            text.preferredWidth, text.preferredHeight);
                        break;
                    case Button button:
                        node.Kind = UiNodeKind.Button;
                        Selectable(ref node, button, indices);
                        break;
                    case Toggle toggle:
                        if (toggle.group != null) throw Refusal("is in a ToggleGroup");
                        node.Kind = UiNodeKind.Toggle;
                        Selectable(ref node, toggle, indices);
                        node.Value = toggle.isOn ? 1 : 0;
                        node.Mark = Part(toggle.graphic != null ? toggle.graphic.transform : null, indices);
                        break;
                    case Slider slider:
                        node.Kind = UiNodeKind.Slider;
                        Selectable(ref node, slider, indices);
                        node.Minimum = slider.minValue;
                        node.Maximum = slider.maxValue;
                        node.Whole = slider.wholeNumbers;
                        node.Value = slider.value;
                        node.Axis = slider.direction == Slider.Direction.LeftToRight || slider.direction == Slider.Direction.RightToLeft
                            ? UiAxis.Horizontal : UiAxis.Vertical;
                        node.Reversed = slider.direction == Slider.Direction.RightToLeft || slider.direction == Slider.Direction.TopToBottom;
                        node.Mark = Part(slider.fillRect, indices);
                        node.Handle = Part(slider.handleRect, indices);
                        break;
                    case ScrollRect area:
                        if (area.content == null) throw Refusal("is a ScrollRect without content");
                        node.Kind = UiNodeKind.Scroll;
                        node.Mark = Part(area.content, indices);
                        node.Axis = Direction(area);
                        break;
                    case HorizontalOrVerticalLayoutGroup group:
                        Line(ref node, group);
                        break;
                    case GridLayoutGroup grid:
                        Grid(ref node, grid);
                        break;
                    case LayoutElement element:
                        if (!element.enabled) break;
                        node.Size.Ignored = element.ignoreLayout;
                        node.Size.Min = new float2(element.minWidth, element.minHeight);
                        node.Size.Preferred = new float2(element.preferredWidth, element.preferredHeight);
                        node.Size.Flexible = new float2(element.flexibleWidth, element.flexibleHeight);
                        break;
                    case ContentSizeFitter fitter:
                        if (item.GetComponent<LayoutGroup>() == null) throw Refusal("has a ContentSizeFitter without a layout group");
                        if (fitter.horizontalFit == ContentSizeFitter.FitMode.MinSize || fitter.verticalFit == ContentSizeFitter.FitMode.MinSize)
                            throw Refusal("fits its minimum size; only the preferred size is supported");
                        node.FitWidth = fitter.horizontalFit == ContentSizeFitter.FitMode.PreferredSize;
                        node.FitHeight = fitter.verticalFit == ContentSizeFitter.FitMode.PreferredSize;
                        break;
                    case Mask _:
                    case RectMask2D _:
                        if (!IsWindow(item)) throw Refusal($"has a {component.GetType().Name} outside a ScrollRect");
                        break;
                    default:
                        throw Refusal($"has a {component.GetType().Name}, which is not supported");
                }
            }

            if (item.TryGetComponent(out Mask mask) && !mask.showMaskGraphic) node.Sprite = null;
            node.CoversScreen = parent < 0 && node.Sprite != null && item.anchorMin == Vector2.zero && item.anchorMax == Vector2.one
                                && item.sizeDelta == Vector2.zero && item.anchoredPosition == Vector2.zero;
            return node;
        }

        private static FlintAssetException Refusal(string what) => new FlintAssetException(what + ".");

        private static void Picture(ref UiNode node, Image image, float pixelsPerUnit)
        {
            if (!image.enabled) return;
            if (image.type != Image.Type.Simple && image.type != Image.Type.Sliced)
                throw Refusal($"is a {image.type} image; only Simple and Sliced are supported");
            node.Color = Pack(image.color);
            node.Blocks = image.raycastTarget;
            node.Size.Natural = math.max(node.Size.Natural, new float2(image.preferredWidth, image.preferredHeight));
            var sprite = image.sprite;
            // Unity's own skin is not in the atlas; the default controls become plain rectangles.
            if (sprite == null || AssetDatabase.GetAssetPath(sprite) == BuiltinSprites)
            {
                node.Sprite = string.Empty;
                return;
            }

            node.Sprite = sprite.name;
            node.KeepAspect = image.type == Image.Type.Simple && image.preserveAspect;
            if (image.type != Image.Type.Sliced || sprite.border == Vector4.zero) return;
            if (!image.fillCenter) throw Refusal("is a sliced image without its center");
            node.Border = (float4)sprite.border / sprite.pixelsPerUnit;
            node.SliceScale = pixelsPerUnit / math.max(image.pixelsPerUnitMultiplier, 0.01f);
        }

        private static void Words(ref UiNode node, string text, float size, UiAnchor anchor, Color color, bool blocks, bool shown,
            float width, float height)
        {
            if (!shown) return;
            node.Kind = UiNodeKind.Text;
            node.Text = text ?? string.Empty;
            node.TextHeight = size * LineHeightPerSize;
            node.TextAnchor = anchor;
            node.Color = Pack(color);
            node.Blocks = blocks;
            node.Size.Natural = new float2(width, height);
        }

        private static UiAnchor Anchor(TMP_Text text)
        {
            var across = text.horizontalAlignment == HorizontalAlignmentOptions.Left ? 0
                : text.horizontalAlignment == HorizontalAlignmentOptions.Right ? 2 : 1;
            var down = text.verticalAlignment == VerticalAlignmentOptions.Top ? 0
                : text.verticalAlignment == VerticalAlignmentOptions.Bottom ? 2 : 1;
            return (UiAnchor)(down * 3 + across);
        }

        private static void Selectable(ref UiNode node, Selectable widget, Dictionary<GameObject, int> indices)
        {
            node.Blocks = true;
            node.Inactive = !widget.interactable;
            var graphic = widget.targetGraphic;
            node.Target = Part(graphic != null ? graphic.transform : null, indices);
            if (widget.transition == UnityEngine.UI.Selectable.Transition.ColorTint)
            {
                var colors = widget.colors;
                node.Normal = Pack(colors.normalColor * colors.colorMultiplier);
                node.Hover = Pack(colors.highlightedColor * colors.colorMultiplier);
                node.Pressed = Pack(colors.pressedColor * colors.colorMultiplier);
                node.Disabled = Pack(colors.disabledColor * colors.colorMultiplier);
            }
            else if (widget.transition == UnityEngine.UI.Selectable.Transition.None)
            {
                node.Normal = node.Hover = node.Pressed = node.Disabled = uint.MaxValue;
            }
            else
            {
                throw Refusal($"uses the {widget.transition} transition; only ColorTint and None are supported");
            }
        }

        // The node of a part of a widget; none when there is no part, or when it is the widget's own object.
        private static int Part(Transform part, Dictionary<GameObject, int> indices) =>
            part != null && indices.TryGetValue(part.gameObject, out var index) ? index : -1;

        private static UiAxis Direction(ScrollRect area)
        {
            if (area.horizontal != area.vertical) return area.horizontal ? UiAxis.Horizontal : UiAxis.Vertical;
            // Both are ticked by default; content as wide as its window can only move up and down.
            var content = area.content;
            return content.anchorMin.x != content.anchorMax.x || content.anchorMin.y == content.anchorMax.y
                ? UiAxis.Vertical : UiAxis.Horizontal;
        }

        private static bool IsWindow(RectTransform item)
        {
            if (item.TryGetComponent(out ScrollRect _)) return true;
            var area = item.GetComponentInParent<ScrollRect>(true);
            return area != null && area.content != null && area.content.parent == item;
        }

        private static void Padding(ref UiNode node, LayoutGroup group)
        {
            var padding = group.padding;
            node.Group.Padding = new float4(padding.left, padding.right, padding.top, padding.bottom);
            node.Group.Alignment = (UiAnchor)(int)group.childAlignment;
        }

        private static void Line(ref UiNode node, HorizontalOrVerticalLayoutGroup group)
        {
            if (!group.enabled) return;
            if (group.reverseArrangement) throw Refusal("arranges in reverse order");
            if (group.childScaleWidth || group.childScaleHeight) throw Refusal("uses child scale");
            Padding(ref node, group);
            node.Group.Kind = group is HorizontalLayoutGroup ? UiGroupKind.Horizontal : UiGroupKind.Vertical;
            node.Group.Spacing = group.spacing;
            node.Group.ControlWidth = group.childControlWidth;
            node.Group.ControlHeight = group.childControlHeight;
            node.Group.ExpandWidth = group.childForceExpandWidth;
            node.Group.ExpandHeight = group.childForceExpandHeight;
        }

        private static void Grid(ref UiNode node, GridLayoutGroup grid)
        {
            if (!grid.enabled) return;
            if (grid.startCorner != GridLayoutGroup.Corner.UpperLeft || grid.startAxis != GridLayoutGroup.Axis.Horizontal)
                throw Refusal("fills its grid from another corner or downwards; only rows from the upper left are supported");
            Padding(ref node, grid);
            node.Group.Kind = UiGroupKind.Grid;
            node.Group.Spacing = grid.spacing;
            node.Group.Cell = grid.cellSize;
            node.Group.Constraint = (UiGridConstraint)(int)grid.constraint;
            node.Group.Count = grid.constraintCount;
        }

        private static uint Pack(Color color)
        {
            Color32 bytes = color;
            return (uint)(bytes.r | bytes.g << 8 | bytes.b << 16 | bytes.a << 24);
        }
    }
}
#endif
