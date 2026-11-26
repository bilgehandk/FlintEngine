using System;
using UnityEditor;
using UnityEditor.Build;

namespace Flint.Tools
{
    /// <summary>The release settings applied for one platform.</summary>
    public sealed class BuildProfile
    {
        private BuildProfile(BuildTarget target, NamedBuildTarget namedTarget, string defaultOutput, Il2CppCodeGeneration codeGeneration)
        {
            Target = target;
            NamedTarget = namedTarget;
            DefaultOutput = defaultOutput;
            CodeGeneration = codeGeneration;
        }

        /// <summary>Build target.</summary>
        public BuildTarget Target { get; }
        /// <summary>Named target used by PlayerSettings.</summary>
        public NamedBuildTarget NamedTarget { get; }
        /// <summary>Default output path relative to the project.</summary>
        public string DefaultOutput { get; }
        /// <summary>Managed code stripping level.</summary>
        public ManagedStrippingLevel Stripping => ManagedStrippingLevel.High;
        /// <summary>IL2CPP code generation mode.</summary>
        public Il2CppCodeGeneration CodeGeneration { get; }

        /// <summary>Returns the profile for a supported target.</summary>
        public static BuildProfile For(BuildTarget target)
        {
            const Il2CppCodeGeneration speed = Il2CppCodeGeneration.OptimizeSpeed;
            switch (target)
            {
                case BuildTarget.StandaloneWindows64:
                    return new BuildProfile(target, NamedBuildTarget.Standalone, "Builds/Windows/Flint.exe", speed);
                case BuildTarget.StandaloneOSX:
                    return new BuildProfile(target, NamedBuildTarget.Standalone, "Builds/macOS/Flint.app", speed);
                case BuildTarget.Android:
                    return new BuildProfile(target, NamedBuildTarget.Android, "Builds/Android/Flint.aab", speed);
                case BuildTarget.iOS:
                    return new BuildProfile(target, NamedBuildTarget.iOS, "Builds/iOS", speed);
                case BuildTarget.WebGL:
                    return new BuildProfile(target, NamedBuildTarget.WebGL, "Builds/Web", Il2CppCodeGeneration.OptimizeSize);
                default:
                    throw new ArgumentException($"Flint does not support {target}.", nameof(target));
            }
        }

        /// <summary>Writes the profile into the project settings.</summary>
        public void Apply()
        {
            PlayerSettings.SetScriptingBackend(NamedTarget, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedTarget, Stripping);
            PlayerSettings.SetIl2CppCodeGeneration(NamedTarget, CodeGeneration);
            EditorUserBuildSettings.development = false;

            if (Target == BuildTarget.Android)
            {
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                EditorUserBuildSettings.buildAppBundle = true;
                EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            }
            else if (Target == BuildTarget.WebGL)
            {
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
                PlayerSettings.WebGL.threadsSupport = false;
            }
        }
    }
}
