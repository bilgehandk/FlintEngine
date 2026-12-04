#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace Flint.Tools
{
    /// <summary>
    /// Compiles the game's content as soon as one of its sources is saved, so that a changed picture or file is there at
    /// the next Play. <b>Flint → Compile Content On Save</b> switches it off.
    /// </summary>
    public sealed class ContentAutoCompile : AssetPostprocessor
    {
        private const string Source = "Assets/Game/Source/";
        private const string Menu = "Flint/Compile Content On Save";
        private const string Key = "Flint.CompileOnSave";

        private static bool asked;

        /// <summary>Whether it happens; kept in the editor's preferences.</summary>
        public static bool Enabled
        {
            get => EditorPrefs.GetBool(Key, true);
            set => EditorPrefs.SetBool(Key, value);
        }

        /// <summary>Whether one of the changed assets is a source of the content.</summary>
        public static bool Wants(string[] paths)
        {
            foreach (var path in paths)
                if (path.StartsWith(Source, StringComparison.Ordinal) && !path.EndsWith(".meta", StringComparison.Ordinal))
                    return true;
            return false;
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            // Scripts that run Unity from a terminal compile when they mean to.
            if (Application.isBatchMode || asked || !Enabled) return;
            if (!Wants(imported) && !Wants(deleted) && !Wants(moved) && !Wants(movedFrom)) return;
            asked = true;
            EditorApplication.delayCall += Compile;
        }

        private static void Compile()
        {
            asked = false;
            try
            {
                ContentCompiler.CompileGame();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        [MenuItem(Menu)]
        private static void Toggle() => Enabled = !Enabled;

        [MenuItem(Menu, true)]
        private static bool Check()
        {
            UnityEditor.Menu.SetChecked(Menu, Enabled);
            return true;
        }
    }
}
#endif
