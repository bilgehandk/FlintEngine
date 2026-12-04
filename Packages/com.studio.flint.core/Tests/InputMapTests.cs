using System;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    // input.json names the keys of the built-in buttons and of actions of the game's own.
    public sealed class InputMapTests
    {
        private const string File = @"{ ""format"": ""flint.input"", ""version"": 1, ""actions"": [
          { ""name"": ""jump"", ""keys"": [""Space"", ""JoystickButton0""] },
          { ""name"": ""Primary"", ""keys"": [""Return""] },
          { ""name"": ""dash"", ""keys"": [] } ] }";

        private static InputMap Load(string json = File) => InputMap.Load(InputJson.Compile(json));

        [Test]
        public void BuiltInNames_AreTheirButtons_OthersGetBitsOfTheirOwn()
        {
            var map = Load();

            Assert.AreEqual(3, map.Count);
            Assert.AreEqual("jump", map[0].Name);
            Assert.AreEqual(RawInput.Bit(InputButton.Primary), map.Find("Primary").Mask);
            Assert.AreEqual(1UL << 16, map.Find("jump").Mask);
            Assert.AreEqual(1UL << 17, map.Find("dash").Mask);
            CollectionAssert.AreEqual(new[] { "Space", "JoystickButton0" }, map[0].Keys);
            Assert.AreEqual(0, map[2].Keys.Count);
            Assert.IsTrue(map[1].IsBuiltIn);
            Assert.IsFalse(map[0].IsBuiltIn);
        }

        [Test]
        public void AButtonThatIsNotInTheFile_CanStillBeAskedFor()
        {
            var map = Load();

            Assert.IsTrue(map.TryFind("Back", out var back));
            Assert.AreEqual(RawInput.Bit(InputButton.Back), back.Mask);
            Assert.IsFalse(map.TryFind("fly", out var none));
            Assert.AreEqual(0UL, none.Mask);
            Assert.IsFalse(map.TryFind(null, out _));
            Assert.Throws<ArgumentException>(() => map.Find("fly"));
        }

        [Test]
        public void TheInputState_AnswersForActions()
        {
            var jump = Load().Find("jump");
            var state = new InputState { Held = jump.Mask, Pressed = jump.Mask };

            Assert.IsTrue(state.IsHeld(jump));
            Assert.IsTrue(state.WasPressed(jump));
            Assert.IsFalse(state.WasReleased(jump));
            Assert.IsFalse(state.IsHeld(default(InputActionId)));
            Assert.IsFalse(state.IsHeld(InputButton.Primary));
        }

        [Test]
        public void TheLatch_KeepsActionsAsItKeepsButtons()
        {
            var jump = Load().Find("jump");
            var latch = new InputLatch();

            latch.Sample(new RawInput { Pressed = jump.Mask, Released = jump.Mask });
            var step = latch.Consume();

            Assert.IsTrue(step.WasPressed(jump));
            Assert.IsTrue(step.WasReleased(jump));
        }

        [TestCase(@"""actions"": [ { ""name"": """", ""keys"": [] } ]")]
        [TestCase(@"""actions"": [ { ""name"": ""a"", ""keys"": [] }, { ""name"": ""a"", ""keys"": [] } ]")]
        [TestCase(@"""actions"": [ { ""name"": ""a"" } ]")]
        [TestCase(@"""actions"": [ { ""name"": ""a"", ""keys"": [""""] } ]")]
        [TestCase(@"""actions"": [ { ""name"": ""a"", ""keys"": [3] } ]")]
        [TestCase(@"""actions"": [ { ""name"": ""a"", ""keys"": [], ""pad"": 1 } ]")]
        [TestCase(@"""keys"": []")]
        public void ABrokenFile_IsRefused(string body) =>
            Assert.Throws<FlintAssetException>(() => InputJson.Compile(@"{ ""format"": ""flint.input"", ""version"": 1, " + body + " }"));

        [Test]
        public void Keys_MayBeCheckedByWhoeverKnowsThem()
        {
            var error = Assert.Throws<FlintAssetException>(() => InputJson.Compile(File, key => key != "Return"));

            StringAssert.Contains("Return", error.Message);
            InputJson.Compile(File, key => true);
        }

        [Test]
        public void ThereIsRoomForFortyEightActionsOfOnesOwn()
        {
            string Many(int count)
            {
                var actions = new System.Text.StringBuilder();
                for (var i = 0; i < count; i++) actions.Append(i == 0 ? "" : ",").Append(@"{ ""name"": ""a" + i + @""", ""keys"": [] }");
                return @"{ ""format"": ""flint.input"", ""version"": 1, ""actions"": [" + actions + "] }";
            }

            Assert.AreEqual(1UL << 63, Load(Many(48)).Find("a47").Mask);
            Assert.Throws<FlintAssetException>(() => InputJson.Compile(Many(49)));
        }

        [Test]
        public void ADamagedBinary_IsRefused()
        {
            var bytes = InputJson.Compile(File);
            for (var length = 0; length < bytes.Length; length += 3)
            {
                var cut = new byte[length];
                Array.Copy(bytes, cut, length);
                Assert.Throws<FlintAssetException>(() => InputMap.Load(cut), $"cut at {length}");
            }
        }
    }
}
