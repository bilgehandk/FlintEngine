using System;
using System.Collections.Generic;

namespace Flint.Core
{
    /// <summary>
    /// Handle of an action of an <see cref="InputMap"/>: its bit in the masks of <see cref="InputState"/>. The default
    /// value is "no action", which is never down.
    /// </summary>
    public readonly struct InputActionId
    {
        /// <summary>The mask bit.</summary>
        public readonly ulong Mask;

        internal InputActionId(ulong mask) => Mask = mask;
    }

    /// <summary>One action of an input map.</summary>
    public sealed class InputAction
    {
        internal InputAction(string name, IReadOnlyList<string> keys, int bit, bool builtIn)
        {
            Name = name;
            Keys = keys;
            Id = new InputActionId(1UL << bit);
            IsBuiltIn = builtIn;
        }

        /// <summary>The name: that of an <see cref="InputButton"/>, or one of the game's own.</summary>
        public string Name { get; }
        /// <summary>Names of the platform's keys and pad buttons, as the platform layer knows them.</summary>
        public IReadOnlyList<string> Keys { get; }
        /// <summary>The handle to ask the input state with.</summary>
        public InputActionId Id { get; }
        /// <summary>Whether it is one of the <see cref="InputButton"/> values.</summary>
        public bool IsBuiltIn { get; }
    }

    /// <summary>
    /// Which keys press what: the keys of built-in buttons and actions of the game's own, read from a compiled
    /// <c>input.json</c>. Built-in buttons keep their meaning; own actions take the bits the buttons leave free.
    /// </summary>
    public sealed class InputMap
    {
        /// <summary>How many actions of its own a game may have.</summary>
        public const int MaxOwnActions = 64 - FirstOwnBit;

        // Room is left for more built-in buttons below.
        private const int FirstOwnBit = 16;

        private readonly InputAction[] actions;
        private readonly Dictionary<string, InputActionId> byName = new Dictionary<string, InputActionId>(StringComparer.Ordinal);

        internal InputMap(IReadOnlyList<string> names, IReadOnlyList<IReadOnlyList<string>> keys)
        {
            foreach (InputButton button in Enum.GetValues(typeof(InputButton)))
                byName.Add(button.ToString(), new InputActionId(RawInput.Bit(button)));
            actions = new InputAction[names.Count];
            var own = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < actions.Length; i++)
            {
                var name = names[i];
                if (string.IsNullOrEmpty(name) || !seen.Add(name))
                    throw new FlintAssetException($"Action {i} has no name or a name that is taken.");
                foreach (var key in keys[i])
                    if (string.IsNullOrEmpty(key)) throw new FlintAssetException($"Action '{name}' has a key without a name.");
                var builtIn = byName.TryGetValue(name, out var button);
                if (!builtIn && own == MaxOwnActions)
                    throw new FlintAssetException($"There is room for {MaxOwnActions} actions besides the built-in buttons.");
                var bit = builtIn ? Bit(button.Mask) : FirstOwnBit + own++;
                actions[i] = new InputAction(name, keys[i], bit, builtIn);
                if (!builtIn) byName.Add(name, actions[i].Id);
            }
        }

        /// <summary>Number of actions the file lists.</summary>
        public int Count => actions.Length;

        /// <summary>An action the file lists, in file order.</summary>
        public InputAction this[int index] => actions[index];

        /// <summary>Looks up an action, or a built-in button whether the file lists it or not.</summary>
        public bool TryFind(string name, out InputActionId action)
        {
            action = default;
            return name != null && byName.TryGetValue(name, out action);
        }

        /// <summary>Like <see cref="TryFind"/>, and throws when there is no such action.</summary>
        public InputActionId Find(string name) =>
            TryFind(name, out var action) ? action : throw new ArgumentException($"There is no action called '{name}'.", nameof(name));

        /// <summary>The map as a content file.</summary>
        public byte[] ToBytes() => ContentFormat.Pack(ContentFormat.InputKind, writer =>
        {
            writer.Int32(actions.Length);
            foreach (var action in actions)
            {
                writer.String(action.Name);
                writer.Int32(action.Keys.Count);
                foreach (var key in action.Keys) writer.String(key);
            }
        });

        /// <summary>Reads a map written by <see cref="ToBytes"/>.</summary>
        public static InputMap Load(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            var reader = ContentFormat.Open(bytes, ContentFormat.InputKind);
            var names = new string[reader.Count("action", 6)];
            var keys = new IReadOnlyList<string>[names.Length];
            for (var i = 0; i < names.Length; i++)
            {
                names[i] = reader.String();
                var list = new string[reader.Count("key", 2)];
                for (var k = 0; k < list.Length; k++) list[k] = reader.String();
                keys[i] = list;
            }

            reader.End();
            return new InputMap(names, keys);
        }

        private static int Bit(ulong mask)
        {
            var bit = 0;
            while ((mask >>= 1) != 0) bit++;
            return bit;
        }
    }
}
