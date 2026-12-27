using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PCL;

namespace KclGlass
{
    // ====================================================================== NBT
    internal sealed class NbtTag
    {
        public byte Type;
        public object Value;

        public NbtTag this[string key]
        {
            get
            {
                var c = Value as Dictionary<string, NbtTag>;
                NbtTag t;
                if (c != null && c.TryGetValue(key, out t)) return t;
                return null;
            }
        }

        public string AsString(string def = "")
        {
            if (Value == null) return def;
            return Value as string ?? Convert.ToString(Value);
        }

        public int AsInt(int def = 0)
        {
            if (Value == null) return def;
            try { return Convert.ToInt32(Value); } catch { return def; }
        }

        public long AsLong(long def = 0)
        {
            if (Value == null) return def;
            try { return Convert.ToInt64(Value); } catch { return def; }
        }

        public byte[] AsBytes()
        {
            return Value as byte[];
        }

        public long[] AsLongArray()
        {
            return Value as long[];
        }

        public List<NbtTag> AsList()
        {
            return Value as List<NbtTag>;
        }
    }

    internal sealed class NbtReader : IDisposable
    {
        private readonly Stream _s;
        private readonly byte[] _buf = new byte[16];

        public NbtReader(Stream s) { _s = s; }

        private void Fill(int n)
        {
            int got = 0;
            while (got < n)
            {
                int r = _s.Read(_buf, got, n - got);
                if (r <= 0) throw new EndOfStreamException("NBT truncated");
                got += r;
            }
        }

        public byte ReadByte() { Fill(1); return _buf[0]; }
        public short ReadShort() { Fill(2); return (short)((_buf[0] << 8) | _buf[1]); }
        public int ReadUShort() { Fill(2); return (_buf[0] << 8) | _buf[1]; }
        public int ReadInt() { Fill(4); return (_buf[0] << 24) | (_buf[1] << 16) | (_buf[2] << 8) | _buf[3]; }
        public long ReadLong() { Fill(8); return ((long)_buf[0] << 56) | ((long)_buf[1] << 48) | ((long)_buf[2] << 40) | ((long)_buf[3] << 32) | ((long)_buf[4] << 24) | ((long)_buf[5] << 16) | ((long)_buf[6] << 8) | _buf[7]; }
        public float ReadFloat() { int i = ReadInt(); return BitConverter.ToSingle(BitConverter.GetBytes(i), 0); }
        public double ReadDouble() { long l = ReadLong(); return BitConverter.Int64BitsToDouble(l); }

        public string ReadString()
        {
            int len = ReadUShort();
            if (len <= 0) return "";
            var b = new byte[len];
            int got = 0;
            while (got < len)
            {
                int r = _s.Read(b, got, len - got);
                if (r <= 0) throw new EndOfStreamException("NBT string");
                got += r;
            }
            return Encoding.UTF8.GetString(b);
        }

        public NbtTag ReadRoot()
        {
            byte type = ReadByte();
            if (type != 10) throw new InvalidDataException("NBT root is not compound");
            ReadString(); // root name
            return ReadPayload(10);
        }

        private NbtTag ReadPayload(byte type)
        {
            var t = new NbtTag { Type = type };
            switch (type)
            {
                case 1: t.Value = ReadByte(); break;
                case 2: t.Value = ReadShort(); break;
                case 3: t.Value = ReadInt(); break;
                case 4: t.Value = ReadLong(); break;
                case 5: t.Value = ReadFloat(); break;
                case 6: t.Value = ReadDouble(); break;
                case 7: { int n = ReadInt(); var b = new byte[Math.Max(0, n)]; int got = 0; while (got < n) { int r = _s.Read(b, got, n - got); if (r <= 0) break; got += r; } t.Value = b; break; }
                case 8: t.Value = ReadString(); break;
                case 9:
                    {
                        byte et = ReadByte(); int n = ReadInt();
                        var list = new List<NbtTag>(Math.Max(0, Math.Min(n, 4096)));
                        for (int i = 0; i < n; i++) list.Add(ReadPayload(et));
                        t.Value = list;
                        break;
                    }
                case 10:
                    {
                        var d = new Dictionary<string, NbtTag>(StringComparer.Ordinal);
                        while (true)
                        {
                            byte tt = ReadByte();
                            if (tt == 0) break;
                            string name = ReadString();
                            d[name] = ReadPayload(tt);
                        }
                        t.Value = d;
                        break;
                    }
                case 11:
                    {
                        int n = ReadInt(); var a = new int[Math.Max(0, n)];
                        for (int i = 0; i < n; i++) a[i] = ReadInt();
                        t.Value = a; break;
                    }
                case 12:
                    {
                        int n = ReadInt(); var a = new long[Math.Max(0, n)];
                        for (int i = 0; i < n; i++) a[i] = ReadLong();
                        t.Value = a; break;
                    }
                default: throw new InvalidDataException("Unknown NBT tag " + type);
            }
            return t;
        }

        public void Dispose() { try { _s.Dispose(); } catch { } }
    }

    // ====================================================================== 方块与群系调色

