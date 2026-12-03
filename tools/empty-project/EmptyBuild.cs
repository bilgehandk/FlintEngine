// Copied into a generated, otherwise empty Unity project by tools/startup_size.sh: the yardstick for build size and
// start-up time. Settings follow Flint.Tools.BuildProfile, so that only the content differs.
using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class EmptyBuild
{
    private const string ScenePath = "Assets/Empty.unity";

    public static void BuildAndroid()
    {
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        EditorUserBuildSettings.buildAppBundle = true;
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        Build(BuildTarget.Android, NamedBuildTarget.Android, "Builds/Empty.aab");
    }

    public static void BuildMacOS()
    {
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        // The same window as the sample game's measurement.
        PlayerSettings.runInBackground = true;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        Build(BuildTarget.StandaloneOSX, NamedBuildTarget.Standalone, "Builds/Empty.app");
    }

    private static void Build(BuildTarget target, NamedBuildTarget named, string output)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Camera").AddComponent<Camera>();
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        EditorSceneManager.SaveScene(scene, ScenePath);
        PlayerSettings.SetManagedStrippingLevel(named, ManagedStrippingLevel.High);
        PlayerSettings.SetIl2CppCodeGeneration(named, Il2CppCodeGeneration.OptimizeSpeed);
        EditorUserBuildSettings.development = false;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath }, locationPathName = output, target = target,
            targetGroup = BuildPipeline.GetBuildTargetGroup(target), options = BuildOptions.StrictMode,
        });
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
