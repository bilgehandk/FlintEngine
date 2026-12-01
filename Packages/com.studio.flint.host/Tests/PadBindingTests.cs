using System.Linq;
using Flint.Core;
using NUnit.Framework;
using UnityEngine;

namespace Flint.Host.Tests
{
    /// <summary>
    /// Pad buttons have other numbers on every platform with Unity's Input Manager. The iOS numbers follow Unity's
    /// "Game Controller input mapping" table (manual 2023.2), Android's Start and Select follow NVIDIA's table of
    /// Unity key codes. No pad has been tried on hardware.
    /// </summary>
    public sealed class PadBindingTests
    {
        private static InputButton[] ButtonsOf(RuntimePlatform platform, KeyCode key) =>
            UnityInputSource.DefaultBindings(platform).Where(b => b.Key == key).Select(b => b.Button).ToArray();

        [TestCase(KeyCode.JoystickButton14, InputButton.Primary)]
        [TestCase(KeyCode.JoystickButton13, InputButton.Secondary)]
        [TestCase(KeyCode.JoystickButton15, InputButton.Tertiary)]
        [TestCase(KeyCode.JoystickButton12, InputButton.Quaternary)]
        [TestCase(KeyCode.JoystickButton0, InputButton.Start)]
        [TestCase(KeyCode.JoystickButton4, InputButton.Up)]
        [TestCase(KeyCode.JoystickButton5, InputButton.Right)]
        [TestCase(KeyCode.JoystickButton6, InputButton.Down)]
        [TestCase(KeyCode.JoystickButton7, InputButton.Left)]
        public void Pad_OnIos_HasTheButtonsOfAppleControllers(KeyCode key, InputButton button)
        {
            CollectionAssert.AreEqual(new[] { button }, ButtonsOf(RuntimePlatform.IPhonePlayer, key));
            CollectionAssert.AreEqual(new[] { button }, ButtonsOf(RuntimePlatform.tvOS, key));
        }

        [TestCase(KeyCode.JoystickButton0, InputButton.Primary)]
        [TestCase(KeyCode.JoystickButton1, InputButton.Secondary)]
        [TestCase(KeyCode.JoystickButton2, InputButton.Tertiary)]
        [TestCase(KeyCode.JoystickButton3, InputButton.Quaternary)]
        [TestCase(KeyCode.JoystickButton10, InputButton.Start)]
        [TestCase(KeyCode.JoystickButton11, InputButton.Back)]
        public void Pad_OnAndroid_HasStartAndSelectWhereAndroidPutsThem(KeyCode key, InputButton button) =>
            CollectionAssert.AreEqual(new[] { button }, ButtonsOf(RuntimePlatform.Android, key));

        [TestCase(KeyCode.JoystickButton6)]
        [TestCase(KeyCode.JoystickButton7)]
        public void Pad_OnAndroid_DoesNotUseTheDesktopStartAndBack(KeyCode key) =>
            CollectionAssert.IsEmpty(ButtonsOf(RuntimePlatform.Android, key));

        [TestCase(RuntimePlatform.WindowsPlayer)]
        [TestCase(RuntimePlatform.OSXEditor)]
        [TestCase(RuntimePlatform.WebGLPlayer)]
        public void Pad_Elsewhere_KeepsTheXInputNumbers(RuntimePlatform platform)
        {
            CollectionAssert.AreEqual(new[] { InputButton.Primary }, ButtonsOf(platform, KeyCode.JoystickButton0));
            CollectionAssert.AreEqual(new[] { InputButton.Start }, ButtonsOf(platform, KeyCode.JoystickButton7));
            CollectionAssert.AreEqual(new[] { InputButton.Back }, ButtonsOf(platform, KeyCode.JoystickButton6));
        }

        [TestCase(RuntimePlatform.IPhonePlayer)]
        [TestCase(RuntimePlatform.Android)]
        [TestCase(RuntimePlatform.WindowsPlayer)]
        public void Keyboard_IsTheSameEverywhere(RuntimePlatform platform)
        {
            var keys = UnityInputSource.DefaultBindings(platform).Where(b => b.Key < KeyCode.JoystickButton0).ToArray();
            var here = UnityInputSource.DefaultBindings(RuntimePlatform.OSXEditor).Where(b => b.Key < KeyCode.JoystickButton0).ToArray();
            CollectionAssert.AreEqual(here, keys);
            Assert.AreEqual(15, keys.Length);
        }

        [Test]
        public void Defaults_AreThoseOfTheRunningPlatform() =>
            CollectionAssert.AreEqual(UnityInputSource.DefaultBindings(Application.platform), UnityInputSource.DefaultBindings());
    }
}