    internal static class MapPalette
    {
        private static readonly Dictionary<string, int> BlockIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> BlockNames = new List<string>();
        private static readonly Dictionary<string, int> BiomeIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> BiomeNames = new List<string>();

        public static int InternBlock(string name)
        {
            if (string.IsNullOrEmpty(name)) name = "unknown";
            lock (BlockIds)
            {
                int id;
                if (BlockIds.TryGetValue(name, out id)) return id;
                id = BlockNames.Count; BlockNames.Add(name); BlockIds[name] = id; return id;
            }
        }

        public static int InternBiome(string name)
        {
            if (string.IsNullOrEmpty(name)) name = "unknown";
            lock (BiomeIds)
            {
                int id;
                if (BiomeIds.TryGetValue(name, out id)) return id;
                id = BiomeNames.Count; BiomeNames.Add(name); BiomeIds[name] = id; return id;
            }
        }

        public static string BlockName(int id) { lock (BlockIds) return id >= 0 && id < BlockNames.Count ? BlockNames[id] : ""; }
        public static string BiomeName(int id) { lock (BiomeIds) return id >= 0 && id < BiomeNames.Count ? BiomeNames[id] : ""; }

        public static bool IsAir(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            string n = Short(name);
            return n == "air" || n == "cave_air" || n == "void_air" || n == "structure_void" || n == "barrier" || n == "light" || n.EndsWith("_air");
        }

        public static string Short(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int i = name.IndexOf(':');
            return i >= 0 ? name.Substring(i + 1) : name;
        }

