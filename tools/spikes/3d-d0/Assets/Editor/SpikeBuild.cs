// Builds the throwaway D0 player.
using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SpikeBuild
{
    public static void MacOS() => Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, NamedBuildTarget.Standalone,
        ScriptingImplementation.Mono2x, "Build/macOS/Spike.app");

    public static void Web() => Build(BuildTarget.WebGL, BuildTargetGroup.WebGL, NamedBuildTarget.WebGL,
        ScriptingImplementation.IL2CPP, "Build/Web");

    private static void Build(BuildTarget target, BuildTargetGroup group, NamedBuildTarget named, ScriptingImplementation scripting,
        string output)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Camera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        var runner = camera.gameObject.AddComponent<SpikeRunner>();
        runner.MeshMaterial = Material("Mesh", "Spike/Mesh", true);
        runner.SpriteMaterial = Material("Sprite", "Flint/Sprite", false);
        EditorSceneManager.SaveScene(scene, "Assets/Spike.unity");

        PlayerSettings.colorSpace = ColorSpace.Gamma;
        PlayerSettings.productName = "FlintSpike3D";
        PlayerSettings.runInBackground = true;
        PlayerSettings.enableFrameTimingStats = true;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.SetScriptingBackend(named, scripting);
        if (target == BuildTarget.WebGL)
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.threadsSupport = false;
        }

        var development = Array.IndexOf(Environment.GetCommandLineArgs(), "-spikeDevelopment") >= 0;
        EditorUserBuildSettings.development = development;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Spike.unity" },
            locationPathName = output,
            target = target,
            targetGroup = group,
            options = development ? BuildOptions.Development : BuildOptions.None,
        });
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    private static Material Material(string name, string shader, bool instancing)
    {
        var material = new Material(Shader.Find(shader)) { enableInstancing = instancing };
        AssetDatabase.CreateAsset(material, $"Assets/{name}.mat");
        return material;
    }
}
