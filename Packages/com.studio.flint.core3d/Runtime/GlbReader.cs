using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Flint.Core;
using Unity.Mathematics;

namespace Flint.Core3D
{
    /// <summary>What a model file holds: one mesh, and a material when the mesh is textured.</summary>
    public sealed class GlbModel
    {
        internal GlbModel(MeshAsset mesh, MaterialAsset material)
        {
            Mesh = mesh;
            Material = material;
        }

        /// <summary>The geometry of the whole scene of the file.</summary>
        public MeshAsset Mesh { get; }
        /// <summary>The texture, or null when the model has only colours.</summary>
        public MaterialAsset Material { get; }
    }

    /// <summary>
    /// Reads the part of binary glTF 2.0 (.glb) that Flint draws, for tools: static triangles with positions, normals,
    /// one set of texture coordinates and vertex colours, placed by the nodes of the scene, base colour factors and one
    /// embedded PNG or JPEG texture. The parts become one mesh in Flint's coordinates (z is turned around, so that what
    /// faced the viewer of the file faces a camera that looks along +z). Skins, animations, morph targets, sparse
    /// accessors, required extensions, transparency and anything outside the file are refused with a message.
    /// </summary>
    public static class GlbReader
    {
        private const uint Magic = 0x46546C67;
        private const uint JsonChunk = 0x4E4F534A;
        private const uint BinaryChunk = 0x004E4942;

        /// <summary>Reads a model. Throws <see cref="FlintAssetException"/> for anything broken or unsupported.</summary>
        public static GlbModel Read(byte[] file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            if (file.Length < 20 || Word(file, 0) != Magic) throw new FlintAssetException("Not a binary glTF (.glb) file.");
            if (Word(file, 4) != 2) throw new FlintAssetException($"glTF version {Word(file, 4)} is not supported, only 2.");
            if (Word(file, 8) != (uint)file.Length) throw new FlintAssetException("The length in the header is not the length of the file.");

            string json = null;
            var binary = new ArraySegment<byte>(Array.Empty<byte>());
            var at = 12;
            while (at + 8 <= file.Length)
            {
                var length = Word(file, at);
                var type = Word(file, at + 4);
                at += 8;
                if (length > (uint)(file.Length - at)) throw new FlintAssetException("A chunk's length runs past the file.");
                if (type == JsonChunk && json == null) json = Encoding.UTF8.GetString(file, at, (int)length);
                else if (type == BinaryChunk && binary.Count == 0) binary = new ArraySegment<byte>(file, at, (int)length);
                at += (int)length;
            }

            if (json == null) throw new FlintAssetException("The file has no JSON chunk.");
            return new Model(JsonParser.Parse(json), binary).Build();
        }

        private static uint Word(byte[] data, int at) =>
            (uint)(data[at] | data[at + 1] << 8 | data[at + 2] << 16 | data[at + 3] << 24);

        private sealed class Model
        {
            private const int MaxDepth = 32;

            private readonly JsonValue root;
            private readonly ArraySegment<byte> binary;
            private readonly List<float3> positions = new List<float3>();
            private readonly List<float3> normals = new List<float3>();
            private readonly List<float2> uvs = new List<float2>();
            private readonly List<uint> colors = new List<uint>();
            private readonly List<int> indices = new List<int>();
            private readonly HashSet<int> visited = new HashSet<int>();
            // The image every part uses: -2 before the first part, -1 for none.
            private int image = -2;

            public Model(JsonValue root, ArraySegment<byte> binary)
            {
                this.root = root;
                this.binary = binary;
            }

            public GlbModel Build()
            {
                Require(root, JsonKind.Object, "the document");
                var required = root.Member("extensionsRequired");
                if (required != null && required.Items != null && required.Items.Count > 0)
                    throw new FlintAssetException($"The file requires the extension '{required.Items[0].Text}', which is not supported.");
                if (Length("animations") > 0) throw new FlintAssetException("An animation is not supported; export the model without.");

                if (Length("scenes") == 0) throw new FlintAssetException("The file has no scene.");
                var scene = Item("scenes", Int(root, "scene", 0));
                foreach (var node in Array(scene, "nodes")) Visit(Whole(node, "a node number"), float4x4.identity, 0);
                if (indices.Count == 0) throw new FlintAssetException("The scene has no triangles.");

                var mesh = Checked(() => new MeshAsset(positions.ToArray(), normals.ToArray(), uvs.ToArray(), colors.ToArray(), indices.ToArray()));
                return new GlbModel(mesh, image < 0 ? null : Picture(image));
            }

