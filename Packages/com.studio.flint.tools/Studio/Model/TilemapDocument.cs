using System;
using System.Collections.Generic;
using System.Text;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Studio
{
    /// <summary>
    /// A tilemap being painted. Cells are addressed on an endless grid; the map grows to hold what is painted and
    /// shrinks around it again, so nobody has to choose a size. Every change can be undone.
    /// </summary>
    public sealed class TilemapDocument
    {
        // Immutable: the painted rectangle in grid cells and the kinds.
        private sealed class State
        {
            public int2 Min;
            public int2 Size;
            /// <summary>Rows from the bottom; zero is empty, otherwise the kind index plus one.</summary>
            public byte[] Cells = new byte[0];
            public TileKind[] Kinds = new TileKind[0];

            public byte At(int2 cell)
            {
                var local = cell - Min;
                return math.all(local >= 0 & local < Size) ? Cells[local.y * Size.x + local.x] : (byte)0;
            }
        }

        // Where the grid's cell (0,0) starts, and the rest of the file's settings.
        private readonly float2 anchor;
        private History<State> history;

        private TilemapDocument(float tileSize, float2 anchor, short layer, State state)
        {
            TileSize = tileSize;
            Layer = layer;
            this.anchor = anchor;
            history = new History<State>(state, Write(state), () => Changed?.Invoke());
        }

        /// <summary>An empty map whose tiles are centered on whole multiples of the tile size.</summary>
        public static TilemapDocument Empty(float tileSize = 1)
        {
            if (!(tileSize > 0) || float.IsInfinity(tileSize)) throw new ArgumentOutOfRangeException(nameof(tileSize));
            return new TilemapDocument(tileSize, -tileSize * 0.5f, TileMapJson.DefaultLayer, new State());
        }

        /// <summary>Reads tilemap text. Throws <see cref="FlintAssetException"/> when it would not compile.</summary>
        public static TilemapDocument Parse(string json)
        {
            var asset = TileMapAsset.Load(TileMapJson.Compile(json));
            var tile = asset.TileSize;
            // Cell (0,0) is the one around the world origin, as in an empty map.
            var min = (int2)math.floor(asset.Origin / tile + 0.5f + 1e-4f);
            var state = new State { Min = asset.Size.x == 0 ? int2.zero : min, Size = asset.Size, Cells = new byte[asset.Size.x * asset.Size.y] };
            state.Kinds = new TileKind[asset.Kinds.Count];
            for (var i = 0; i < state.Kinds.Length; i++) state.Kinds[i] = asset.Kinds[i];
            for (var y = 0; y < asset.Size.y; y++)
            for (var x = 0; x < asset.Size.x; x++)
                state.Cells[y * asset.Size.x + x] = (byte)(asset.KindAt(new int2(x, y)) + 1);
            return new TilemapDocument(tile, asset.Origin - (float2)min * tile, asset.Layer, state);
        }

        /// <summary>A document holding <paramref name="current"/> while the file still holds <paramref name="saved"/>.</summary>
        public static TilemapDocument Restore(string current, string saved)
        {
            var document = Parse(current);
            document.history.SetSaved(saved);
            return document;
        }

        /// <summary>Raised after every change, undo and redo.</summary>
        public event Action Changed;

        /// <summary>Side of a tile in world units.</summary>
        public float TileSize { get; }
        /// <summary>Sorting layer of the tiles.</summary>
        public short Layer { get; }
        /// <summary>The kinds of tile.</summary>
        public IReadOnlyList<TileKind> Kinds => history.State.Kinds;
        /// <summary>Lower left painted cell.</summary>
        public int2 Min => history.State.Min;
        /// <summary>Width and height of the painted rectangle.</summary>
        public int2 Size => history.State.Size;
        /// <summary>Whether there is neither a tile nor a kind.</summary>
        public bool IsEmpty => history.State.Cells.Length == 0 && history.State.Kinds.Length == 0;
        /// <summary>Whether the text differs from what was loaded or saved.</summary>
        public bool IsDirty => history.IsDirty;
        /// <summary>Whether <see cref="Undo"/> would do something.</summary>
        public bool CanUndo => history.Depth > 0;
        /// <summary>Whether <see cref="Redo"/> would do something.</summary>
        public bool CanRedo => history.CanRedo;
        /// <summary>Name of the change to undo, or null.</summary>
        public string UndoName => history.UndoName;
        /// <summary>Name of the change to redo, or null.</summary>
        public string RedoName => history.RedoName;
        internal int UndoDepth => history.Depth;

        /// <summary>The cell that contains a world point.</summary>
        public int2 CellAt(float2 world) => (int2)math.floor((world - anchor) / TileSize);

        /// <summary>World position of a cell's lower left corner.</summary>
        public float2 CellMin(int2 cell) => anchor + (float2)cell * TileSize;

        /// <summary>The kind index in a cell, or -1.</summary>
        public int KindAt(int2 cell) => history.State.At(cell) - 1;

        /// <summary>
        /// Adds a kind and returns its index. A sprite that already is a kind keeps its index and solidity.
        /// </summary>
        public int AddKind(string sprite, bool solid)
        {
            if (string.IsNullOrEmpty(sprite)) throw new ArgumentException("A tile needs a sprite.", nameof(sprite));
            var kinds = history.State.Kinds;
            for (var i = 0; i < kinds.Length; i++)
                if (kinds[i].Sprite == sprite) return i;
            if (kinds.Length >= TileMapAsset.MaxKinds) throw new FlintAssetException($"A map has at most {TileMapAsset.MaxKinds} kinds of tile.");
            var next = new TileKind[kinds.Length + 1];
            Array.Copy(kinds, next, kinds.Length);
            next[kinds.Length] = new TileKind(sprite, solid);
            Apply("Add tile", WithKinds(next));
            return kinds.Length;
        }

        /// <summary>Takes a kind out of the map, as one step: its cells become empty and the kinds after it move up.</summary>
        public void RemoveKind(int kind)
        {
            if ((uint)kind >= (uint)history.State.Kinds.Length) throw new ArgumentOutOfRangeException(nameof(kind));
            var old = history.State;
            var kinds = new TileKind[old.Kinds.Length - 1];
            Array.Copy(old.Kinds, kinds, kind);
            Array.Copy(old.Kinds, kind + 1, kinds, kind, kinds.Length - kind);
            var cells = new byte[old.Cells.Length];
            // A cell holds the number of its kind, counted from one; zero is empty.
            for (var i = 0; i < cells.Length; i++)
                cells[i] = old.Cells[i] == kind + 1 ? (byte)0 : old.Cells[i] > kind + 1 ? (byte)(old.Cells[i] - 1) : old.Cells[i];
            Apply("Remove tile", Trim(new State { Min = old.Min, Size = old.Size, Cells = cells, Kinds = kinds }));
        }

        /// <summary>Changes whether a kind stops bodies.</summary>
        public void SetSolid(int kind, bool solid)
        {
            if ((uint)kind >= (uint)history.State.Kinds.Length) throw new ArgumentOutOfRangeException(nameof(kind));
            var next = (TileKind[])history.State.Kinds.Clone();
            next[kind] = new TileKind(next[kind].Sprite, solid, next[kind].Auto);
            Apply("Set solid", WithKinds(next));
        }

        /// <summary>Puts a kind into cells, or empties them with -1.</summary>
        public void Paint(IEnumerable<int2> cells, int kind)
        {
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (kind < -1 || kind >= history.State.Kinds.Length) throw new ArgumentOutOfRangeException(nameof(kind));
            var old = history.State;
            var value = (byte)(kind + 1);
            var changes = new List<int2>();
            foreach (var cell in cells)
                if (old.At(cell) != value) changes.Add(cell);
            if (changes.Count == 0) return;

            // The painted rectangle grows to hold the new tiles, then shrinks to what is left.
            var min = old.Min;
            var max = old.Min + old.Size - 1;
            var any = old.Cells.Length > 0;
            if (kind >= 0)
            {
                foreach (var cell in changes)
                {
                    min = any ? math.min(min, cell) : cell;
                    max = any ? math.max(max, cell) : cell;
                    any = true;
                }
            }

            var size = any ? max - min + 1 : int2.zero;
            if (math.any(size > TileMapAsset.MaxSide) || (long)size.x * size.y > TileMapAsset.MaxCells)
                throw new FlintAssetException($"The map would become {size.x} x {size.y} tiles, which is too large.");
            var next = Crop(old, min, size);
            foreach (var cell in changes)
            {
                var local = cell - min;
                if (math.all(local >= 0 & local < size)) next.Cells[local.y * size.x + local.x] = value;
            }

            Apply(kind < 0 ? "Erase" : "Paint", Trim(next));
        }

        /// <summary>Paints the rectangle spanned by two cells.</summary>
        public void Rectangle(int2 a, int2 b, int kind)
        {
            int2 low = math.min(a, b), high = math.max(a, b);
            var size = high - low + 1;
            if (math.any(size > TileMapAsset.MaxSide) || (long)size.x * size.y > TileMapAsset.MaxCells)
                throw new FlintAssetException("The rectangle is too large.");
            var cells = new List<int2>(size.x * size.y);
            for (var y = low.y; y <= high.y; y++)
            for (var x = low.x; x <= high.x; x++)
                cells.Add(new int2(x, y));
            Paint(cells, kind);
        }

        /// <summary>
        /// Replaces the connected area of equal cells around a start cell, staying inside the painted rectangle. Outside
        /// it only the start cell is painted.
        /// </summary>
        public void Flood(int2 start, int kind)
        {
            var state = history.State;
            var local = start - state.Min;
            if (!math.all(local >= 0 & local < state.Size))
            {
                Paint(new[] { start }, kind);
                return;
            }

            var from = state.At(start);
            if (from == kind + 1) return;
            var seen = new HashSet<int2> { start };
            var open = new Stack<int2>();
            open.Push(start);
            while (open.Count > 0)
            {
                var cell = open.Pop();
                foreach (var step in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
                {
                    var next = cell + step;
                    var inside = next - state.Min;
                    if (math.all(inside >= 0 & inside < state.Size) && state.At(next) == from && seen.Add(next)) open.Push(next);
                }
            }

            Paint(seen, kind);
        }

        /// <summary>The cells of a line from one cell to another, each touching the next.</summary>
        public static IEnumerable<int2> Line(int2 from, int2 to)
        {
            var distance = to - from;
            var steps = math.cmax(math.abs(distance));
            for (var i = 0; i <= steps; i++)
                yield return steps == 0 ? from : from + (int2)math.floor((float2)distance * i / steps + 0.5f);
        }

        /// <summary>Makes every change until the result is disposed one undo step.</summary>
        public IDisposable Gesture(string name) => history.Gesture(name);
        /// <summary>Reverts the latest change.</summary>
        public void Undo() => history.Undo();
        /// <summary>Applies the latest reverted change again.</summary>
        public void Redo() => history.Redo();
        /// <summary>Remembers the current text as saved.</summary>
        public void MarkSaved() => history.MarkSaved();
        /// <summary>The tilemap file text.</summary>
        public string ToJson() => history.Text;
        /// <summary>The binary tilemap.</summary>
        public byte[] Compile() => TileMapJson.Compile(history.Text);

        private void Apply(string name, State state)
        {
            var text = Write(state);
            if (text != history.Text) history.Apply(name, state, text);
        }

        private State WithKinds(TileKind[] kinds) =>
            new State { Min = history.State.Min, Size = history.State.Size, Cells = history.State.Cells, Kinds = kinds };

        private static State Crop(State source, int2 min, int2 size)
        {
            var result = new State { Min = min, Size = size, Cells = new byte[size.x * size.y], Kinds = source.Kinds };
            for (var y = 0; y < size.y; y++)
            for (var x = 0; x < size.x; x++)
                result.Cells[y * size.x + x] = source.At(min + new int2(x, y));
            return result;
        }

        private static State Trim(State state)
        {
            int2 low = int.MaxValue, high = int.MinValue;
            for (var y = 0; y < state.Size.y; y++)
            for (var x = 0; x < state.Size.x; x++)
            {
                if (state.Cells[y * state.Size.x + x] == 0) continue;
                low = math.min(low, new int2(x, y));
                high = math.max(high, new int2(x, y));
            }

            if (low.x > high.x) return new State { Kinds = state.Kinds };
            var size = high - low + 1;
            return math.all(size == state.Size) ? state : Crop(state, state.Min + low, size);
        }

        // One row per line, so that version control shows which rows changed.
        private string Write(State state)
        {
            var origin = state.Size.x == 0 ? anchor : CellMin(state.Min);
            var to = new StringBuilder("{\n  \"format\": \"flint.tilemap\",\n  \"version\": 1,\n  \"tileSize\": ")
                .Append(SceneValue.Number(TileSize)).Append(",\n  \"origin\": ").Append(SceneValue.Vector(origin.x, origin.y))
                .Append(",\n  \"layer\": ").Append(SceneValue.Number(Layer)).Append(",\n  \"tiles\": [");
            for (var i = 0; i < state.Kinds.Length; i++)
            {
                to.Append(i == 0 ? "\n    {\"sprite\": " : ",\n    {\"sprite\": ");
                SceneValue.Quote(to, state.Kinds[i].Sprite);
                to.Append(", \"solid\": ").Append(state.Kinds[i].Solid ? "true" : "false");
                if (state.Kinds[i].Auto) to.Append(", \"auto\": true");
                to.Append('}');
            }

            to.Append(state.Kinds.Length == 0 ? "],\n  \"rows\": [" : "\n  ],\n  \"rows\": [");
            for (var y = state.Size.y - 1; y >= 0; y--)
            {
                to.Append(y == state.Size.y - 1 ? "\n    \"" : ",\n    \"");
                for (var x = 0; x < state.Size.x; x++)
                {
                    var cell = state.Cells[y * state.Size.x + x];
                    to.Append(cell == 0 ? TileMapJson.Empty : TileMapJson.Symbols[cell - 1]);
                }

                to.Append('"');
            }

            return to.Append(state.Size.y == 0 ? "]\n}\n" : "\n  ]\n}\n").ToString();
        }
    }
}
