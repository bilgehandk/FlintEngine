using System;
using System.Collections.Generic;
using Flint.Core;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host.EditorTests
{
    public sealed class InputSourceTests
    {
        private sealed class FakeBackend : IInputBackend
        {
            public readonly HashSet<KeyCode> Held = new HashSet<KeyCode>();
            public readonly HashSet<KeyCode> Down = new HashSet<KeyCode>();
            public readonly HashSet<KeyCode> Up = new HashSet<KeyCode>();
            public readonly List<Touch> Touches = new List<Touch>(8);
            public float2 AxisValue;

            public bool HasFocus { get; set; } = true;
            public int2 ScreenSize { get; set; } = new int2(200, 100);
            public bool GetKey(KeyCode key) => Held.Contains(key);
            public bool GetKeyDown(KeyCode key) => Down.Contains(key);
            public bool GetKeyUp(KeyCode key) => Up.Contains(key);

            public float GetAxis(string name) =>
                name == "Horizontal" ? AxisValue.x : name == "Vertical" ? AxisValue.y : throw new ArgumentException(name);

            public int TouchCount => Touches.Count;
            public Touch GetTouch(int index) => Touches[index];
            public bool HasMouse { get; set; } = true;
            public float2 MousePosition { get; set; }
            public bool MouseHeld { get; set; }
            public bool MouseDown { get; set; }
            public bool MouseUp { get; set; }
            public float2 MouseScroll { get; set; }
            public string TypedCharacters { get { TypedReads++; return Typed; } }
            public string Typed = "";
            public int TypedReads;
            public bool HasScreenKeyboard { get; set; }
            public string Keyboard;
            public int KeyboardLimit;
            public ScreenKeyboardState State;
            public int Opened, Closed;

            public void OpenScreenKeyboard(string text, int limit)
            {
                Opened++;
                Keyboard = text;
                KeyboardLimit = limit;
                State = ScreenKeyboardState.Open;
            }

            public void CloseScreenKeyboard()
            {
                Closed++;
                Keyboard = null;
            }

            public ScreenKeyboardState ReadScreenKeyboard(out string text)
            {
                text = Keyboard;
                return State;
            }
        }

        private FakeBackend backend;
        private UnityInputSource source;
        private RawInput raw;

        [SetUp]
        public void SetUp()
        {
            backend = new FakeBackend();
            source = new UnityInputSource(backend);
            raw = default;
        }

        private RawInput Poll()
        {
            source.Poll(ref raw);
            return raw;
        }

        private static ulong Bit(InputButton button) => RawInput.Bit(button);
        private static Touch Finger(int id, TouchPhase phase, float x = 0, float y = 0) =>
            new Touch { fingerId = id, phase = phase, position = new Vector2(x, y) };

        [Test]
        public void Mouse_Wheel_IsReported_WhileFocused()
        {
            backend.MouseScroll = new float2(0, -2);
            Assert.AreEqual(new float2(0, -2), Poll().Scroll);
            backend.HasFocus = false;
            Assert.AreEqual(float2.zero, Poll().Scroll);
            backend.HasFocus = true;
            backend.HasMouse = false;
            Assert.AreEqual(float2.zero, Poll().Scroll);
        }

        private static string Text(in TypedText typed)
        {
            var text = "";
            for (var i = 0; i < typed.Count; i++) text += typed[i];
            return text;
        }

        [Test]
        public void Typing_IsOnlyRead_WhileAnAppEditsText()
        {
            backend.Typed = "AB";
            Assert.AreEqual(0, Poll().Typed.Count);
            Assert.AreEqual(0, backend.TypedReads, "reading what was typed can allocate");
            source.Edit(new TextBuffer(32));
            Assert.AreEqual("AB", Text(Poll().Typed));
            source.Edit(null);
            Assert.AreEqual(0, Poll().Typed.Count);
        }

        [Test]
        public void Typing_MoreThanAFrameHolds_ArrivesOverSeveral()
        {
            source.Edit(new TextBuffer(32));
            backend.Typed = "ABCDEFGHIJ";
            Assert.AreEqual("ABCDEFGH", Text(Poll().Typed));
            backend.Typed = "K";
            Assert.AreEqual("IJK", Text(Poll().Typed));
            backend.Typed = "ABCDEFGHIJ";
            Poll();
            source.Edit(new TextBuffer(4));
            backend.Typed = "";
            Assert.AreEqual(0, Poll().Typed.Count, "another field does not get the rest");
        }

        [Test]
        public void ScreenKeyboard_OpensWithTheText_AndItsChangesArriveAsTyping()
        {
            backend.HasScreenKeyboard = true;
            var text = new TextBuffer(12);
            text.Set("ADA");
            source.Edit(text);
            source.Edit(text);
            Assert.AreEqual(1, backend.Opened);
            Assert.AreEqual("ADA", backend.Keyboard);
            Assert.AreEqual(12, backend.KeyboardLimit);
            Assert.AreEqual(0, Poll().Typed.Count);
            backend.Keyboard = "ADEM";
            Assert.AreEqual("\bEM", Text(Poll().Typed));
            Assert.AreEqual(0, Poll().Typed.Count);
            backend.State = ScreenKeyboardState.Done;
            Assert.AreEqual("\r", Text(Poll().Typed));
            Assert.AreEqual(0, Poll().Typed.Count, "only once");
            source.Edit(null);
            Assert.AreEqual(1, backend.Closed);
            Assert.AreEqual(0, backend.TypedReads);
        }

        [Test]
        public void ScreenKeyboard_Canceled_PressesBack()
        {
            backend.HasScreenKeyboard = true;
            source.Edit(new TextBuffer(12));
            backend.State = ScreenKeyboardState.Canceled;
            Assert.AreEqual(Bit(InputButton.Back), Poll().Pressed);
            Assert.AreEqual(0UL, Poll().Pressed);
        }

        [Test]
        public void ScreenKeyboard_IsReadEvenWithoutFocus()
        {
            // Some phones take the focus away while their keyboard is up.
            backend.HasScreenKeyboard = true;
            source.Edit(new TextBuffer(12));
            backend.HasFocus = false;
            backend.Keyboard = "A";
            Assert.AreEqual("A", Text(Poll().Typed));
        }

        [TestCase(KeyCode.UpArrow, InputButton.Up)]
        [TestCase(KeyCode.W, InputButton.Up)]
        [TestCase(KeyCode.DownArrow, InputButton.Down)]
        [TestCase(KeyCode.S, InputButton.Down)]
        [TestCase(KeyCode.LeftArrow, InputButton.Left)]
        [TestCase(KeyCode.A, InputButton.Left)]
        [TestCase(KeyCode.RightArrow, InputButton.Right)]
        [TestCase(KeyCode.D, InputButton.Right)]
        [TestCase(KeyCode.Space, InputButton.Primary)]
        [TestCase(KeyCode.J, InputButton.Primary)]
        [TestCase(KeyCode.JoystickButton0, InputButton.Primary)]
        [TestCase(KeyCode.K, InputButton.Secondary)]
        [TestCase(KeyCode.JoystickButton1, InputButton.Secondary)]
        [TestCase(KeyCode.L, InputButton.Tertiary)]
        [TestCase(KeyCode.JoystickButton2, InputButton.Tertiary)]
        [TestCase(KeyCode.I, InputButton.Quaternary)]
        [TestCase(KeyCode.JoystickButton3, InputButton.Quaternary)]
        [TestCase(KeyCode.Return, InputButton.Start)]
        [TestCase(KeyCode.JoystickButton7, InputButton.Start)]
        [TestCase(KeyCode.Escape, InputButton.Back)]
        [TestCase(KeyCode.JoystickButton6, InputButton.Back)]
        public void InputSource_DefaultBindings_MapKeysToButtons(KeyCode key, InputButton button)
        {
            backend.Held.Add(key);
            backend.Down.Add(key);
            var result = Poll();
            Assert.AreEqual(Bit(button), result.Held);
            Assert.AreEqual(Bit(button), result.Pressed);
        }

        [Test]
        public void InputSource_Poll_ReportsReleasesAndForgetsOldState()
        {
            backend.Held.Add(KeyCode.Space);
            Poll();
            backend.Held.Clear();
            backend.Up.Add(KeyCode.Space);
            var result = Poll();
            Assert.AreEqual(0UL, result.Held);
            Assert.AreEqual(0UL, result.Pressed);
            Assert.AreEqual(Bit(InputButton.Primary), result.Released);
        }

        [Test]
        public void InputSource_Poll_ReadsTheMovementAxes()
        {
            backend.AxisValue = new float2(-0.5f, 1);
            Assert.AreEqual(new float2(-0.5f, 1), Poll().Axis);
        }

        [Test]
        public void InputSource_CustomBindings_ReplaceTheDefaults()
        {
            source = new UnityInputSource(backend, new[] { new KeyBinding(KeyCode.F, InputButton.Start) });
            backend.Held.Add(KeyCode.F);
            backend.Held.Add(KeyCode.Space);
            Assert.AreEqual(Bit(InputButton.Start), Poll().Held);
        }

        private static InputMap Map() => InputMap.Load(InputJson.Compile(@"{ ""format"": ""flint.input"", ""version"": 1, ""actions"": [
          { ""name"": ""jump"", ""keys"": [""F""] },
          { ""name"": ""Primary"", ""keys"": [""G""] },
          { ""name"": ""Back"", ""keys"": [] },
          { ""name"": ""odd"", ""keys"": [""NoSuchKey""] } ] }"));

        [Test]
        public void InputSource_AMap_ReplacesTheKeysOfListedButtons_AndAddsActions()
        {
            source = new UnityInputSource(backend, UnityInputSource.DefaultBindings(RuntimePlatform.WindowsPlayer));
            var map = Map();
            source.Use(map);
            foreach (var key in new[] { KeyCode.F, KeyCode.Space, KeyCode.Escape, KeyCode.W }) backend.Held.Add(key);
            Assert.AreEqual(map.Find("jump").Mask | Bit(InputButton.Up), Poll().Held, "Space and Escape are no longer bound");

            backend.Held.Clear();
            backend.Held.Add(KeyCode.G);
            backend.Held.Add(KeyCode.JoystickButton6);
            Assert.AreEqual(Bit(InputButton.Primary) | Bit(InputButton.Back), Poll().Held, "pads keep their defaults");

            backend.Held.Clear();
            backend.Held.Add(KeyCode.Space);
            source.Use(null);
            Assert.AreEqual(Bit(InputButton.Primary), Poll().Held, "without a map the bindings are as constructed");
        }

        [Test]
        public void InputSource_WithAMap_PollsWithoutAllocating()
        {
            source.Use(Map());
            backend.Held.Add(KeyCode.F);
            Action poll = () => source.Poll(ref raw);
            AllocAssert.Zero(poll);
        }

        private sealed class MapApp : IFlintApp, IInputMapApp
        {
            public InputMap InputMap { get; set; }
            public InputState Seen;
            public void Initialize(World world) { }
            public void FixedStep(World world, in InputState input, float deltaTime) => Seen = input;
            public void Render(World world, RenderFrame frame) { }
        }

        [Test]
        public void HostLoop_HandsTheAppsMapToItsSource()
        {
            var app = new MapApp();
            using var loop = new HostLoop(app, 1, input: source);
            backend.Held.Add(KeyCode.F);
            loop.Frame(1.0 / 60);
            Assert.AreEqual(0UL, app.Seen.Held);

            app.InputMap = Map();
            loop.Frame(1.0 / 60);

            Assert.IsTrue(app.Seen.IsHeld(app.InputMap.Find("jump")));
        }

        [Test]
        public void InputSource_Mouse_DrivesThePointerInNormalizedCoordinates()
        {
            backend.MousePosition = new float2(50, 75);
            backend.MouseHeld = backend.MouseDown = true;
            var result = Poll();
            Assert.AreEqual(new float2(0.25f, 0.75f), result.Pointer);
            Assert.AreEqual(Bit(InputButton.Pointer), result.Held);
            Assert.AreEqual(Bit(InputButton.Pointer), result.Pressed);

            backend.MouseHeld = backend.MouseDown = false;
            backend.MouseUp = true;
            Assert.AreEqual(Bit(InputButton.Pointer), Poll().Released);
        }

        [Test]
        public void InputSource_Touch_TakesPrecedenceOverTheMouse()
        {
            backend.MousePosition = new float2(200, 100);
            backend.Touches.Add(Finger(3, TouchPhase.Began, 20, 10));
            var result = Poll();
            Assert.AreEqual(new float2(0.1f, 0.1f), result.Pointer);
            Assert.AreEqual(Bit(InputButton.Pointer), result.Held);
            Assert.AreEqual(Bit(InputButton.Pointer), result.Pressed);
        }

        [Test]
        public void InputSource_Touch_FollowsTheFirstFingerWhenOrderChanges()
        {
            backend.Touches.Add(Finger(1, TouchPhase.Began, 20, 10));
            Poll();
            backend.Touches.Clear();
            backend.Touches.Add(Finger(2, TouchPhase.Began, 180, 90));
            backend.Touches.Add(Finger(1, TouchPhase.Moved, 40, 20));
            var result = Poll();
            Assert.AreEqual(new float2(0.2f, 0.2f), result.Pointer);
            Assert.AreEqual(0UL, result.Pressed);
        }

        [Test]
        public void InputSource_Touch_LiftingTheFirstFingerReleasesEvenIfOthersRemain()
        {
            backend.HasMouse = false;
            backend.Touches.Add(Finger(1, TouchPhase.Began, 20, 10));
            backend.Touches.Add(Finger(2, TouchPhase.Began, 180, 90));
            Poll();
            backend.Touches[0] = Finger(1, TouchPhase.Ended, 30, 10);
            backend.Touches[1] = Finger(2, TouchPhase.Stationary, 180, 90);
            var lifted = Poll();
            Assert.AreEqual(Bit(InputButton.Pointer), lifted.Released);
            Assert.AreEqual(0UL, lifted.Held);
            Assert.AreEqual(new float2(0.15f, 0.1f), lifted.Pointer);

            backend.Touches.RemoveAt(0);
            var other = Poll();
            Assert.AreEqual(0UL, other.Held, "a finger that was already down does not take over");
            Assert.AreEqual(0UL, other.Pressed);
            Assert.AreEqual(new float2(0.15f, 0.1f), other.Pointer, "the position is kept");

            backend.Touches.Add(Finger(5, TouchPhase.Began, 100, 50));
            Assert.AreEqual(Bit(InputButton.Pointer), Poll().Pressed, "a new finger does");
        }

        [Test]
        public void InputSource_Touch_LiftingASecondFingerIsNotATap()
        {
            backend.HasMouse = false;
            backend.Touches.Add(Finger(1, TouchPhase.Began, 20, 10));
            backend.Touches.Add(Finger(2, TouchPhase.Began, 180, 90));
            Poll();
            backend.Touches[0] = Finger(1, TouchPhase.Ended, 20, 10);
            Poll();
            backend.Touches.Clear();
            backend.Touches.Add(Finger(2, TouchPhase.Ended, 180, 90));
            var result = Poll();
            Assert.AreEqual(0UL, result.Pressed);
            Assert.AreEqual(0UL, result.Released);

            backend.Touches[0] = Finger(2, TouchPhase.Began, 100, 50);
            Assert.AreEqual(Bit(InputButton.Pointer), Poll().Pressed, "a reused finger id is new again");
        }

        [TestCase(TouchPhase.Ended)]
        [TestCase(TouchPhase.Canceled)]
        public void InputSource_Touch_ThatStartsAndEndsInOneFrameIsATap(TouchPhase phase)
        {
            backend.HasMouse = false;
            backend.Touches.Add(Finger(1, phase, 100, 50));
            var result = Poll();
            Assert.AreEqual(Bit(InputButton.Pointer), result.Pressed);
            Assert.AreEqual(Bit(InputButton.Pointer), result.Released);
            Assert.AreEqual(0UL, result.Held);
        }

        [Test]
        public void InputSource_WithoutMouseOrTouch_KeepsThePointer()
        {
            backend.MousePosition = new float2(50, 50);
            Poll();
            backend.HasMouse = false;
            backend.MousePosition = 0;
            Assert.AreEqual(new float2(0.25f, 0.5f), Poll().Pointer);
        }

        [Test]
        public void InputSource_Unfocused_HoldsNothing()
        {
            backend.Held.Add(KeyCode.W);
            backend.MouseHeld = true;
            backend.AxisValue = 1;
            backend.MousePosition = new float2(100, 50);
            Poll();
            backend.HasFocus = false;
            var result = Poll();
            Assert.AreEqual(0UL, result.Held);
            Assert.AreEqual(0UL, result.Pressed);
            Assert.AreEqual(float2.zero, result.Axis);
            Assert.AreEqual(new float2(0.5f, 0.5f), result.Pointer);
        }

        [Test]
        public void InputSource_ZeroSizedScreen_KeepsThePointer()
        {
            backend.MousePosition = new float2(100, 50);
            Poll();
            backend.ScreenSize = 0;
            Assert.AreEqual(new float2(0.5f, 0.5f), Poll().Pointer);
        }

        [Test]
        public void InputSource_Constructor_RejectsAMissingBackend()
        {
            Assert.Throws<ArgumentNullException>(() => new UnityInputSource(null));
        }

        [Test]
        public void InputSource_Poll_DoesNotAllocate()
        {
            backend.Held.Add(KeyCode.W);
            backend.Touches.Add(Finger(1, TouchPhase.Moved, 1, 1));
            Action poll = () => source.Poll(ref raw);
            AllocAssert.Zero(poll);
        }

        // Smoke test of the real Input Manager: the calls exist, the axes are configured and nothing allocates.
        [Test]
        public void UnityInputBackend_Poll_WorksWithTheProjectInputSettingsWithoutAllocating()
        {
            var real = new UnityInputSource(new UnityInputBackend());
            var input = new RawInput();
            Action poll = () => real.Poll(ref input);
            AllocAssert.Zero(poll);
            var backendUnderTest = new UnityInputBackend();
            Assert.DoesNotThrow(() => backendUnderTest.GetAxis("Horizontal"));
            Assert.DoesNotThrow(() => backendUnderTest.GetAxis("Vertical"));
            Assert.Greater(backendUnderTest.ScreenSize.x, 0);
            Assert.AreEqual(0, backendUnderTest.TouchCount);
            Assert.IsFalse(backendUnderTest.GetKey(KeyCode.F15));
            Assert.IsFalse(backendUnderTest.GetKeyDown(KeyCode.F15));
            Assert.IsFalse(backendUnderTest.GetKeyUp(KeyCode.F15));
        }
    }
}
