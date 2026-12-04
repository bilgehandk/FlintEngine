using System;
using System.Collections.Generic;
using Flint.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>Connects a physical key or pad button to a logical button.</summary>
    public readonly struct KeyBinding
    {
        /// <summary>Physical key.</summary>
        public readonly KeyCode Key;
        /// <summary>Logical button.</summary>
        public readonly InputButton Button;

        /// <summary>Creates a binding.</summary>
        public KeyBinding(KeyCode key, InputButton button)
        {
            Key = key;
            Button = button;
        }
    }

    /// <summary>
    /// Keyboard, gamepad, mouse and touch input. The pointer follows the first finger that touched until it lifts;
    /// without touches it follows the mouse. While the application is unfocused nothing is held.
    /// </summary>
    public sealed class UnityInputSource : ITextInputSource, IMappedInputSource
    {
        private readonly IInputBackend backend;
        private readonly KeyBinding[] bindings;
        // What is polled: every bound key and the bits it sets.
        private (KeyCode key, ulong mask)[] bound;
        // The finger that drives the pointer, or -1.
        private int primary = -1;
        // Fingers that are down but not primary, one bit per id (ids are small integers).
        private ulong secondary;
        // The field being edited, and typing that did not fit into a frame yet.
        private TextBuffer edited;
        private readonly char[] waiting = new char[256];
        private int first;
        private int count;
        // What the screen keyboard held when it was last read; null when none is open.
        private string shown;

        /// <summary>Creates a source. Without <paramref name="bindings"/> <see cref="DefaultBindings"/> are used.</summary>
        public UnityInputSource(IInputBackend backend, KeyBinding[] bindings = null)
        {
            this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
            this.bindings = bindings != null ? (KeyBinding[])bindings.Clone() : DefaultBindings();
            Use(null);
        }

        /// <summary>
        /// A built-in button the map lists is pressed by the map's keys instead of its keyboard keys; its pad buttons stay.
        /// The map's own actions are added. Names that are no <see cref="KeyCode"/> bind nothing.
        /// </summary>
        public void Use(InputMap map)
        {
            var listed = 0UL;
            for (var i = 0; map != null && i < map.Count; i++)
                if (map[i].IsBuiltIn) listed |= map[i].Id.Mask;
            var result = new List<(KeyCode, ulong)>(bindings.Length);
            foreach (var binding in bindings)
            {
                var mask = RawInput.Bit(binding.Button);
                if ((listed & mask) == 0 || binding.Key >= KeyCode.JoystickButton0) result.Add((binding.Key, mask));
            }

            for (var i = 0; map != null && i < map.Count; i++)
                foreach (var name in map[i].Keys)
                    if (Enum.TryParse(name, out KeyCode key)) result.Add((key, map[i].Id.Mask));
            bound = result.ToArray();
        }

        /// <summary><see cref="DefaultBindings(RuntimePlatform)"/> for the running platform.</summary>
        public static KeyBinding[] DefaultBindings() => DefaultBindings(Application.platform);

        /// <summary>
        /// Arrows and WASD move; Space or J is primary, K secondary, L tertiary, I quaternary, Return start and Escape
        /// (Android back) back. Pad buttons depend on the platform. The four face buttons are 14, 13, 15 and 12 on iOS and
        /// tvOS and 0 to 3 elsewhere; start is 0 on iOS and tvOS, 10 on Android and 7 elsewhere; back is 11 on Android,
        /// 6 elsewhere and absent on iOS and tvOS, whose d-pad (4 to 7) moves. macOS and Web pads may number their buttons
        /// differently again.
        /// </summary>
        public static KeyBinding[] DefaultBindings(RuntimePlatform platform)
        {
            var apple = platform == RuntimePlatform.IPhonePlayer || platform == RuntimePlatform.tvOS;
            var pad = apple ? ApplePad : platform == RuntimePlatform.Android ? AndroidPad : DesktopPad;
            var result = new KeyBinding[Keyboard.Length + pad.Length];
            Keyboard.CopyTo(result, 0);
            pad.CopyTo(result, Keyboard.Length);
            return result;
        }

        private static readonly KeyBinding[] Keyboard =
        {
            new KeyBinding(KeyCode.UpArrow, InputButton.Up), new KeyBinding(KeyCode.W, InputButton.Up),
            new KeyBinding(KeyCode.DownArrow, InputButton.Down), new KeyBinding(KeyCode.S, InputButton.Down),
            new KeyBinding(KeyCode.LeftArrow, InputButton.Left), new KeyBinding(KeyCode.A, InputButton.Left),
            new KeyBinding(KeyCode.RightArrow, InputButton.Right), new KeyBinding(KeyCode.D, InputButton.Right),
            new KeyBinding(KeyCode.Space, InputButton.Primary), new KeyBinding(KeyCode.J, InputButton.Primary),
            new KeyBinding(KeyCode.K, InputButton.Secondary), new KeyBinding(KeyCode.L, InputButton.Tertiary),
            new KeyBinding(KeyCode.I, InputButton.Quaternary), new KeyBinding(KeyCode.Return, InputButton.Start),
            new KeyBinding(KeyCode.Escape, InputButton.Back),
        };

        private static readonly KeyBinding[] DesktopPad =
        {
            new KeyBinding(KeyCode.JoystickButton0, InputButton.Primary),
            new KeyBinding(KeyCode.JoystickButton1, InputButton.Secondary),
            new KeyBinding(KeyCode.JoystickButton2, InputButton.Tertiary),
            new KeyBinding(KeyCode.JoystickButton3, InputButton.Quaternary),
            new KeyBinding(KeyCode.JoystickButton7, InputButton.Start), new KeyBinding(KeyCode.JoystickButton6, InputButton.Back),
        };

        private static readonly KeyBinding[] AndroidPad =
        {
            new KeyBinding(KeyCode.JoystickButton0, InputButton.Primary),
            new KeyBinding(KeyCode.JoystickButton1, InputButton.Secondary),
            new KeyBinding(KeyCode.JoystickButton2, InputButton.Tertiary),
            new KeyBinding(KeyCode.JoystickButton3, InputButton.Quaternary),
            new KeyBinding(KeyCode.JoystickButton10, InputButton.Start),
            new KeyBinding(KeyCode.JoystickButton11, InputButton.Back),
        };

        private static readonly KeyBinding[] ApplePad =
        {
            new KeyBinding(KeyCode.JoystickButton14, InputButton.Primary),
            new KeyBinding(KeyCode.JoystickButton13, InputButton.Secondary),
            new KeyBinding(KeyCode.JoystickButton15, InputButton.Tertiary),
            new KeyBinding(KeyCode.JoystickButton12, InputButton.Quaternary),
            new KeyBinding(KeyCode.JoystickButton0, InputButton.Start),
            new KeyBinding(KeyCode.JoystickButton4, InputButton.Up), new KeyBinding(KeyCode.JoystickButton5, InputButton.Right),
            new KeyBinding(KeyCode.JoystickButton6, InputButton.Down), new KeyBinding(KeyCode.JoystickButton7, InputButton.Left),
        };

        /// <inheritdoc />
        public void Edit(TextBuffer text)
        {
            if (ReferenceEquals(text, edited)) return;
            if (shown != null) backend.CloseScreenKeyboard();
            shown = null;
            edited = text;
            first = count = 0;
            if (text == null || !backend.HasScreenKeyboard) return;
            shown = text.ToString();
            backend.OpenScreenKeyboard(shown, text.Capacity);
        }

        /// <inheritdoc />
        public void Poll(ref RawInput input)
        {
            var result = new RawInput { Pointer = input.Pointer };
            if (edited != null) ReadTyping(ref result);
            if (!backend.HasFocus)
            {
                primary = -1;
                secondary = 0;
                input = result;
                return;
            }

            for (var i = 0; i < bound.Length; i++)
            {
                var (key, mask) = bound[i];
                if (backend.GetKey(key)) result.Held |= mask;
                if (backend.GetKeyDown(key)) result.Pressed |= mask;
                if (backend.GetKeyUp(key)) result.Released |= mask;
            }

            result.Axis = new float2(backend.GetAxis("Horizontal"), backend.GetAxis("Vertical"));
            if (backend.TouchCount > 0) ReadTouches(ref result);
            else ReadMouse(ref result);
            input = result;
        }

        // Allocates, as Unity hands typing out as strings; it only runs while a text field is edited.
        private void ReadTyping(ref RawInput result)
        {
            if (shown != null)
            {
                var state = backend.ReadScreenKeyboard(out var text);
                if (text != null && text != shown)
                {
                    var same = 0;
                    while (same < text.Length && same < shown.Length && text[same] == shown[same]) same++;
                    for (var i = same; i < shown.Length; i++) Wait('\b');
                    for (var i = same; i < text.Length; i++) Wait(text[i]);
                    shown = text;
                }

                if (state != ScreenKeyboardState.Open)
                {
                    if (state == ScreenKeyboardState.Done) Wait('\r');
                    else result.Pressed |= RawInput.Bit(InputButton.Back);
                    backend.CloseScreenKeyboard();
                    shown = null;
                }
            }
            else if (!backend.HasScreenKeyboard && backend.HasFocus)
            {
                var typed = backend.TypedCharacters;
                for (var i = 0; i < typed.Length; i++) Wait(typed[i]);
            }

            while (count > 0 && result.Typed.Add(waiting[first]))
            {
                first = (first + 1) % waiting.Length;
                count--;
            }
        }

        private void Wait(char character)
        {
            if (count == waiting.Length) return;
            waiting[(first + count) % waiting.Length] = character;
            count++;
        }

        private void ReadTouches(ref RawInput result)
        {
            var count = backend.TouchCount;
            var found = false;
            var handled = -1;
            for (var i = 0; i < count && primary >= 0 && !found; i++)
            {
                var touch = backend.GetTouch(i);
                if (touch.fingerId != primary) continue;
                found = true;
                handled = touch.fingerId;
                Report(touch, ref result);
            }

            // A primary finger that vanished without an end phase counts as lifted.
            if (!found) primary = -1;

            for (var i = 0; i < count; i++)
            {
                var touch = backend.GetTouch(i);
                if (touch.fingerId == handled) continue;
                var bit = 1UL << (touch.fingerId & 63);
                var ended = touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled;
                var unseen = (secondary & bit) == 0;
                // Only a new finger can take over: either it just began, or it began and ended within this frame.
                if (!found && unseen && (ended || touch.phase == TouchPhase.Began))
                {
                    found = true;
                    primary = touch.fingerId;
                    result.Pressed |= RawInput.Bit(InputButton.Pointer);
                    Report(touch, ref result);
                    continue;
                }

                if (ended) secondary &= ~bit;
                else secondary |= bit;
            }
        }

        private void Report(in Touch touch, ref RawInput result)
        {
            var button = RawInput.Bit(InputButton.Pointer);
            SetPointer(new float2(touch.position.x, touch.position.y), ref result);
            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
            {
                result.Released |= button;
                primary = -1;
            }
            else
            {
                result.Held |= button;
            }
        }

        private void ReadMouse(ref RawInput result)
        {
            primary = -1;
            secondary = 0;
            if (!backend.HasMouse) return;
            var button = RawInput.Bit(InputButton.Pointer);
            SetPointer(backend.MousePosition, ref result);
            if (backend.MouseHeld) result.Held |= button;
            if (backend.MouseDown) result.Pressed |= button;
            if (backend.MouseUp) result.Released |= button;
            result.Scroll = backend.MouseScroll;
        }

        private void SetPointer(float2 pixels, ref RawInput result)
        {
            var size = backend.ScreenSize;
            if (math.all(size > 0)) result.Pointer = pixels / size;
        }
    }
}
