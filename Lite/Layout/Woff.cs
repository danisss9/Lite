using System.IO.Compression;

namespace Lite.Layout;

/// <summary>
/// WOFF 1.0 (W3C Recommendation, 13 December 2012) unwrapping: a WOFF file is an sfnt whose
/// tables are stored one by one, each optionally zlib-compressed, behind a 44-byte header and a
/// 20-byte-per-table directory. <see cref="ToSfnt"/> rebuilds the sfnt (offset table, table
/// records sorted by tag, 4-byte-aligned table data) so a rasterizer that reads only
/// TrueType/OpenType data can load an @font-face source served as 'woff' (CSS 2.1 §15.3 matches
/// against the downloadable family; CSS Fonts 3 §4.3 lists the format).
/// </summary>
internal static class Woff
{
    private const uint Signature = 0x774F4646; // 'wOFF'

    internal static bool IsWoff(byte[] data) => data.Length >= 44 && U32(data, 0) == Signature;

    /// <summary>The sfnt the WOFF file carries, or null when the file is malformed (WOFF §3: a
    /// table whose data lies outside the file, or whose decompressed length differs from its
    /// declared origLength, invalidates the file).</summary>
    internal static byte[]? ToSfnt(byte[] woff)
    {
        try
        {
            if (!IsWoff(woff)) return null;
            var flavor = U32(woff, 4);
            var numTables = U16(woff, 12);
            if (numTables == 0 || 44 + numTables * 20 > woff.Length) return null;

            var tables = new List<(uint Tag, uint Checksum, byte[] Data)>(numTables);
            for (var i = 0; i < numTables; i++)
            {
                var e = 44 + i * 20;
                var tag = U32(woff, e);
                var offset = U32(woff, e + 4);
                var compLength = U32(woff, e + 8);
                var origLength = U32(woff, e + 12);
                var checksum = U32(woff, e + 16);
                if ((ulong)offset + compLength > (ulong)woff.Length || compLength > origLength) return null;
                byte[] table;
                if (compLength == origLength)
                    table = woff.AsSpan((int)offset, (int)compLength).ToArray();
                else
                {
                    // WOFF §5: a compressed table is a zlib stream (RFC 1950).
                    using var input = new MemoryStream(woff, (int)offset, (int)compLength);
                    using var z = new ZLibStream(input, CompressionMode.Decompress);
                    table = new byte[origLength];
                    var read = 0;
                    while (read < table.Length)
                    {
                        var n = z.Read(table, read, table.Length - read);
                        if (n == 0) break;
                        read += n;
                    }
                    if (read != table.Length) return null;
                }
                tables.Add((tag, checksum, table));
            }

            // The sfnt's table records are sorted by tag (OpenType 'Table Directory').
            tables.Sort(static (a, b) => a.Tag.CompareTo(b.Tag));
            var headerSize = 12 + 16 * numTables;
            var total = headerSize + tables.Sum(static t => Pad4(t.Data.Length));
            var sfnt = new byte[total];
            W32(sfnt, 0, flavor);
            W16(sfnt, 4, (ushort)numTables);
            var entrySelector = (ushort)Math.Floor(Math.Log2(numTables));
            var searchRange = (ushort)((1 << entrySelector) * 16);
            W16(sfnt, 6, searchRange);
            W16(sfnt, 8, entrySelector);
            W16(sfnt, 10, (ushort)(numTables * 16 - searchRange));
            var dataOffset = headerSize;
            for (var i = 0; i < tables.Count; i++)
            {
                var (tag, checksum, data) = tables[i];
                var r = 12 + i * 16;
                W32(sfnt, r, tag);
                W32(sfnt, r + 4, checksum);
                W32(sfnt, r + 8, (uint)dataOffset);
                W32(sfnt, r + 12, (uint)data.Length);
                Buffer.BlockCopy(data, 0, sfnt, dataOffset, data.Length);
                dataOffset += Pad4(data.Length);
            }
            return sfnt;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static int Pad4(int n) => (n + 3) & ~3;
    private static ushort U16(byte[] b, int o) => (ushort)((b[o] << 8) | b[o + 1]);
    private static uint U32(byte[] b, int o) => ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
    private static void W16(byte[] b, int o, ushort v) { b[o] = (byte)(v >> 8); b[o + 1] = (byte)v; }
    private static void W32(byte[] b, int o, uint v)
    {
        b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v;
    }
}
