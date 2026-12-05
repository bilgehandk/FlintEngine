// Builds the 3D measurement player; see tools/bench3d.sh.
using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class Bench3DBuild
{
    public static void MacOS() => Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, NamedBuildTarget.Standalone,
        ScriptingImplementation.Mono2x, "Build/macOS/Bench3D.app");

    public static void Web() => Build(BuildTarget.WebGL, BuildTargetGroup.WebGL, NamedBuildTarget.WebGL,
        ScriptingImplementation.IL2CPP, "Build/Web");

    private static void Build(BuildTarget target, BuildTargetGroup group, NamedBuildTarget named, ScriptingImplementation scripting,
        string output)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Camera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.Depth;
        camera.cullingMask = 0;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        camera.gameObject.AddComponent<Bench3D>().View = camera;
        EditorSceneManager.SaveScene(scene, "Assets/Bench3D.unity");

        PlayerSettings.colorSpace = ColorSpace.Gamma;
        PlayerSettings.productName = "FlintBench3D";
        PlayerSettings.runInBackground = true;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.SetScriptingBackend(named, scripting);
        if (target == BuildTarget.WebGL)
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.threadsSupport = false;
        }

        var development = Array.IndexOf(Environment.GetCommandLineArgs(), "-benchDevelopment") >= 0;
        EditorUserBuildSettings.development = development;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Bench3D.unity" },
            locationPathName = output,
            target = target,
            targetGroup = group,
            options = development ? BuildOptions.Development : BuildOptions.None,
        });
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
