using System.Collections.Generic;
using System.IO;

namespace ActionEffectRange.Drawing.Vfx
{
    // Makes "plain" copies of the game's omen VFX (.avfx), generated from the
    // player's own game files:
    // - every animation curve is set to its final value, so the omen shows at once
    //   in its final state (no growing / fading in intro, no expanding wave);
    // - colours are turned into greys, so the tint set by the plugin is not mixed
    //   with the omen's own orange.
    //
    // AVFX files are trees of chunks: 4-byte name (reversed), 4-byte size, data,
    // padded to 4 bytes. A curve is a chunk holding a "KeyC" (key count) and a
    // "Keys" chunk of 16-byte keys: time (short), type (short), X, Y, Z (floats).
    // One-value curves use Z; colour curves ("RGB") use X, Y, Z as R, G, B.
    internal static class OmenPatcher
    {
        private const int KeySize = 16;

        public static byte[] Patch(byte[] data)
        {
            var b = (byte[])data.Clone();
            Walk(b, 0, b.Length);
            return b;
        }

        private readonly record struct Chunk(string Name, int Offset, int Size);

        // Children of a container chunk, or null if the data is not a list of chunks
        private static List<Chunk>? ReadChunks(byte[] b, int off, int end)
        {
            var res = new List<Chunk>();
            while (off + 8 <= end)
            {
                var name = ReadName(b, off);
                var size = BitConverter.ToInt32(b, off + 4);
                if (name == null || size < 0 || off + 8 + size > end) return null;
                res.Add(new(name, off + 8, size));
                off = (off + 8 + size + 3) & ~3;
            }
            return off >= end - 3 ? res : null;
        }

        private static string? ReadName(byte[] b, int off)
        {
            var chars = new List<char>(4);
            for (var i = 3; i >= 0; i--)
            {
                var c = b[off + i];
                if (c == 0) continue;
                if (c < 32 || c >= 127) return null;
                chars.Add((char)c);
            }
            return chars.Count == 0 ? null : new string(chars.ToArray());
        }

        private static void Walk(byte[] b, int off, int end)
        {
            var children = ReadChunks(b, off, end);
            if (children == null) return;
            foreach (var c in children)
            {
                if (c.Size < 8 || c.Name is "Keys" or "Text" or "TexN") continue;
                if (IsCurve(b, c, out var keys))
                    Flatten(b, keys, grey: c.Name == "RGB");
                else
                    Walk(b, c.Offset, c.Offset + c.Size);
                if (c.Name == "Col") NeutraliseColourScale(b, c);
            }
        }

        // A curve: has a "KeyC" and a "Keys" chunk with that many keys
        private static bool IsCurve(byte[] b, Chunk c, out Chunk keys)
        {
            keys = default;
            var children = ReadChunks(b, c.Offset, c.Offset + c.Size);
            if (children == null) return false;
            int? count = null;
            foreach (var child in children)
            {
                if (child.Name == "KeyC" && child.Size == 4)
                    count = BitConverter.ToInt32(b, child.Offset);
                else if (child.Name == "Keys")
                    keys = child;
            }
            return count is > 0 && keys.Size == count * KeySize;
        }

        // Every key gets the values of the last one; colours become greys
        private static void Flatten(byte[] b, Chunk keys, bool grey)
        {
            var last = keys.Offset + keys.Size - KeySize;
            var x = BitConverter.ToSingle(b, last + 4);
            var y = BitConverter.ToSingle(b, last + 8);
            var z = BitConverter.ToSingle(b, last + 12);
            if (grey)
                x = y = z = .2126f * x + .7152f * y + .0722f * z;
            for (var k = keys.Offset; k < keys.Offset + keys.Size; k += KeySize)
            {
                WriteSingle(b, k + 4, x);
                WriteSingle(b, k + 8, y);
                WriteSingle(b, k + 12, z);
            }
        }

        // Colour multipliers (SclR/SclG/SclB) set to their average: no tint
        private static void NeutraliseColourScale(byte[] b, Chunk col)
        {
            var children = ReadChunks(b, col.Offset, col.Offset + col.Size);
            if (children == null) return;
            var curves = new List<Chunk>();
            foreach (var c in children)
                if (c.Name is "SclR" or "SclG" or "SclB" && IsCurve(b, c, out var keys))
                    curves.Add(keys);
            if (curves.Count != 3) return;
            var sum = 0f;
            foreach (var keys in curves)
                sum += BitConverter.ToSingle(b, keys.Offset + keys.Size - KeySize + 12);
            var avg = sum / 3;
            foreach (var keys in curves)
                for (var k = keys.Offset; k < keys.Offset + keys.Size; k += KeySize)
                    WriteSingle(b, k + 12, avg);
        }

        private static void WriteSingle(byte[] b, int off, float v)
            => BitConverter.TryWriteBytes(b.AsSpan(off, 4), v);
    }

    // Plain omens available to the VFX renderer, generated on first use
    internal static class PlainOmens
    {
        public const string Prefix = "aer_";
        // Original omen name -> plain omen name (null: could not be made)
        private static readonly Dictionary<string, string?> names = new();

        private static string Directory
            => Path.Combine(PluginInterface.ConfigDirectory.FullName, "omens");

        // The plain version of this omen, or the omen itself if it cannot be made
        public static string Get(string omen)
        {
            if (!OmenFileRedirect.IsEnabled) return omen;
            if (!names.TryGetValue(omen, out var plain))
            {
                plain = Make(omen);
                names[omen] = plain;
            }
            return plain ?? omen;
        }

        private static string? Make(string omen)
        {
            try
            {
                var file = DataManager.GetFile(OmenPath(omen));
                if (file == null) return null;
                System.IO.Directory.CreateDirectory(Directory);
                var plain = Prefix + omen;
                var localPath = Path.Combine(Directory, plain + ".avfx");
                File.WriteAllBytes(localPath, OmenPatcher.Patch(file.Data));
                if (!OmenFileRedirect.Add(OmenPath(plain), localPath)) return null;
                LogUserDebug($"Plain omen made: {omen} -> {localPath}");
                return plain;
            }
            catch (Exception e)
            {
                PluginLog.Error($"Could not make a plain version of omen {omen}: {e}");
                return null;
            }
        }

        public static string OmenPath(string name) => $"vfx/omen/eff/{name}.avfx";

        // Files are remade (and redirected again) the next time they are used
        public static void Reset() => names.Clear();
    }
}
