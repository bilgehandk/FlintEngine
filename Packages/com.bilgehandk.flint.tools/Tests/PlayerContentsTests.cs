using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

namespace Flint.Tools.Tests
{
    // A game that shows nothing in 3D must not carry the 3D stage to a phone.
    public sealed class PlayerContentsTests
    {
        private const string Flat = "Assets/Game/Scenes/Arcade.unity";
        private const string Solid = "Assets/Game/Scenes/Jewels3D.unity";

        [Test]
        public void AFlatGame_LeavesThe3DStageOut()
        {
            CollectionAssert.AreEqual(new[] { PlayerContents.Without3D }, PlayerContents.Defines(new[] { Flat }));
        }

        [Test]
        public void ASceneIn3D_KeepsIt_AlsoNextToFlatOnes()
        {
            CollectionAssert.IsEmpty(PlayerContents.Defines(new[] { Flat, Solid }));
        }

        [Test]
        public void CodeThatCannotBeLeftOut_KeepsWhatItReferences()
        {
            var optional = new[] { "Three", "Show" };
            var references = new[]
            {
                ("Three", new string[0]), ("Show", new[] { "Three" }), ("Library", new[] { "Core" }), ("Core", new string[0]),
            };

            Assert.IsFalse(PlayerContents.Needs(optional, new[] { "Library" }, references));
            Assert.IsTrue(PlayerContents.Needs(optional, new[] { "Show" }, references), "a scene uses it");
            references[2] = ("Library", new[] { "Core", "Three" });
            Assert.IsTrue(PlayerContents.Needs(optional, new string[0], references), "it would no longer compile");
        }

        [Test]
        public void TheBuild_IsToldWhatToLeaveOut()
        {
            var named = NamedBuildTarget.Standalone;
            var backend = PlayerSettings.GetScriptingBackend(named);
            var stripping = PlayerSettings.GetManagedStrippingLevel(named);
            var generation = PlayerSettings.GetIl2CppCodeGeneration(named);
            try
            {
                BuildPlayerOptions seen = default;
                BuildScript.Run(BuildTarget.StandaloneOSX, new[] { Flat }, "o", o => { seen = o; return true; }, _ => true);
                CollectionAssert.Contains(seen.extraScriptingDefines, PlayerContents.Without3D);
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(named, backend);
                PlayerSettings.SetManagedStrippingLevel(named, stripping);
                PlayerSettings.SetIl2CppCodeGeneration(named, generation);
            }
        }
    }
}