            private void Visit(int number, float4x4 parent, int depth)
            {
                if (depth > MaxDepth || !visited.Add(number)) throw new FlintAssetException($"Node {number} appears twice or too deep.");
                var node = Item("nodes", number);
                if (node.Member("skin") != null) throw new FlintAssetException("A skin is not supported; export the model without.");
                var world = math.mul(parent, Local(node));
                if (node.Member("mesh") != null)
                {
                    var mesh = Item("meshes", Int(node, "mesh", 0));
                    foreach (var primitive in Array(mesh, "primitives")) Add(primitive, world);
                }

                foreach (var child in Array(node, "children")) Visit(Whole(child, "a node number"), world, depth + 1);
            }

            private static float4x4 Local(JsonValue node)
            {
                var matrix = Numbers(node, "matrix", 16, null);
                if (matrix != null)
                    // Written column after column.
                    return new float4x4(
                        new float4(matrix[0], matrix[1], matrix[2], matrix[3]), new float4(matrix[4], matrix[5], matrix[6], matrix[7]),
                        new float4(matrix[8], matrix[9], matrix[10], matrix[11]), new float4(matrix[12], matrix[13], matrix[14], matrix[15]));
                var t = Numbers(node, "translation", 3, new float[] { 0, 0, 0 });
                var r = Numbers(node, "rotation", 4, new float[] { 0, 0, 0, 1 });
                var s = Numbers(node, "scale", 3, new float[] { 1, 1, 1 });
                return float4x4.TRS(new float3(t[0], t[1], t[2]), math.normalizesafe(new quaternion(r[0], r[1], r[2], r[3])),
                    new float3(s[0], s[1], s[2]));
            }

            private void Add(JsonValue primitive, float4x4 world)
            {
                if (Int(primitive, "mode", 4) != 4) throw new FlintAssetException("Only triangles are supported, not points, lines or strips.");
                if (primitive.Member("targets") != null) throw new FlintAssetException("A morph target is not supported.");
                var attributes = Member(primitive, "attributes", JsonKind.Object);
                var points = Read(Int(attributes, "POSITION", -1), 3, true);
                var count = points.Length / 3;
                var written = Optional(attributes, "NORMAL", 3, count, true);
                var coordinates = Optional(attributes, "TEXCOORD_0", 2, count, false);
                var painted = Optional(attributes, "COLOR_0", 0, count, false);

                var factor = new float4(1);
                var texture = -1;
                if (primitive.Member("material") != null) Material(Item("materials", Int(primitive, "material", 0)), out factor, out texture);
                if (image != -2 && image != texture) throw new FlintAssetException("Every part of a model needs the same one texture, or none.");
                image = texture;
                if (texture >= 0 && coordinates == null) throw new FlintAssetException("A textured part has no texture coordinates.");

                var triangles = primitive.Member("indices") == null ? null : Indices(Int(primitive, "indices", 0), count);
                var corners = triangles?.Length ?? count;
                if (corners % 3 != 0 || corners == 0) throw new FlintAssetException($"{corners} corners do not make triangles of three.");

                var rotation = new float3x3(world);
                var determinant = math.determinant(rotation);
                // Normals follow the surface, also under uneven scale and mirroring.
                var upright = math.abs(determinant) > 1e-20f ? math.transpose(math.inverse(rotation)) : rotation;
                // Without normals the triangles are flat, so each corner is its own vertex.
                var flat = written == null;
                var first = positions.Count;
                var added = flat ? corners : count;
                if ((long)first + added > MeshAsset.MaxVertices) throw new FlintAssetException($"A model has at most {MeshAsset.MaxVertices} vertices.");
                for (var i = 0; i < added; i++)
                {
                    var from = flat && triangles != null ? triangles[i] : i;
                    var point = math.transform(world, new float3(points[from * 3], points[from * 3 + 1], points[from * 3 + 2]));
                    positions.Add(new float3(point.x, point.y, -point.z));
                    var normal = float3.zero;
                    if (!flat)
                    {
                        normal = math.normalizesafe(math.mul(upright, new float3(written[from * 3], written[from * 3 + 1], written[from * 3 + 2])));
                        normal.z = -normal.z;
                    }

                    normals.Add(normal);
                    uvs.Add(coordinates == null ? float2.zero : new float2(coordinates[from * 2], 1 - coordinates[from * 2 + 1]));
                    colors.Add(Paint(painted, count, from, factor));
                }

                for (var corner = 0; corner < corners; corner += 3)
                {
                    var a = first + (flat || triangles == null ? corner : triangles[corner]);
                    var b = first + (flat || triangles == null ? corner + 1 : triangles[corner + 1]);
                    var c = first + (flat || triangles == null ? corner + 2 : triangles[corner + 2]);
                    // Counter clockwise in the file is clockwise here; a mirroring node turns it around once more.
                    if (determinant >= 0) (b, c) = (c, b);
                    indices.Add(a);
                    indices.Add(b);
                    indices.Add(c);
                    if (!flat) continue;
                    var face = math.normalizesafe(math.cross(positions[b] - positions[a], positions[c] - positions[a]));
                    normals[a] = normals[b] = normals[c] = face;
                }
            }

