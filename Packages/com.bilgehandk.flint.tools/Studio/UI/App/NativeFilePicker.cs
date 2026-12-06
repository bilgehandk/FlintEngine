using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Flint.Studio
{
    /// <summary>
    /// The file dialog of the operating system, for the standalone application: Finder's own on macOS. Where there is
    /// none the application shows its own <see cref="FileChooser"/>.
    /// </summary>
    internal static class NativeFilePicker
    {
        /// <summary>The AppleScript that asks for a file with one of the endings; the endings are given without dots.</summary>
        internal static string Script(string title, string endings)
        {
            var kinds = endings.Split(',').Select(e => e.Trim().TrimStart('.')).Where(e => e.Length > 0).ToList();
            var types = kinds.Count == 0 ? string.Empty : " of type {" + string.Join(", ", kinds.Select(k => "\"" + Escape(k) + "\"")) + "}";
            return $"POSIX path of (choose file with prompt \"{Escape(title)}\"{types})";
        }

        private static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

        /// <summary>The path in the output of the dialog, or null when it was cancelled or gave nothing.</summary>
        internal static string Parse(int exitCode, string output)
        {
            if (exitCode != 0) return null;
            var path = output.Trim();
            return path.Length == 0 ? null : path;
        }

        /// <summary>True when this computer has a dialog of its own to use.</summary>
        internal static bool Available => UnityEngine.Application.platform == UnityEngine.RuntimePlatform.OSXPlayer
            || UnityEngine.Application.platform == UnityEngine.RuntimePlatform.OSXEditor;

        /// <summary>
        /// Shows the dialog and waits for it. <paramref name="cancelled"/> is true when the person closed it; false with a null path means there is no dialog and the caller shows its own.
        /// </summary>
        internal static string Pick(string title, string endings, out bool cancelled)
        {
            cancelled = false;
            if (!Available) return null;
            try
            {
                var start = new ProcessStartInfo("/usr/bin/osascript")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                foreach (var argument in new List<string> { "-e", Script(title, endings) })
                    start.ArgumentList.Add(argument);
                using (var process = Process.Start(start))
                {
                    var output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit();
                    var path = Parse(process.ExitCode, output);
                    cancelled = path == null;
                    return path;
                }
            }
            catch (Exception exception) when (exception is System.ComponentModel.Win32Exception || exception is InvalidOperationException)
            {
                // No osascript: the application's own chooser takes over.
                return null;
            }
        }
    }
}
