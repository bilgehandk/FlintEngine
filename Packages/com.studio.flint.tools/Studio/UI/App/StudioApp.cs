#if !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Flint.Core;
using Flint.Tools;
using UnityEngine;
using UnityEngine.UIElements;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace Flint.Studio
{
    /// <summary>
    /// Flint Studio as an application: opens a project folder, shows the Studio's windows as pages, plays scenes itself
    /// and has Unity, without its window, build games.
    /// </summary>
    internal sealed class StudioApp : MonoBehaviour, IStudioHost
    {
        private const string CompiledFolder = "Assets/StreamingAssets/Flint";
        private const string BuildLog = "Library/FlintStudio/build.log";

        private static readonly (string title, Type page)[] Pages =
        {
            ("Scene", typeof(StudioWindow)),
            ("Animation", typeof(AnimationEditorWindow)),
            ("Effects", typeof(EffectEditorWindow)),
            ("UI", typeof(UiDesignerWindow)),
            ("Data", typeof(TableEditorWindow)),
            ("Scripts", typeof(ScriptWindow)),
            ("Layers", typeof(LayersWindow)),
            ("Mixer", typeof(MixerWindow)),
            ("Input", typeof(InputMapWindow)),
        };

        private readonly Dictionary<Type, EditorWindow> pages = new Dictionary<Type, EditorWindow>();
        private readonly Dictionary<Type, Button> tabs = new Dictionary<Type, Button>();
        private StudioAppSetup setup;
        private RecentProjects recent;
        private VisualElement root, bar, body, overlay, playBar;
        private Label projectName;
        private Camera background;
        private EditorWindow current;
        private ScenePlayer.Player player;
        private DebugLayer debugger;
        private Process build;
        private Action<int> buildDone;
        private Label buildLine;
        private bool quitting;

        public StyleSheet Style => setup.studioStyle;
        public float PixelsPerPoint => setup.panel.scale;
        public event Action Update;
        /// <summary>The open project folder, or null.</summary>
        public string Project { get; private set; }
        internal bool Playing => player != null;
        internal int DebuggedFrames => debugger != null ? player?.Host.Loop?.Profile?.Count ?? 0 : 0;
        internal bool Building => build != null;
        internal T Page<T>() where T : EditorWindow => pages.TryGetValue(typeof(T), out var page) ? (T)page : null;

        public void Run(StudioAppSetup from)
        {
            setup = from;
            StudioShell.Host = this;
            EditorWindow.Opener = Show;
            Application.targetFrameRate = 60;
            recent = new RecentProjects(Path.Combine(Application.persistentDataPath, "recent-projects.txt"));
            setup.panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            setup.panel.scale = InterfaceScale.Of(Screen.dpi);
            SizeWindow(setup.panel.scale);
            background = new GameObject("Background").AddComponent<Camera>();
            background.clearFlags = CameraClearFlags.SolidColor;
            background.backgroundColor = new Color32(30, 31, 37, 255);
            background.cullingMask = 0;
            background.depth = -10;

            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = setup.panel;
            root = document.rootVisualElement;
            root.styleSheets.Add(setup.appStyle);
            root.styleSheets.Add(setup.studioStyle);
            root.AddToClassList("app");
            root.style.flexGrow = 1;
            root.focusable = true;
            root.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            bar = Element("app-bar");
            body = Element("app-body");
            playBar = Element("play-bar");
            overlay = Element("overlay");
            root.Add(bar);
            root.Add(body);
            root.Add(playBar);
            root.Add(overlay);
            playBar.style.display = overlay.style.display = DisplayStyle.None;
            playBar.Add(new Button(ToggleDebugger) { name = "debug", text = "Debug (F1)" });
            playBar.Add(new Button(Stop) { name = "stop", text = "■  Stop (Esc)" });
            GenericMenu.Surface = root;
            // Menus and drop down lists are added to the panel, outside the root: they need the theme there too.
            root.panel.visualTree.styleSheets.Add(setup.appStyle);
            Application.wantsToQuit += MayQuit;

            var arguments = Environment.GetCommandLineArgs();
            var project = Argument(arguments, "-project");
            if (project != null) Open(project);
            else ShowStart();
            var report = Argument(arguments, "-flintStudioSelfTest");
            if (report != null) gameObject.AddComponent<StudioSelfTest>().Run(this, report, project);
        }

        // The player's window is measured in pixels; the Studio wants its room in the units it draws in.
        private static void SizeWindow(float scale)
        {
            var display = Screen.mainWindowDisplayInfo;
            var width = Mathf.Min(Mathf.RoundToInt(1440 * scale), Mathf.RoundToInt(display.workArea.width * 0.96f));
            var height = Mathf.Min(Mathf.RoundToInt(900 * scale), Mathf.RoundToInt(display.workArea.height * 0.94f));
            Screen.SetResolution(width, height, FullScreenMode.Windowed);
        }

        private static string Argument(string[] arguments, string name)
        {
            var at = Array.IndexOf(arguments, name);
            return at >= 0 && at + 1 < arguments.Length ? arguments[at + 1] : null;
        }

        private static VisualElement Element(string className)
        {
            var element = new VisualElement();
            element.AddToClassList(className);
            return element;
        }

        // ---- projects and pages

        public void ShowStart()
        {
            ClosePages();
            Project = null;
            bar.Clear();
            body.Clear();
            var start = new StartScreen(recent, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            start.Chosen += Open;
            start.NewProject += AskNewProject;
            start.OpenProject += () => Choose("Open a project folder", null, Open);
            body.Add(start);
        }

        private void AskNewProject() => Choose("Choose the folder to make the project in", null, parent =>
        {
            var form = new NewProjectForm();
            Dialog("New project", form, "Create", () => Guard(() =>
            {
                var folder = Path.Combine(parent, form.ProjectName);
                StudioProject.Create(folder, Application.unityVersion, PackagesFolder, form.Template);
                Open(folder);
            }));
        });

        /// <summary>The copies of the engine's packages the application carries for new projects.</summary>
        internal static string PackagesFolder => Path.Combine(Application.streamingAssetsPath, "FlintPackages");

        public void Open(string folder) => Guard(() =>
        {
            if (!StudioProject.IsProject(folder))
                throw new FlintAssetException($"{folder} is not a project: it needs Assets and ProjectSettings/ProjectVersion.txt.");
            ClosePages();
            // Everything in the Studio names files from the project folder, as in the Unity editor.
            Directory.SetCurrentDirectory(folder);
            Project = Path.GetFullPath(folder);
            recent.Add(Project);
            var failures = ProjectAssemblies.Load(Project);
            BuildBar();
            body.Clear();
            Show(typeof(StudioWindow));
            if (failures.Count > 0) Message("Some of the game's code was not loaded", string.Join("\n", failures));
        });

        private void BuildBar()
        {
            bar.Clear();
            tabs.Clear();
            foreach (var (title, page) in Pages)
            {
                var type = page;
                var tab = new Button(() => Show(type)) { text = title };
                tab.AddToClassList("app-tab");
                tabs[type] = tab;
                bar.Add(tab);
            }

            var spacer = Element("spacer");
            bar.Add(spacer);
            projectName = new Label(Path.GetFileName(Project)) { tooltip = Project };
            bar.Add(projectName);
            var make = new Button { text = "Build ▾", tooltip = "Build the game; this is where Unity is used" };
            make.clicked += () =>
            {
                var menu = new GenericMenu();
                foreach (BuildPlatform platform in Enum.GetValues(typeof(BuildPlatform)))
                {
                    var chosen = platform;
                    menu.AddItem(new GUIContent(platform.ToString()), false, () => Build(chosen, Scene(), null));
                }

                menu.DropDown(make.worldBound);
            };
            bar.Add(make);
            var size = new Button { name = "interface-scale", text = ScaleName(InterfaceScale.Chosen), tooltip = "Size of the interface" };
            size.clicked += () =>
            {
                var menu = new GenericMenu();
                foreach (var scale in InterfaceScale.Choices)
                {
                    var chosen = scale;
                    menu.AddItem(new GUIContent(ScaleName(chosen)), chosen == InterfaceScale.Chosen, () =>
                    {
                        InterfaceScale.Chosen = chosen;
                        setup.panel.scale = InterfaceScale.Of(Screen.dpi);
                        size.text = ScaleName(chosen);
                    });
                }

                menu.DropDown(size.worldBound);
            };
            bar.Add(size);
            bar.Add(new Button(() => LeaveAll(ShowStart)) { text = "Projects…" });
        }

        private static string ScaleName(float scale) => "UI " + Mathf.RoundToInt(scale * 100) + "%";

        internal EditorWindow Show(Type type)
        {
            if (!pages.TryGetValue(type, out var page))
            {
                page = (EditorWindow)ScriptableObject.CreateInstance(type);
                pages.Add(type, page);
                page.rootVisualElement.style.flexGrow = 1;
                body.Add(page.rootVisualElement);
                // The editor calls CreateGUI itself.
                for (var at = type; at != null; at = at.BaseType)
                {
                    var create = at.GetMethod("CreateGUI", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    if (create == null) continue;
                    create.Invoke(page, null);
                    break;
                }
            }

            current = page;
            foreach (var pair in pages)
                pair.Value.rootVisualElement.style.display = pair.Value == page ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var pair in tabs) pair.Value.EnableInClassList("active", pair.Key == type);
            root.Focus();
            return page;
        }

        private void ClosePages()
        {
            Stop();
            foreach (var page in pages.Values)
            {
                page.rootVisualElement.RemoveFromHierarchy();
                Destroy(page);
            }

            pages.Clear();
            current = null;
        }

        private string Scene()
        {
            var open = Page<StudioWindow>()?.Session?.Path;
            return open == null ? string.Empty : Path.GetFileName(open).Replace(".scene.json", string.Empty);
        }

        // ---- playing

        public void Play(string sceneFile)
        {
            Stop();
            player = ScenePlayer.Build(sceneFile, ScenePlayer.SourceFolder, ScenePlayer.TextureFolder,
                new FileAssetProvider(Path.GetFullPath(CompiledFolder)));
            bar.style.display = body.style.display = DisplayStyle.None;
            playBar.style.display = DisplayStyle.Flex;
            background.enabled = false;
            root.AddToClassList("playing");
            root.Focus();
        }

        public IGameView PlayInView(string sceneFile, int width, int height) =>
            new EmbeddedGame(ScenePlayer.Build(sceneFile, ScenePlayer.SourceFolder, ScenePlayer.TextureFolder,
                new FileAssetProvider(Path.GetFullPath(CompiledFolder))), width, height);

        // The game draws into a texture that the Game view shows, so the Studio stays around it.
        private sealed class EmbeddedGame : IGameView
        {
            private readonly ScenePlayer.Player player;
            private RenderTexture texture;

            internal EmbeddedGame(ScenePlayer.Player player, int width, int height)
            {
                this.player = player;
                Resize(width, height);
            }

            public Texture Texture => texture;

            public void Resize(int width, int height)
            {
                if (texture != null && texture.width == width && texture.height == height) return;
                var next = new RenderTexture(width, height, 24) { hideFlags = HideFlags.DontSave };
                player.Host.ViewCamera.targetTexture = next;
                if (texture != null) UnityEngine.Object.Destroy(texture);
                texture = next;
            }

            public void Dispose()
            {
                player.Host.ViewCamera.targetTexture = null;
                player.Dispose();
                if (texture != null) UnityEngine.Object.Destroy(texture);
                texture = null;
            }
        }

        internal void ToggleDebugger()
        {
            if (player == null) return;
            if (debugger != null)
            {
                debugger.Close();
                debugger = null;
                root.Focus();
                return;
            }

            debugger = new DebugLayer(() => player?.Host.Loop);
            root.Add(debugger);
            playBar.BringToFront();
        }

        internal void Stop()
        {
            if (player == null) return;
            debugger?.Close();
            debugger = null;
            player.Dispose();
            player = null;
            bar.style.display = body.style.display = DisplayStyle.Flex;
            playBar.style.display = DisplayStyle.None;
            background.enabled = true;
            Application.targetFrameRate = 60;
            root.RemoveFromClassList("playing");
        }

        // ---- building, the only work Unity does

        public void RunGame(string scene)
        {
            var platform = Application.platform == RuntimePlatform.WindowsPlayer ? BuildPlatform.Windows : BuildPlatform.MacOS;
            Build(platform, scene, output =>
            {
                if (platform == BuildPlatform.Windows) Process.Start(new ProcessStartInfo(output) { UseShellExecute = true });
                else Process.Start("/usr/bin/open", $"-n \"{output}\"");
            });
        }

        internal void Build(BuildPlatform platform, string scene, Action<string> then) => Guard(() =>
        {
            if (build != null) return;
            // Unity builds the files: what is only in a page would be left out.
            if (!StudioShell.SaveUnsaved(pages.Values))
                throw new FlintAssetException("Not everything could be saved, so nothing was built. The page with unsaved changes says why.");
            var version = StudioProject.UnityVersionOf(Project);
            var unity = UnityInstall.Find(version, Application.platform == RuntimePlatform.WindowsPlayer,
                Environment.GetEnvironmentVariable(UnityInstall.Variable), File.Exists)
                ?? throw new FlintAssetException($"Unity {version} was not found. Install it with Unity Hub, "
                                                 + $"or name its executable in the environment variable {UnityInstall.Variable}.");
            var log = Path.Combine(Project, BuildLog);
            var output = Path.Combine(Project, UnityBuild.Output(platform));
            Directory.CreateDirectory(Path.GetDirectoryName(log));
            File.Delete(log);
            var start = new ProcessStartInfo(unity) { UseShellExecute = false };
            foreach (var argument in UnityBuild.Arguments(Project, platform, scene, output, log)) start.ArgumentList.Add(argument);
            build = Process.Start(start);
            buildLine = new Label("Starting Unity…");
            buildLine.AddToClassList("hint");
            Dialog($"Building for {platform}", buildLine, null, null, "Cancel", () =>
            {
                if (build != null && !build.HasExited) build.Kill();
                build = null;
            });
            buildDone = code =>
            {
                CloseDialog();
                if (code != 0)
                {
                    var errors = UnityBuild.Errors(Read(log));
                    Message($"The build failed (exit code {code})",
                        (errors.Count > 0 ? string.Join("\n", errors) : "See the log.") + "\n\n" + log);
                }
                else if (then != null) then(output);
                else Message("The build is ready", output);
            };
        });

        private static string Read(string file)
        {
            if (!File.Exists(file)) return string.Empty;
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private void LateUpdate()
        {
            Update?.Invoke();
            if (player != null && Input.GetKeyDown(KeyCode.Escape)) Stop();
            else if (player != null && Input.GetKeyDown(KeyCode.F1)) ToggleDebugger();
            if (build == null) return;
            if (build.HasExited)
            {
                var code = build.ExitCode;
                build = null;
                Guard(() => buildDone(code));
            }
            else if (Time.frameCount % 60 == 0)
            {
                var last = Read(Path.Combine(Project, BuildLog)).Split('\n').LastOrDefault(l => l.Trim().Length > 0);
                if (last != null) buildLine.text = last.Length > 160 ? last.Substring(0, 160) : last;
            }
        }

        // ---- dialogs

        public IEnumerable<EditorWindow> Windows => pages.Values;

        public void Confirm(string title, string message, string ok, Action confirmed) => Dialog(title, Text(message), ok, confirmed);

        public void PickFile(string title, string ending, Action<string> chosen)
        {
            // Finder's own dialog where there is one; otherwise the chooser of the application.
            var path = NativeFilePicker.Pick(title, ending, out var cancelled);
            if (path != null) Guard(() => chosen(path));
            else if (!cancelled) Choose(title, ending, chosen);
        }

        private static Label Text(string message)
        {
            var label = new Label(message);
            label.AddToClassList("dialog-text");
            return label;
        }

        internal void Message(string title, string message)
        {
            Debug.Log($"{title}: {message}");
            Dialog(title, Text(message), null, null, "Close");
        }

        private void Choose(string title, string ending, Action<string> chosen)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Dialog(title, new FileChooser(home, ending, path =>
            {
                CloseDialog();
                Guard(() => chosen(path));
            }), null, null);
        }

        private void Dialog(string title, VisualElement content, string ok, Action accepted, string close = "Cancel", Action closed = null)
        {
            overlay.Clear();
            var box = Element("dialog");
            var heading = new Label(title);
            heading.AddToClassList("dialog-title");
            box.Add(heading);
            box.Add(content);
            var buttons = Element("dialog-buttons");
            buttons.Add(new Button(() =>
            {
                CloseDialog();
                closed?.Invoke();
            }) { text = close });
            if (ok != null)
            {
                var accept = new Button(() =>
                {
                    CloseDialog();
                    accepted();
                }) { text = ok };
                accept.AddToClassList("accept");
                buttons.Add(accept);
            }

            box.Add(buttons);
            overlay.Add(box);
            overlay.style.display = DisplayStyle.Flex;
        }

        internal void CloseDialog()
        {
            overlay.Clear();
            overlay.style.display = DisplayStyle.None;
        }

        private void Guard(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception) when (exception is FlintAssetException || exception is IOException
                                              || exception is UnauthorizedAccessException || exception is System.ComponentModel.Win32Exception)
            {
                Message("That did not work", exception.Message);
            }
        }

        // ---- keys and leaving

        private void OnKey(KeyDownEvent e)
        {
            if (player != null || current == null) return;
            var command = StudioShortcuts.Command(e.keyCode, e.actionKey, e.shiftKey, e.altKey);
            if (command == null) return;
            // Inside a text field these keys edit the text.
            if (e.target is TextElement && command != "Save" && command != "Save all" && command != "Play" && command != "Command palette") return;
            if (current.Shortcut(command)) e.StopPropagation();
        }

        private void LeaveAll(Action leave)
        {
            var unsaved = pages.Values.Where(p => p.hasUnsavedChanges).Select(p => p.saveChangesMessage).ToList();
            if (unsaved.Count == 0) leave();
            else Confirm("Unsaved changes", string.Join("\n", unsaved), "Discard", leave);
        }

        // A build left behind would keep the project locked.
        private void OnApplicationQuit()
        {
            if (build != null && !build.HasExited) build.Kill();
        }

        private bool MayQuit()
        {
            if (quitting || !pages.Values.Any(p => p.hasUnsavedChanges)) return true;
            LeaveAll(() =>
            {
                quitting = true;
                Application.Quit();
            });
            return false;
        }
    }
}
#endif
