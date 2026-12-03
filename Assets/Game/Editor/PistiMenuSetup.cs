using Flint.Tools;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Editor
{
    /// <summary>
    /// The menu of Pisti is a uGUI Canvas saved as a prefab: open it, move things as in any Unity project, and bake it
    /// again with <b>Flint → Bake Pisti Menu</b>.
    /// </summary>
    public static class PistiMenuSetup
    {
        /// <summary>The designed menu.</summary>
        public const string PrefabPath = "Assets/Game/Pisti/PistiMenu.prefab";
        /// <summary>The baked screen the game loads.</summary>
        public const string ScreenPath = "Assets/StreamingAssets/Flint/pisti-menu.screen.bytes";
        /// <summary>The generated class with the widgets of the menu.</summary>
        public const string ClassPath = "Assets/Game/Pisti/PistiMenuUi.cs";

        private static readonly Color32 Gold = new Color32(255, 214, 90, 255);
        private static readonly Color32 Mint = new Color32(200, 220, 203, 255);
        private static readonly Color32 White = new Color32(255, 255, 255, 255);
        private static readonly Color32 Rest = new Color32(58, 63, 74, 255);
        private static readonly Color32 Hover = new Color32(214, 90, 36, 255);
        private static readonly Color32 Held = new Color32(160, 67, 26, 255);
        private static readonly Color32 Accent = new Color32(255, 140, 45, 255);
        private static readonly Color32 Panel = new Color32(26, 28, 34, 230);

        /// <summary>Bakes the prefab into the screen file and its class; makes the prefab first when it is missing.</summary>
        // snippet:ui-bake
        [MenuItem("Flint/Bake Pisti Menu")]
        public static void Bake()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) prefab = Create();
            UiBaker.BakeFiles(prefab.GetComponent<Canvas>(), ScreenPath, ClassPath, "Game.Pisti");
            AssetDatabase.Refresh();
        }
        // endsnippet

        // The first version of the design: 560 x 1000 design pixels that always fit on the screen.
        private static GameObject Create()
        {
            var root = new GameObject("PistiMenu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referenceResolution = new Vector2(560, 1000);
            var top = new Vector2(0.5f, 1);
            var middle = new Vector2(0.5f, 0.5f);
            Words(root.transform, "Title", "PİŞTİ", top, new Vector2(0, -160), new Vector2(540, 160), 134, Gold);
            Words(root.transform, "Hint", "Bir kartı masaya sürükle", top, new Vector2(0, -300), new Vector2(540, 60), 34, Mint);

            var play = Box(root.transform, "Play", middle, new Vector2(0, -20), new Vector2(440, 110), White);
            Tinted(play.gameObject.AddComponent<Button>(), play);
            Words(play.transform, "Label", "OYNA", middle, Vector2.zero, new Vector2(440, 110), 46, White);

            var sound = Box(root.transform, "Sound", middle, new Vector2(0, -160), new Vector2(440, 90), White);
            var toggle = sound.gameObject.AddComponent<Toggle>();
            Tinted(toggle, sound);
            var left = new Vector2(0, 0.5f);
            var socket = Box(sound.transform, "Box", left, new Vector2(45, 0), new Vector2(45, 45), Panel);
            var mark = Box(socket.transform, "Mark", middle, Vector2.zero, new Vector2(45, 45), Accent);
            toggle.graphic = mark;
            toggle.isOn = true;
            Words(sound.transform, "Label", "SES", middle, new Vector2(40, 0), new Vector2(300, 90), 38, White);

            Words(root.transform, "WinsLabel", "GALİBİYET", middle, new Vector2(-80, -300), new Vector2(340, 60), 42, White);
            Words(root.transform, "Wins", "0", middle, new Vector2(140, -300), new Vector2(140, 60), 42, White);

            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static Image Box(Transform parent, string name, Vector2 anchor, Vector2 at, Vector2 size, Color32 color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            Place((RectTransform)image.transform, parent, anchor, at, size);
            image.color = color;
            return image;
        }

        private static void Words(Transform parent, string name, string words, Vector2 anchor, Vector2 at, Vector2 size, int height,
            Color32 color)
        {
            var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            Place((RectTransform)text.transform, parent, anchor, at, size);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = words;
            text.fontSize = height;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
        }

        private static void Place(RectTransform rect, Transform parent, Vector2 anchor, Vector2 at, Vector2 size)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = at;
            rect.sizeDelta = size;
        }

        private static void Tinted(Selectable widget, Graphic graphic)
        {
            widget.targetGraphic = graphic;
            var colors = widget.colors;
            colors.normalColor = Rest;
            colors.highlightedColor = colors.selectedColor = Hover;
            colors.pressedColor = Held;
            widget.colors = colors;
        }
    }
}