        private static int Hash(int x, int y, int z)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + z * 2147483647;
                h = (h ^ (h >> 13)) * 1274126177;
                return h ^ (h >> 16);
            }
        }

        public static Color BlockColor(string rawName)
        {
            string n = Short(rawName).ToLowerInvariant();
            string full = (rawName ?? "").ToLowerInvariant();
            // 水面在最后处理（避免 waterlogged 被当作水覆盖机器方块）
            if (n == "water" || n == "bubble_column" || n == "kelp" || n == "seagrass" || n == "tall_seagrass" && !full.Contains("waterlogged")) return Color.FromRgb(0x2F, 0x6F, 0xC4);
            if (n.Contains("lava")) return Color.FromRgb(0xE6, 0x6A, 0x1F);
            if (n == "grass_block" || n == "grass_path" || n == "moss_block" || n == "moss_carpet") return Color.FromRgb(0x5C, 0xA8, 0x4B);
            if (n.Contains("leaves") || n == "azalea" || n.Contains("bush")) return Color.FromRgb(0x3F, 0x88, 0x3F);
            if (n.StartsWith("sand") || n == "beach") return Color.FromRgb(0xDF, 0xD0, 0x94);
            if (n.Contains("gravel")) return Color.FromRgb(0x8A, 0x88, 0x86);
            if (n.Contains("dirt") || n.Contains("podzol") || n.Contains("mycelium") || n == "mud" || n.Contains("clay") || n.Contains("farmland")) return Color.FromRgb(0x89, 0x63, 0x45);
            if (n.Contains("snow") || n == "powder_snow") return Color.FromRgb(0xEE, 0xF4, 0xFA);
            if (n.Contains("ice")) return Color.FromRgb(0x9B, 0xCF, 0xF0);
            if (n.Contains("log") || n.Contains("wood") || n.Contains("planks") || n.Contains("fence") || n.Contains("door") || n.Contains("plank")) return Color.FromRgb(0x8B, 0x65, 0x3D);
            if (n.Contains("deepslate") || n.Contains("tuff") || n.Contains("bedrock")) return Color.FromRgb(0x3A, 0x3A, 0x40);
            if (n.Contains("netherrack")) return Color.FromRgb(0x6E, 0x2A, 0x2A);
            if (n.Contains("soul_sand") || n.Contains("soul_soil")) return Color.FromRgb(0x4F, 0x3A, 0x2D);
            if (n.Contains("end_stone")) return Color.FromRgb(0xD9, 0xDD, 0xA6);
            if (n.Contains("terracotta")) return Color.FromRgb(0x9A, 0x5E, 0x44);
            if (n.Contains("glowstone") || n.Contains("shroomlight") || n.Contains("froglight")) return Color.FromRgb(0xE8, 0xC3, 0x6A);
            if (n.Contains("obsidian") || n.Contains("crying_obsidian")) return Color.FromRgb(0x2A, 0x1B, 0x3D);
            if (n.Contains("quartz")) return Color.FromRgb(0xE7, 0xE1, 0xD8);
            if (n.Contains("prismarine") || n.Contains("copper") && n.Contains("oxidized")) return Color.FromRgb(0x4F, 0x9E, 0x98);
            if (n.Contains("sculk")) return Color.FromRgb(0x12, 0x2A, 0x32);
            if (n.Contains("redstone")) return Color.FromRgb(0x9E, 0x2C, 0x26);
            if (n.Contains("ice")) return Color.FromRgb(0x9B, 0xCF, 0xF0);
            if (n.Contains("stone") || n.Contains("cobble") || n.Contains("andesite") || n.Contains("diorite") || n.Contains("granite") || n.Contains("ore")) return Color.FromRgb(0x7C, 0x7F, 0x86);
            if (n.Contains("brick")) return Color.FromRgb(0x9A, 0x5A, 0x48);
            if (n.Contains("hay") || n.Contains("wheat") || n.Contains("pumpkin") || n.Contains("melon")) return Color.FromRgb(0xC9, 0xA5, 0x3A);
            if (n.Contains("bamboo")) return Color.FromRgb(0x78, 0xA8, 0x42);
            if (n.Contains("basalt") || n.Contains("blackstone")) return Color.FromRgb(0x2E, 0x2B, 0x33);
            if (n.Contains("coral")) return Color.FromRgb(0xE0, 0x7A, 0x9A);
            if (n.Contains("glass")) return Color.FromRgb(0xBF, 0xDD, 0xEC);
            if (n.Contains("wool") || n.Contains("concrete") || n.Contains("carpet"))
            {
                if (n.Contains("white")) return Color.FromRgb(0xE9, 0xEC, 0xEC);
                if (n.Contains("black")) return Color.FromRgb(0x1D, 0x1D, 0x22);
                if (n.Contains("red")) return Color.FromRgb(0xB0, 0x2E, 0x26);
                if (n.Contains("blue")) return Color.FromRgb(0x35, 0x3F, 0x9D);
                if (n.Contains("yellow")) return Color.FromRgb(0xF0, 0xC5, 0x20);
                if (n.Contains("green")) return Color.FromRgb(0x54, 0x6D, 0x1E);
                if (n.Contains("orange")) return Color.FromRgb(0xF0, 0x76, 0x13);
                if (n.Contains("cyan")) return Color.FromRgb(0x16, 0x9C, 0x9C);
                if (n.Contains("magenta") || n.Contains("purple")) return Color.FromRgb(0xA5, 0x3B, 0xA5);
            }
            int h = Hash(n.Length, n.Length * 7 + 3, n.Sum(c => (int)c));
            int r2 = 70 + (h & 0x3F) * 2;
            int g2 = 80 + ((h >> 8) & 0x3F) * 2;
            int b2 = 90 + ((h >> 16) & 0x3F) * 2;
            return Color.FromRgb((byte)Math.Min(230, r2), (byte)Math.Min(230, g2), (byte)Math.Min(235, b2));
        }

        public static Color BiomeColor(string rawName)
        {
            string n = Short(rawName).ToLowerInvariant();
            if (n.Contains("ocean") || n.Contains("river")) return Color.FromRgb(0x30, 0x6F, 0xC0);
            if (n.Contains("desert") || n.Contains("badlands")) return Color.FromRgb(0xDB, 0xBE, 0x77);
            if (n.Contains("jungle")) return Color.FromRgb(0x35, 0x8F, 0x2E);
            if (n.Contains("swamp")) return Color.FromRgb(0x4E, 0x6B, 0x39);
            if (n.Contains("snow") || n.Contains("frozen") || n.Contains("ice")) return Color.FromRgb(0xD6, 0xE8, 0xF5);
            if (n.Contains("taiga") || n.Contains("spruce") || n.Contains("old_growth")) return Color.FromRgb(0x39, 0x6A, 0x4A);
            if (n.Contains("mushroom")) return Color.FromRgb(0x7A, 0x66, 0x82);
            if (n.Contains("nether") || n.Contains("basalt") || n.Contains("crimson") || n.Contains("warped") || n.Contains("soul_sand")) return Color.FromRgb(0x7A, 0x35, 0x35);
            if (n.Contains("end")) return Color.FromRgb(0xD4, 0xD4, 0x9A);
            if (n.Contains("beach") || n.Contains("shore")) return Color.FromRgb(0xE1, 0xD2, 0x98);
            if (n.Contains("savanna")) return Color.FromRgb(0xA5, 0xA6, 0x4E);
            if (n.Contains("mountain") || n.Contains("peak") || n.Contains("hill") || n.Contains("slope") || n.Contains("meadow")) return Color.FromRgb(0x76, 0x9A, 0x58);
            if (n.Contains("plains") || n.Contains("forest") || n.Contains("meadow") || n.Contains("cherry") || n.Contains("grove")) return Color.FromRgb(0x5C, 0xA8, 0x4B);
            if (n.Contains("cave") || n.Contains("deep_dark") || n.Contains("dripstone")) return Color.FromRgb(0x4A, 0x4A, 0x5A);
            return Color.FromRgb(0x5F, 0x9A, 0x5A);
        }

        public static string LegacyBlockName(int id)
        {
            switch (id)
            {
                case 0: return "minecraft:air";
                case 1: return "minecraft:stone";
                case 2: return "minecraft:grass_block";
                case 3: return "minecraft:dirt";
                case 4: return "minecraft:cobblestone";
                case 5: return "minecraft:oak_planks";
                case 7: return "minecraft:bedrock";
                case 8: case 9: return "minecraft:water";
                case 10: case 11: return "minecraft:lava";
                case 12: return "minecraft:sand";
                case 13: return "minecraft:gravel";
                case 14: return "minecraft:gold_ore";
                case 15: return "minecraft:iron_ore";
                case 16: return "minecraft:coal_ore";
                case 17: return "minecraft:oak_log";
                case 18: case 161: return "minecraft:oak_leaves";
                case 24: return "minecraft:sandstone";
                case 31: return "minecraft:grass";
                case 35: return "minecraft:white_wool";
                case 41: return "minecraft:gold_block";
                case 42: return "minecraft:iron_block";
                case 45: return "minecraft:bricks";
                case 49: return "minecraft:obsidian";
                case 50: return "minecraft:torch";
                case 56: return "minecraft:diamond_ore";
                case 57: return "minecraft:diamond_block";
                case 73: return "minecraft:redstone_ore";
                case 78: return "minecraft:snow";
                case 79: return "minecraft:ice";
                case 80: return "minecraft:snow_block";
                case 82: return "minecraft:clay";
                case 87: return "minecraft:netherrack";
                case 88: return "minecraft:soul_sand";
                case 89: return "minecraft:glowstone";
                case 98: return "minecraft:stone_bricks";
                case 121: return "minecraft:end_stone";
                case 153: return "minecraft:quartz_ore";
                case 155: return "minecraft:quartz_block";
                case 159: return "minecraft:white_terracotta";
                case 162: return "minecraft:dark_oak_log";
                case 168: return "minecraft:prismarine";
                default: return "legacy:" + id;
            }
        }
    }

    // ====================================================================== 地图数据

    internal sealed class MapChunk
    {
        public int CX, CZ;
        public short[] Heights = new short[256];
        public int[] TopIds = new int[256];
        public int[] BiomeIds = new int[256];
        public List<string> Structures = new List<string>();
        public MapChunk() { for (int i = 0; i < 256; i++) { Heights[i] = -1; TopIds[i] = -1; BiomeIds[i] = -1; } }
    }

    internal sealed class MapData
    {
        public string Dimension = "overworld";
        public int CenterCX, CenterCZ;
        public int ChunkRadius;
        public readonly Dictionary<long, MapChunk> Chunks = new Dictionary<long, MapChunk>();
        public static long Key(int cx, int cz) { return ((long)cx << 32) ^ (uint)cz; }
        public MapChunk Get(int cx, int cz) { MapChunk c; Chunks.TryGetValue(Key(cx, cz), out c); return c; }
        public int MinCX { get { return CenterCX - ChunkRadius; } }
        public int MinCZ { get { return CenterCZ - ChunkRadius; } }
        public int Size { get { return ChunkRadius * 2 * 16; } }
    }

    internal static class NbtMap
    {
        public static NbtTag ReadLevelDat(string levelDatPath)
        {
            try
            {
                using (var fs = File.OpenRead(levelDatPath))
                using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                using (var r = new NbtReader(gz))
                    return r.ReadRoot();
            }
            catch { return null; }
        }

        private static NbtTag ParseChunk(byte[] payload)
        {
            if (payload == null || payload.Length < 3) return null;
            try
            {
                byte comp = payload[0];
                Stream inner;
                if (comp == 1)
                {
                    inner = new GZipStream(new MemoryStream(payload, 1, payload.Length - 1), CompressionMode.Decompress);
                }
                else if (comp == 2)
                {
                    // zlib: 2 字节头 + deflate 数据；DeflateStream 会忽略 Adler32 尾部
                    inner = new DeflateStream(new MemoryStream(payload, 3, payload.Length - 3), CompressionMode.Decompress);
                }
                else if (comp == 3)
                {
                    inner = new MemoryStream(payload, 1, payload.Length - 1);
                }
                else return null;
                // NbtReader 按 1~4 字节小步读取；直接读 GZip/Deflate 流会产生海量虚拟调用，
                // 一个 8MB 区域文件就能解析十几秒。先套 64KB 缓冲流再解析。
                using (inner)
                using (var bs = new BufferedStream(inner, 65536))
                using (var r = new NbtReader(bs))
                    return r.ReadRoot();
            }
            catch { return null; }
        }

        private static int CeilLog2(int n)
        {
            int bits = 0, v = Math.Max(1, n - 1);
            while (v > 0) { bits++; v >>= 1; }
            return Math.Max(1, bits);
        }

        private static NbtTag GetSectionList(NbtTag root)
        {
            var sections = root["sections"];
            if (sections != null && sections.AsList() != null) return sections;
            var level = root["Level"];
            if (level != null)
            {
                sections = level["Sections"];
                if (sections != null) return sections;
            }
            return null;
        }

        private static void ParseChunkSections(NbtTag root, MapChunk mc)
        {
            var sections = GetSectionList(root);
            if (sections != null && sections.AsList() != null)
            {
                foreach (var sec in sections.AsList())
                {
                    if (sec == null) continue;
                    int sy = sec["Y"] != null ? sec["Y"].AsInt() : 0;
                    int baseY = sy * 16;
                    var states = sec["block_states"];
                    if (states != null)
                    {
                        var pal = states["palette"] != null ? states["palette"].AsList() : null;
                        if (pal == null || pal.Count == 0) continue;
                        var names = new string[pal.Count];
                        for (int i = 0; i < pal.Count; i++) names[i] = pal[i] != null ? pal[i]["Name"].AsString("minecraft:air") : "minecraft:air";
                        var dataTag = states["data"];
                        long[] data = dataTag != null ? dataTag.AsLongArray() : null;
                        int bits = Math.Max(4, CeilLog2(pal.Count));
                        int perLong = 64 / bits;
                        long mask = bits >= 64 ? -1L : ((1L << bits) - 1);
                        for (int i = 0; i < 4096; i++)
                        {
                            int idx = 0;
                            if (pal.Count > 1 && data != null)
                            {
                                int li = i / perLong;
                                if (li >= data.Length) continue;
                                int shift = (i % perLong) * bits;
                                idx = (int)(((ulong)data[li] >> shift) & (ulong)mask);
                                if (idx >= names.Length) idx = 0;
                            }
                            string name = names[idx];
                            if (MapPalette.IsAir(name)) continue;
                            int ly = i >> 8;
                            int z = (i >> 4) & 15;
                            int x = i & 15;
                            int worldY = baseY + ly;
                            if (worldY < 0) worldY = 0;
                            if (worldY > 319) continue;
                            int col = z * 16 + x;
                            if (worldY > mc.Heights[col])
                            {
                                mc.Heights[col] = (short)worldY;
                                mc.TopIds[col] = MapPalette.InternBlock(name);
                            }
                        }
                        // 群系（1.18 section biomes）
                        var bio = sec["biomes"];
                        if (bio != null)
                        {
                            try
                            {
                                var bpal = bio["palette"] != null ? bio["palette"].AsList() : null;
                                if (bpal != null && bpal.Count > 0)
                                {
                                    var bnames = new string[bpal.Count];
                                    for (int i = 0; i < bpal.Count; i++) bnames[i] = bpal[i] != null ? bpal[i].AsString("minecraft:plains") : "minecraft:plains";
                                    // 用该 section 群系填满尚未有群系的列（以最高 section 为准更合适，这里按世界高度覆盖）
                                    for (int col = 0; col < 256 && col < mc.BiomeIds.Length; col++)
                                    {
                                        if (mc.Heights[col] >= baseY && mc.Heights[col] < baseY + 16 || sy >= 4)
                                        {
                                            if (mc.BiomeIds[col] < 0) mc.BiomeIds[col] = MapPalette.InternBiome(bnames[0]);
                                        }
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                    else
                    {
                        var blocksTag = sec["Blocks"];
                        byte[] blocks = blocksTag != null ? blocksTag.AsBytes() : null;
                        if (blocks == null) continue;
                        byte[] add = sec["AddBlocks"] != null ? sec["AddBlocks"].AsBytes() : null;
                        for (int i = 0; i < 4096 && i < blocks.Length; i++)
                        {
                            int id = blocks[i] & 0xFF;
                            if (add != null)
                            {
                                int ai = i >> 1;
                                if (ai < add.Length)
                                {
                                    int nib = (i & 1) == 0 ? (add[ai] & 0x0F) : ((add[ai] >> 4) & 0x0F);
                                    id |= nib << 8;
                                }
                            }
                            if (id == 0) continue;
                            string name = MapPalette.LegacyBlockName(id);
                            if (MapPalette.IsAir(name)) continue;
                            int ly = i >> 8;
                            int z = (i >> 4) & 15;
                            int x = i & 15;
                            int worldY = baseY + ly;
                            if (worldY < 0) worldY = 0;
                            if (worldY > 319) continue;
                            int col = z * 16 + x;
                            if (worldY > mc.Heights[col]) { mc.Heights[col] = (short)worldY; mc.TopIds[col] = MapPalette.InternBlock(name); }
                        }
                    }
                }
            }
            // 旧版群系数组
            try
            {
                var level = root["Level"];
                byte[] biomes = level != null && level["Biomes"] != null ? level["Biomes"].AsBytes() : null;
                if (biomes != null && biomes.Length >= 256)
                {
                    for (int i = 0; i < 256; i++)
                    {
                        if (mc.BiomeIds[i] < 0) mc.BiomeIds[i] = MapPalette.InternBiome(LegacyBiomeName(biomes[i] & 0xFF));
                    }
                }
            }
            catch { }
            // 结构
            try
            {
                var st = root["Structures"];
                if (st == null && root["Level"] != null) st = root["Level"]["Structures"];
                var starts = st != null ? st["starts"] : null;
                var d = starts != null ? starts.Value as Dictionary<string, NbtTag> : null;
                if (d != null)
                {
                    foreach (var kv in d) if (!string.IsNullOrEmpty(kv.Key)) mc.Structures.Add(kv.Key);
                }
            }
            catch { }
        }

        private static string LegacyBiomeName(int id)
        {
            switch (id)
            {
                case 0: return "minecraft:ocean";
                case 1: return "minecraft:plains";
                case 2: return "minecraft:desert";
                case 3: return "minecraft:windswept_hills";
                case 4: return "minecraft:forest";
                case 5: return "minecraft:taiga";
                case 6: return "minecraft:swamp";
                case 7: return "minecraft:river";
                case 8: return "minecraft:nether_wastes";
                case 9: return "minecraft:the_end";
                case 10: return "minecraft:frozen_ocean";
                case 11: return "minecraft:frozen_river";
                case 12: return "minecraft:ice_spikes";
                case 14: return "minecraft:mushroom_fields";
                case 16: return "minecraft:beach";
                case 21: return "minecraft:jungle";
                case 24: return "minecraft:deep_ocean";
                case 27: return "minecraft:birch_forest";
                case 29: return "minecraft:dark_forest";
                case 32: return "minecraft:savanna";
                case 35: return "minecraft:badlands";
                case 37: return "minecraft:meadow";
                default: return "minecraft:plains";
            }
        }

        public static MapData LoadMap(string worldPath, string dimension, int centerCX, int centerCZ, int chunkRadius)
        {
            var data = new MapData { Dimension = dimension, CenterCX = centerCX, CenterCZ = centerCZ, ChunkRadius = chunkRadius };
            try
            {
                string regionDir = ResolveRegionDir(worldPath, dimension);
                if (string.IsNullOrEmpty(regionDir) || !Directory.Exists(regionDir)) return data;
                int minCX = centerCX - chunkRadius, maxCX = centerCX + chunkRadius - 1;
                int minCZ = centerCZ - chunkRadius, maxCZ = centerCZ + chunkRadius - 1;
                int minRX = FloorDiv(minCX, 32), maxRX = FloorDiv(maxCX, 32);
                int minRZ = FloorDiv(minCZ, 32), maxRZ = FloorDiv(maxCZ, 32);
                // 各区域文件互不依赖：按文件并行解析后再合并，8MB 大区域也能在几秒内出图
                var tasks = new List<System.Threading.Tasks.Task>();
                for (int rx = minRX; rx <= maxRX; rx++)
                {
                    int rxCapture = rx;
                    for (int rz = minRZ; rz <= maxRZ; rz++)
                    {
                        int rzCapture = rz;
                        string file = Path.Combine(regionDir, "r." + rxCapture + "." + rzCapture + ".mca");
                        if (!File.Exists(file)) continue;
                        if (new FileInfo(file).Length < 8192) continue;
                        tasks.Add(System.Threading.Tasks.Task.Run(() =>
                        {
                            var local = new MapData { Dimension = dimension, CenterCX = centerCX, CenterCZ = centerCZ, ChunkRadius = chunkRadius };
                            try { ReadRegion(file, rxCapture, rzCapture, local, minCX, maxCX, minCZ, maxCZ); }
                            catch { }
                            lock (data.Chunks)
                            {
                                foreach (var kv in local.Chunks) data.Chunks[kv.Key] = kv.Value;
                            }
                        }));
                    }
                }
                if (tasks.Count > 0) System.Threading.Tasks.Task.WaitAll(tasks.ToArray());
            }
            catch { }
            return data;
        }

        public static string ResolveRegionDir(string worldPath, string dimension)
        {
            if (string.IsNullOrEmpty(worldPath)) return null;
            if (dimension == "nether")
            {
                string p = Path.Combine(worldPath, "DIM-1", "region");
                if (Directory.Exists(p)) return p;
                p = Path.Combine(worldPath, "dimensions", "minecraft", "the_nether", "region");
                if (Directory.Exists(p)) return p;
                return Path.Combine(worldPath, "DIM-1", "region");
            }
            if (dimension == "end")
            {
                string p = Path.Combine(worldPath, "DIM1", "region");
                if (Directory.Exists(p)) return p;
                p = Path.Combine(worldPath, "dimensions", "minecraft", "the_end", "region");
                if (Directory.Exists(p)) return p;
                return Path.Combine(worldPath, "DIM1", "region");
            }
            string ow = Path.Combine(worldPath, "region");
            if (Directory.Exists(ow)) return ow;
            string ow2 = Path.Combine(worldPath, "dimensions", "minecraft", "overworld", "region");
            if (Directory.Exists(ow2)) return ow2;
            return ow;
        }

        private static int FloorDiv(int a, int b)
        {
            int q = a / b;
            if ((a % b != 0) && ((a < 0) ^ (b < 0))) q--;
            return q;
        }

        private static void ReadRegion(string file, int rx, int rz, MapData data, int minCX, int maxCX, int minCZ, int maxCZ)
        {
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0x4000, FileOptions.SequentialScan))
            {
                var header = new byte[8192];
                int got = 0;
                while (got < header.Length)
                {
                    int r = fs.Read(header, got, header.Length - got);
                    if (r <= 0) break;
                    got += r;
                }
                if (got < 8192) return;
                for (int ix = 0; ix < 1024; ix++)
                {
                    int loc = (header[ix * 4] << 24) | (header[ix * 4 + 1] << 16) | (header[ix * 4 + 2] << 8) | header[ix * 4 + 3];
                    uint u = (uint)loc;
                    int offset = (int)(u >> 8);
                    int sectors = (int)(u & 0xFF);
                    if (offset == 0 || sectors == 0) continue;
                    int cx = rx * 32 + (ix & 31);
                    int cz = rz * 32 + (ix >> 5);
                    if (cx < minCX || cx > maxCX || cz < minCZ || cz > maxCZ) continue;
                    try
                    {
                        long pos = (long)offset * 4096;
                        if (pos + 5 > fs.Length) continue;
                        fs.Seek(pos, SeekOrigin.Begin);
                        var lenBuf = new byte[4];
                        if (fs.Read(lenBuf, 0, 4) < 4) continue;
                        int length = (lenBuf[0] << 24) | (lenBuf[1] << 16) | (lenBuf[2] << 8) | lenBuf[3];
                        if (length <= 1 || length > 64 * 1024 * 1024) continue;
                        var payload = new byte[length - 1];
                        int gotP = 0;
                        while (gotP < payload.Length)
                        {
                            int r = fs.Read(payload, gotP, payload.Length - gotP);
                            if (r <= 0) break;
                            gotP += r;
                        }
                        if (gotP < payload.Length) continue;
                        var root = ParseChunk(payload);
                        if (root == null) continue;
                        var mc = new MapChunk { CX = cx, CZ = cz };
                        ParseChunkSections(root, mc);
                        data.Chunks[MapData.Key(cx, cz)] = mc;
                    }
                    catch { }
                }
            }
        }

        // ------------------------------------------------------------------ 地表位图

        public static byte[] BuildBitmapBytes(MapData data, bool biomeMode, bool hillshade, int sliceY)
        {
            int size = data.Size;
            var pixels = new byte[size * size * 4]; // BGRA
            // 未探索/缺失区块底纹
            for (int i = 0; i < size * size; i++)
            {
                int x = i % size, z = i / size;
                bool grid = (x % 16 == 0) || (z % 16 == 0);
                pixels[i * 4] = (byte)(grid ? 0x28 : 0x1E);
                pixels[i * 4 + 1] = (byte)(grid ? 0x16 : 0x10);
                pixels[i * 4 + 2] = (byte)(grid ? 0x0F : 0x0A);
                pixels[i * 4 + 3] = 0xA8;
            }
            int minCX = data.MinCX, minCZ = data.MinCZ;
            for (int pz = 0; pz < size; pz++)
            {
                int cz = minCZ + (pz >> 4);
                int lz = pz & 15;
                for (int px = 0; px < size; px++)
                {
                    int cx = minCX + (px >> 4);
                    int lx = px & 15;
                    var mc = data.Get(cx, cz);
                    if (mc == null) continue;
                    int col = lz * 16 + lx;
                    short h = mc.Heights[col];
                    if (h < 0) continue;
                    string bname = MapPalette.BlockName(mc.TopIds[col]);
                    string biome = MapPalette.BiomeName(mc.BiomeIds[col]);
                    Color c = biomeMode ? MapPalette.BiomeColor(biome) : MapPalette.BlockColor(bname);
                    if (sliceY >= 0 && h < sliceY)
                    {
                        c = Color.FromRgb((byte)(c.R * 0.34), (byte)(c.G * 0.34), (byte)(c.B * 0.42));
                    }
                    if (hillshade)
                    {
                        // 西北方向高度差阴影
                        short hW = SampleHeight(data, px - 1, pz);
                        short hN = SampleHeight(data, px, pz - 1);
                        short hNW = SampleHeight(data, px - 1, pz - 1);
                        int dh = h - Math.Min(hW, hN);
                        if (hW < 0 && hN >= 0) dh = h - hN;
                        if (hN < 0 && hW >= 0) dh = h - hW;
                        double f = 1.0 + Math.Max(-0.45, Math.Min(0.45, dh * 0.045));
                        c = Color.FromRgb((byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f));
                    }
                    int idx = (pz * size + px) * 4;
                    pixels[idx] = c.B; pixels[idx + 1] = c.G; pixels[idx + 2] = c.R; pixels[idx + 3] = 0xFF;
                }
            }
            return pixels;
        }

        private static short SampleHeight(MapData data, int px, int pz)
        {
            int size = data.Size;
            if (px < 0 || pz < 0 || px >= size || pz >= size) return -1;
            int cx = data.MinCX + (px >> 4), cz = data.MinCZ + (pz >> 4);
            var mc = data.Get(cx, cz);
            if (mc == null) return -1;
            return mc.Heights[(pz & 15) * 16 + (px & 15)];
        }

        public static WriteableBitmap ToBitmap(byte[] bgra, int size)
        {
            var wb = new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null);
            wb.WritePixels(new System.Windows.Int32Rect(0, 0, size, size), bgra, size * 4, 0);
            wb.Freeze();
            return wb;
        }

        public static MapData LoadMapForWorld(WorldInfo w, string dimension, int chunkRadius)
        {
            int ccx = 0, ccz = 0;
            if (w != null)
            {
                ccx = FloorDiv(w.SpawnX, 16);
                ccz = FloorDiv(w.SpawnZ, 16);
            }
            return LoadMap(w != null ? w.Path : null, dimension, ccx, ccz, chunkRadius);
        }
    }

    // ====================================================================== 世界列表

    internal sealed class WorldInfo
    {
        public string Name;
        public string Path;
        public string FolderName;
        public string VersionName;
        public string GameMode;
        public ModMinecraft.McInstance Instance;
        public DateTime LastWrite;
        public long LastPlayedMillis;
        public long Seed;
        public int SpawnX, SpawnY, SpawnZ;
        public int DataVersion;
        public string LevelVersion;
    }

    internal static class WorldData
    {
        private static List<WorldInfo> _cache;
        private static DateTime _cacheAt = DateTime.MinValue;

        public static void Invalidate() { _cache = null; }

        public static List<WorldInfo> AllWorlds()
        {
            if (_cache != null && (DateTime.Now - _cacheAt).TotalSeconds < 6) return _cache;
            var list = new List<WorldInfo>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var inst in KclUtil.Instances())
                {
                    try
                    {
                        var roots = new List<string>();
                        if (!string.IsNullOrEmpty(inst.PathIndie)) roots.Add(Path.Combine(inst.PathIndie, "saves"));
                        if (!string.IsNullOrEmpty(inst.PathVersion)) roots.Add(Path.Combine(inst.PathVersion, "saves"));
                        // 未隔离版本：PathIndie 可能指向 .minecraft；PathVersion\saves 可能不存在
                        foreach (var savesDir in roots.Distinct(StringComparer.OrdinalIgnoreCase))
                        {
                            if (!Directory.Exists(savesDir)) continue;
                            foreach (var dir in Directory.GetDirectories(savesDir))
                            {
                                string full = dir;
                                if (!seen.Add(full)) continue;
                                string lvl = Path.Combine(full, "level.dat");
                                if (!File.Exists(lvl)) continue;
                                var w = BuildWorldInfo(full, inst);
                                list.Add(w);
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
            _cache = list.OrderByDescending(w => w.LastWrite).ThenBy(w => w.Name ?? "").ToList();
            _cacheAt = DateTime.Now;
            return _cache;
        }

        public static List<WorldInfo> RecentWorlds(int count)
        {
            return AllWorlds().Take(Math.Max(0, count)).ToList();
        }

        private static WorldInfo BuildWorldInfo(string dir, ModMinecraft.McInstance inst)
        {
            var w = new WorldInfo
            {
                Path = dir,
                FolderName = Path.GetFileName(dir.TrimEnd('\\', '/')),
                Instance = inst,
                VersionName = inst != null ? inst.Name : "",
                LastWrite = SafeLastWrite(dir)
            };
            try
            {
                var root = NbtMap.ReadLevelDat(Path.Combine(dir, "level.dat"));
                var data = root != null ? root["Data"] : null;
                if (data != null)
                {
                    string dn = data["LevelName"] != null ? data["LevelName"].AsString("") : "";
                    w.Name = string.IsNullOrWhiteSpace(dn) ? w.FolderName : dn;
                    long lp = data["LastPlayed"] != null ? data["LastPlayed"].AsLong(0) : 0;
                    w.LastPlayedMillis = lp;
                    if (lp > 0)
                    {
                        try { w.LastWrite = DateTimeOffset.FromUnixTimeMilliseconds(lp).LocalDateTime; } catch { }
                    }
                    w.Seed = data["RandomSeed"] != null ? data["RandomSeed"].AsLong(0) : (data["Seed"] != null ? data["Seed"].AsLong(0) : 0);
                    w.SpawnX = data["SpawnX"] != null ? data["SpawnX"].AsInt(0) : 0;
                    w.SpawnY = data["SpawnY"] != null ? data["SpawnY"].AsInt(64) : 64;
                    w.SpawnZ = data["SpawnZ"] != null ? data["SpawnZ"].AsInt(0) : 0;
                    w.DataVersion = data["DataVersion"] != null ? data["DataVersion"].AsInt(0) : 0;
                    var ver = data["Version"];
                    if (ver != null)
                    {
                        w.LevelVersion = ver["Name"] != null ? ver["Name"].AsString("") : "";
                    }
                    int gm = data["GameType"] != null ? data["GameType"].AsInt(0) : 0;
                    if (data["hardcore"] != null && data["hardcore"].AsInt(0) == 1) w.GameMode = KclL.T("极限模式", "Hardcore");
                    else w.GameMode = gm == 0 ? KclL.T("生存", "Survival") : gm == 1 ? KclL.T("创造", "Creative") : gm == 2 ? KclL.T("冒险", "Adventure") : KclL.T("旁观", "Spectator");
                }
            }
            catch { }
            if (string.IsNullOrEmpty(w.Name)) w.Name = w.FolderName;
            return w;
        }

        private static DateTime SafeLastWrite(string dir)
        {
            try { return Directory.GetLastWriteTime(dir); } catch { return DateTime.MinValue; }
        }
    }
}