            // Colours are linear in the file; the engine draws in gamma space.
            private static uint Paint(float[] painted, int count, int vertex, float4 factor)
            {
                var color = factor;
                if (painted != null)
                {
                    var width = painted.Length / count;
                    var at = vertex * width;
                    color *= new float4(painted[at], painted[at + 1], painted[at + 2], width == 4 ? painted[at + 3] : 1);
                }

                color = math.saturate(color);
                var rgb = math.select(1.055f * math.pow(color.xyz, 1 / 2.4f) - 0.055f, color.xyz * 12.92f, color.xyz <= 0.0031308f);
                var bytes = (uint4)math.round(new float4(rgb, color.w) * 255);
                return bytes.x | bytes.y << 8 | bytes.z << 16 | bytes.w << 24;
            }

            private void Material(JsonValue material, out float4 factor, out int texture)
            {
                factor = new float4(1);
                texture = -1;
                var mode = material.Member("alphaMode");
                if (mode != null && mode.Text != "OPAQUE") throw new FlintAssetException("Meshes are opaque; transparency is not supported.");
                var surface = material.Member("pbrMetallicRoughness");
                if (surface == null) return;
                var color = Numbers(surface, "baseColorFactor", 4, null);
                if (color != null) factor = new float4(color[0], color[1], color[2], 1);
                var map = surface.Member("baseColorTexture");
                if (map == null) return;
                if (Int(map, "texCoord", 0) != 0) throw new FlintAssetException("Only the first set of texture coordinates is supported.");
                texture = Int(Item("textures", Int(map, "index", 0)), "source", -1);
            }

            private MaterialAsset Picture(int number)
            {
                var picture = Item("images", number);
                if (picture.Member("bufferView") == null) throw new FlintAssetException("A texture has to be inside the file, not linked.");
                var type = picture.Member("mimeType")?.Text;
                View(Int(picture, "bufferView", 0), out var start, out var length, out _);
                var data = new byte[length];
                System.Array.Copy(binary.Array, binary.Offset + start, data, 0, length);
                if (type != "image/png" && type != "image/jpeg" || !MaterialAsset.IsPicture(data))
                    throw new FlintAssetException("A texture has to be a PNG or JPEG picture.");
                return new MaterialAsset(data);
            }

            private float[] Optional(JsonValue attributes, string name, int width, int count, bool floatsOnly)
            {
                if (attributes.Member(name) == null) return null;
                var values = Read(Int(attributes, name, 0), width, floatsOnly);
                var found = width != 0 ? values.Length / width : values.Length % count == 0 && values.Length / count >= 3 ? count : -1;
                if (found != count) throw new FlintAssetException($"{name} does not have one value for each of the {count} vertices.");
                return values;
            }

            // The numbers of an accessor, with whole numbers read as fractions of their range. Width 0 takes three or four.
            private float[] Read(int number, int width, bool floatsOnly)
            {
                var accessor = Open(number, out var type, out var components, out var count, out var start, out var stride);
                if (width != 0 ? components != width : components < 3)
                    throw new FlintAssetException($"Accessor {number} has {components} components.");
                var normalized = accessor.Member("normalized")?.Boolean ?? false;
                if (type != 5126 && (floatsOnly || !normalized || type != 5121 && type != 5123))
                    throw new FlintAssetException($"Accessor {number} has a component type that is not supported here.");
                var size = Size(type);
                var values = new float[count * components];
                for (var i = 0; i < count; i++)
                    for (var c = 0; c < components; c++)
                    {
                        var at = binary.Offset + start + i * stride + c * size;
                        values[i * components + c] = type == 5126 ? math.asfloat(Word(binary.Array, at))
                            : type == 5121 ? binary.Array[at] / 255f
                            : (binary.Array[at] | binary.Array[at + 1] << 8) / 65535f;
                    }

                return values;
            }

            private int[] Indices(int number, int vertices)
            {
                Open(number, out var type, out var components, out var count, out var start, out var stride);
                if (components != 1 || type != 5121 && type != 5123 && type != 5125)
                    throw new FlintAssetException($"Accessor {number} does not hold indices.");
                var values = new int[count];
                for (var i = 0; i < count; i++)
                {
                    var at = binary.Offset + start + i * stride;
                    var value = type == 5121 ? binary.Array[at]
                        : type == 5123 ? (uint)(binary.Array[at] | binary.Array[at + 1] << 8)
                        : Word(binary.Array, at);
                    if (value >= (uint)vertices) throw new FlintAssetException($"An index of accessor {number} is {value}, beyond the vertices.");
                    values[i] = (int)value;
                }

                return values;
            }

