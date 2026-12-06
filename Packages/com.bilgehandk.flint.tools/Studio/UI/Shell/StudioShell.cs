using System;
using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Flint.Studio
{
    /// <summary>
    /// What Flint Studio needs from where it runs: inside the Unity editor, or as an application of its own, which
    /// supplies <see cref="Host"/>.
    /// </summary>
    internal static class StudioShell
    {
        /// <summary>Seconds since the program started; it runs while nothing plays.</summary>
        public static double Now => Time.realtimeSinceStartupAsDouble;

        /// <summary>Saves every window that has unsaved work, and says whether all of it is on disk now.</summary>
        public static bool SaveUnsaved(System.Collections.Generic.IEnumerable<EditorWindow> windows)
        {
            var saved = true;
            foreach (var window in windows)
            {
                if (window.hasUnsavedChanges) window.SaveChanges();
                saved &= !window.hasUnsavedChanges;
            }

            return saved;
        }

#if UNITY_EDITOR
        /// <summary>The windows of the Studio that are open.</summary>
        public static System.Collections.Generic.IEnumerable<EditorWindow> Windows =>
            System.Linq.Enumerable.Where(Resources.FindObjectsOfTypeAll<EditorWindow>(), w => w.GetType().Namespace == "Flint.Studio");

        private const string StylePath = "Packages/com.bilgehandk.flint.tools/Studio/UI/Studio.uss";

        public static StyleSheet Style => AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
        public static float PixelsPerPoint => EditorGUIUtility.pixelsPerPoint;

        /// <summary>Raised once per editor frame.</summary>
        public static event Action Update
        {
            add => EditorApplication.update += Callback(value);
            remove => EditorApplication.update -= Callback(value);
        }

        // Bound to the same method of the same object, so that removing finds what adding added.
        private static EditorApplication.CallbackFunction Callback(Action action) => (EditorApplication.CallbackFunction)
            Delegate.CreateDelegate(typeof(EditorApplication.CallbackFunction), action.Target, action.Method);

        /// <summary>Asks a question and runs <paramref name="confirmed"/> if the answer is <paramref name="ok"/>.</summary>
        public static void Confirm(string title, string message, string ok, Action confirmed)
        {
            if (EditorUtility.DisplayDialog(title, message, ok, "Cancel")) confirmed();
        }

        /// <summary>Lets a PNG file be chosen.</summary>
        public static void PickPicture(Action<string> chosen)
        {
            var file = EditorUtility.OpenFilePanel("Import a picture", string.Empty, "png");
            if (!string.IsNullOrEmpty(file)) chosen(file);
        }

        /// <summary>Lets a sound or a piece of music be chosen.</summary>
        public static void PickSound(Action<string> chosen)
        {
            var file = EditorUtility.OpenFilePanelWithFilters("Add a sound or music", string.Empty,
                new[] { "Sound", AudioImport.Endings.Replace(".", string.Empty) });
            if (!string.IsNullOrEmpty(file)) chosen(file);
        }

        /// <summary>Tells Unity that files appeared in the project.</summary>
        public static void FilesAdded() => AssetDatabase.Refresh();

        /// <summary>The editor plays in Unity's own Game view; there is nothing to embed.</summary>
        public static IGameView PlayInView(string sceneFile, int width, int height) => null;
#else
        /// <summary>The running application.</summary>
        public static IStudioHost Host { get; set; }

        public static System.Collections.Generic.IEnumerable<EditorWindow> Windows => Host.Windows;
        public static StyleSheet Style => Host.Style;
        public static float PixelsPerPoint => Host.PixelsPerPoint;
        public static event Action Update
        {
            add => Host.Update += value;
            remove => Host.Update -= value;
        }

        public static void Confirm(string title, string message, string ok, Action confirmed) => Host.Confirm(title, message, ok, confirmed);
        public static void PickPicture(Action<string> chosen) => Host.PickFile("Import a picture", ".png", chosen);
        public static void PickSound(Action<string> chosen) => Host.PickFile("Add a sound or music", AudioImport.Endings, chosen);
        public static void FilesAdded() { }
        public static IGameView PlayInView(string sceneFile, int width, int height) => Host.PlayInView(sceneFile, width, height);
#endif
    }

    /// <summary>What the application offers the Studio windows.</summary>
    internal interface IStudioHost
    {
        StyleSheet Style { get; }
        System.Collections.Generic.IEnumerable<EditorWindow> Windows { get; }
        float PixelsPerPoint { get; }
        event Action Update;
        void Confirm(string title, string message, string ok, Action confirmed);
        void PickFile(string title, string ending, Action<string> chosen);
        /// <summary>Plays a compiled scene into a picture of the given size for the Game view.</summary>
        IGameView PlayInView(string sceneFile, int width, int height);
        /// <summary>Plays a compiled scene over the application until it is stopped.</summary>
        void Play(string sceneFile);
        /// <summary>Builds the game with Unity, for this computer, and starts it.</summary>
        void RunGame(string scene);
    }

    /// <summary>A scene being played into a texture, for the Game view of the Studio.</summary>
    public interface IGameView : IDisposable
    {
        /// <summary>What the game draws.</summary>
        UnityEngine.Texture Texture { get; }
        /// <summary>Draws at another size from now on.</summary>
        void Resize(int width, int height);
    }
}
