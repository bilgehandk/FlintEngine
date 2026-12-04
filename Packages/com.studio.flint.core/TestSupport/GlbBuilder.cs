using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Flint.TestSupport
{
    /// <summary>Writes small binary glTF files for tests: one buffer, accessors numbered in the order they are added.</summary>
    public sealed class GlbBuilder
    {
        private readonly MemoryStream binary = new MemoryStream();
        private readonly List<string> views = new List<string>();
        private readonly List<string> accessors = new List<string>();

        /// <summary>The entries of "meshes".</summary>
        public string Meshes;
        /// <summary>The entries of "nodes".</summary>
        public string Nodes = @"{ ""mesh"": 0 }";
        /// <summary>The node numbers of the scene.</summary>
        public string SceneNodes = "0";
        /// <summary>The entries of "materials", or null.</summary>
        public string Materials;
        /// <summary>The entries of "textures", or null.</summary>
        public string Textures;
        /// <summary>The entries of "images", or null.</summary>
        public string Images;
        /// <summary>Further members of the document, each starting with a comma.</summary>
        public string Extra = "";

        /// <summary>Adds data as a buffer view and returns its number.</summary>
        public int View(byte[] data, int stride = 0)
        {
            while (binary.Length % 4 != 0) binary.WriteByte(0);
            var strided = stride > 0 ? $@", ""byteStride"": {stride}" : "";
            views.Add($@"{{ ""buffer"": 0, ""byteOffset"": {binary.Length}, ""byteLength"": {data.Length}{strided} }}");
            binary.Write(data, 0, data.Length);
            return views.Count - 1;
        }

        /// <summary>Adds an accessor and returns its number.</summary>
        public int Accessor(int view, int componentType, string type, int count, bool normalized = false, int offset = 0, string extra = "")
        {
            accessors.Add($@"{{ ""bufferView"": {view}, ""byteOffset"": {offset}, ""componentType"": {componentType}, ""type"": ""{type}"", " +
                          $@"""count"": {count}, ""normalized"": {(normalized ? "true" : "false")}{extra} }}");
            return accessors.Count - 1;
        }

        /// <summary>Adds float data with its accessor.</summary>
        public int Floats(string type, params float[] values)
        {
            var width = type == "VEC2" ? 2 : type == "VEC3" ? 3 : type == "VEC4" ? 4 : 1;
            var bytes = new byte[values.Length * 4];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            return Accessor(View(bytes), 5126, type, values.Length / width);
        }

        /// <summary>Adds 16 bit indices with their accessor.</summary>
        public int Shorts(params ushort[] values)
        {
            var bytes = new byte[values.Length * 2];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            return Accessor(View(bytes), 5123, "SCALAR", values.Length);
        }

        /// <summary>The JSON part as it will be written.</summary>
        public string Json()
        {
            var parts = new List<string>
            {
                @"""asset"": { ""version"": ""2.0"" }",
                @"""scene"": 0",
                $@"""scenes"": [ {{ ""nodes"": [ {SceneNodes} ] }} ]",
                $@"""nodes"": [ {Nodes} ]",
                $@"""meshes"": [ {Meshes} ]",
                $@"""accessors"": [ {string.Join(", ", accessors)} ]",
                $@"""bufferViews"": [ {string.Join(", ", views)} ]",
                $@"""buffers"": [ {{ ""byteLength"": {binary.Length} }} ]",
            };
            if (Materials != null) parts.Add($@"""materials"": [ {Materials} ]");
            if (Textures != null) parts.Add($@"""textures"": [ {Textures} ]");
            if (Images != null) parts.Add($@"""images"": [ {Images} ]");
            return "{ " + string.Join(", ", parts) + Extra + " }";
        }

        /// <summary>The whole file.</summary>
        public byte[] ToBytes() => Pack(Json(), binary.ToArray());

        /// <summary>A file from a JSON text and binary data.</summary>
        public static byte[] Pack(string json, byte[] bin)
        {
            var text = new List<byte>(Encoding.UTF8.GetBytes(json));
            while (text.Count % 4 != 0) text.Add((byte)' ');
            var data = new List<byte>(bin);
            while (data.Count % 4 != 0) data.Add(0);
            var stream = new MemoryStream();
            var writer = new BinaryWriter(stream);
            writer.Write(0x46546C67u);
            writer.Write(2u);
            writer.Write((uint)(12 + 8 + text.Count + 8 + data.Count));
            writer.Write((uint)text.Count);
            writer.Write(0x4E4F534Au);
            writer.Write(text.ToArray());
            writer.Write((uint)data.Count);
            writer.Write(0x004E4942u);
            writer.Write(data.ToArray());
            return stream.ToArray();
        }

        /// <summary>A triangle in the xy plane that faces the viewer of the glTF convention, +z.</summary>
        public static GlbBuilder Triangle(string attributes = "", string primitive = "")
        {
            var glb = new GlbBuilder();
            var positions = glb.Floats("VEC3", 0, 0, 0, 1, 0, 0, 0, 1, 0);
            glb.Meshes = $@"{{ ""primitives"": [ {{ ""attributes"": {{ ""POSITION"": {positions}{attributes} }}{primitive} }} ] }}";
            return glb;
        }
    }
}