            private JsonValue Open(int number, out int type, out int components, out int count, out int start, out int stride)
            {
                var accessor = Item("accessors", number);
                if (accessor.Member("sparse") != null) throw new FlintAssetException("A sparse accessor is not supported.");
                if (accessor.Member("bufferView") == null) throw new FlintAssetException($"Accessor {number} has no data.");
                type = Int(accessor, "componentType", 0);
                var shape = Member(accessor, "type", JsonKind.String).Text;
                components = shape == "SCALAR" ? 1 : shape == "VEC2" ? 2 : shape == "VEC3" ? 3 : shape == "VEC4" ? 4
                    : throw new FlintAssetException($"Accessor {number} is a {shape}, which is not supported.");
                count = Int(accessor, "count", 0);
                var offset = Int(accessor, "byteOffset", 0);
                View(Int(accessor, "bufferView", 0), out var viewStart, out var viewLength, out stride);
                var element = Size(type) * components;
                if (stride == 0) stride = element;
                if (count < 1 || offset < 0 || stride < element || offset + (long)(count - 1) * stride + element > viewLength)
                    throw new FlintAssetException($"Accessor {number} reaches outside its data.");
                start = viewStart + offset;
                return accessor;
            }

            private void View(int number, out int start, out int length, out int stride)
            {
                var view = Item("bufferViews", number);
                if (Int(view, "buffer", 0) != 0 || Length("buffers") != 1 || Item("buffers", 0).Member("uri") != null)
                    throw new FlintAssetException("All data has to be inside the file.");
                start = Int(view, "byteOffset", 0);
                length = Int(view, "byteLength", 0);
                stride = Int(view, "byteStride", 0);
                if (start < 0 || length < 0 || (long)start + length > binary.Count)
                    throw new FlintAssetException($"Buffer view {number} reaches outside the data.");
            }

            private static int Size(int type) =>
                type == 5121 || type == 5120 ? 1 : type == 5123 || type == 5122 ? 2 : type == 5125 || type == 5126 ? 4
                    : throw new FlintAssetException($"Component type {type} is unknown.");

            private int Length(string list) => root.Member(list)?.Items?.Count ?? 0;

            private JsonValue Item(string list, int number)
            {
                var items = root.Member(list)?.Items;
                if (items == null || (uint)number >= (uint)items.Count) throw new FlintAssetException($"There is no number {number} in {list}.");
                Require(items[number], JsonKind.Object, $"an entry of {list}");
                return items[number];
            }

            private static readonly List<JsonValue> Empty = new List<JsonValue>();

            private static List<JsonValue> Array(JsonValue parent, string key)
            {
                var value = parent.Member(key);
                if (value == null) return Empty;
                Require(value, JsonKind.Array, key);
                return value.Items;
            }

            private static JsonValue Member(JsonValue parent, string key, JsonKind kind)
            {
                var value = parent.Member(key) ?? throw new FlintAssetException($"Line {parent.Line}: '{key}' is missing.");
                Require(value, kind, key);
                return value;
            }

            private static int Int(JsonValue parent, string key, int fallback)
            {
                var value = parent.Member(key);
                return value == null ? fallback : Whole(value, key);
            }

            private static int Whole(JsonValue value, string what) =>
                value.Kind == JsonKind.Number && int.TryParse(value.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                    ? number
                    : throw new FlintAssetException($"Line {value.Line}: {what} must be a whole number.");

            private static float[] Numbers(JsonValue parent, string key, int count, float[] fallback)
            {
                var value = parent.Member(key);
                if (value == null) return fallback;
                if (value.Kind != JsonKind.Array || value.Items.Count != count)
                    throw new FlintAssetException($"Line {value.Line}: {key} needs {count} numbers.");
                var numbers = new float[count];
                for (var i = 0; i < count; i++)
                    if (value.Items[i].Kind != JsonKind.Number
                        || !float.TryParse(value.Items[i].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]))
                        throw new FlintAssetException($"Line {value.Line}: {key} needs {count} numbers.");
                return numbers;
            }

            private static void Require(JsonValue value, JsonKind kind, string what)
            {
                if (value.Kind != kind) throw new FlintAssetException($"Line {value.Line}: {what} must be of kind {kind}.");
            }

            private static MeshAsset Checked(Func<MeshAsset> create)
            {
                try
                {
                    return create();
                }
                catch (ArgumentException exception)
                {
                    throw new FlintAssetException(exception.Message, exception);
                }
            }
        }
    }
}
