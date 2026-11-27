// MFC CArchive wire primitives of a Geo SCADA Expert mimic document.
//
// The encoding below is not documented by Schneider Electric. Every primitive reproduces the bytes
// the product writes, and each one is verified byte for byte on 1190 live documents (see
// docs/MIMIC.md):
//
//   U8/U16/U32/U64   little endian, unpacked
//   F32/F64          raw IEEE-754, byte order unchanged
//   CStringW         FF FE FF marker, length as BYTE (0xFF + WORD when >= 0xFF), UTF-16 units
//   Moniker          DWORD 0x0BADF00D, DWORD byte length, UTF-16, DWORD 0xC001D00D
//   Point            BYTE version (2, or 1 with one extra byte), LONG x, LONG y
using System;
using System.Text;

namespace ScxStorage.Mimic.Wire
{
    /// <summary>Thrown when a stream does not match the compiled-in field layout.</summary>
    public class MimicFormatException : Exception
    {
        /// <summary>Absolute offset in the stream where the mismatch was detected.</summary>
        public readonly int Offset;

        /// <summary>What was being read (a class member or a structural marker).</summary>
        public readonly string What;

        public MimicFormatException(int offset, string what, string detail)
            : base("0x" + offset.ToString("X") + ": " + what + ": " + detail)
        {
            Offset = offset;
            What = what ?? string.Empty;
        }
    }

    /// <summary>
    /// Sequential reader over a document payload. Every read is bounds checked and reports the
    /// offset on failure, so a layout mistake points at the exact field instead of drifting.
    /// </summary>
    public sealed class ArchiveReader
    {
        private readonly byte[] _data;

        public ArchiveReader(byte[] data)
            : this(data, 0)
        {
        }

        public ArchiveReader(byte[] data, int position)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            if (position < 0 || position > data.Length)
                throw new ArgumentOutOfRangeException(nameof(position));
            Pos = position;
        }

        /// <summary>Current offset inside <see cref="Data"/>.</summary>
        public int Pos { get; private set; }

        public byte[] Data => _data;

        public int Length => _data.Length;

        public int Remaining => _data.Length - Pos;

        public bool AtEnd => Pos == _data.Length;

        /// <summary>Moves the cursor forward by <paramref name="count"/> already validated bytes.</summary>
        public void Skip(int count, string what = "skip")
        {
            Need(count, what);
            Pos += count;
        }

        private void Need(int count, string what)
        {
            if (count < 0 || Pos < 0 || (long)Pos + count > _data.Length)
                throw new MimicFormatException(Pos, what,
                    "need " + count + " byte(s), only " + (_data.Length - Pos) + " left");
        }

        public byte PeekByte(string what = "byte")
        {
            Need(1, what);
            return _data[Pos];
        }

        public byte U8(string what = "byte")
        {
            Need(1, what);
            return _data[Pos++];
        }

        public ushort U16(string what = "word")
        {
            Need(2, what);
            ushort value = (ushort)(_data[Pos] | (_data[Pos + 1] << 8));
            Pos += 2;
            return value;
        }

        public uint U32(string what = "dword")
        {
            Need(4, what);
            uint value = (uint)(_data[Pos]
                                | (_data[Pos + 1] << 8)
                                | (_data[Pos + 2] << 16)
                                | (_data[Pos + 3] << 24));
            Pos += 4;
            return value;
        }

        public int I32(string what = "long") => unchecked((int)U32(what));

        public ulong U64(string what = "qword")
        {
            Need(8, what);
            ulong low = U32(what);
            ulong high = U32(what);
            return low | (high << 32);
        }

        public long I64(string what = "int64") => unchecked((long)U64(what));

        public float F32(string what = "float")
        {
            uint bits = U32(what);
            return BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
        }

        public double F64(string what = "double") => BitConverter.Int64BitsToDouble(I64(what));

        public Guid Guid(string what = "guid")
        {
            Need(16, what);
            var bytes = new byte[16];
            Buffer.BlockCopy(_data, Pos, bytes, 0, 16);
            Pos += 16;
            return new Guid(bytes);
        }

        public byte[] Raw(int count, string what)
        {
            if (count < 0) throw new MimicFormatException(Pos, what, "negative length " + count);
            Need(count, what);
            var bytes = new byte[count];
            Buffer.BlockCopy(_data, Pos, bytes, 0, count);
            Pos += count;
            return bytes;
        }

        public void Expect(byte expected, string what)
        {
            int at = Pos;
            byte got = U8(what);
            if (got != expected)
                throw new MimicFormatException(at, what,
                    "expected 0x" + expected.ToString("X2") + ", found 0x" + got.ToString("X2"));
        }

        public void Expect(ushort expected, string what)
        {
            int at = Pos;
            ushort got = U16(what);
            if (got != expected)
                throw new MimicFormatException(at, what,
                    "expected 0x" + expected.ToString("X4") + ", found 0x" + got.ToString("X4"));
        }

        public void Expect(uint expected, string what)
        {
            int at = Pos;
            uint got = U32(what);
            if (got != expected)
                throw new MimicFormatException(at, what,
                    "expected 0x" + expected.ToString("X8") + ", found 0x" + got.ToString("X8"));
        }

        /// <summary>
        /// CDBArchive string: WORD length followed by UTF-16 code units, with no marker and no
        /// terminator (the terminator is a separate WORD written by the callers that need it).
        /// </summary>
        public string CStr(string what = "string")
        {
            int at = Pos;
            int length = U16(what + " length");
            if (length > 4096)
                throw new MimicFormatException(at, what, "implausible length " + length);
            Need(length * 2, what);
            string text = Encoding.Unicode.GetString(_data, Pos, length * 2);
            Pos += length * 2;
            return text;
        }

        /// <summary>CArchive Unicode string: FF FE FF, length, UTF-16 code units.</summary>
        public string WStr(string what = "string")
        {
            int at = Pos;
            Expect(0xFF, what + " marker[0]");
            Expect(0xFE, what + " marker[1]");
            Expect(0xFF, what + " marker[2]");
            int length = U8(what + " length");
            if (length == 0xFF) length = U16(what + " length(lo)");
            if (length == 0) return string.Empty;
            Need(length * 2, what);
            string text = Encoding.Unicode.GetString(_data, Pos, length * 2);
            Pos += length * 2;
            if (text.IndexOf('\uFFFD') >= 0)
                throw new MimicFormatException(at, what, "decoded text contains U+FFFD");
            return text;
        }

        /// <summary>SerializeMoniker: 0x0BADF00D, byte length, UTF-16, 0xC001D00D.</summary>
        public string Moniker(string what = "moniker")
        {
            Expect(0x0BADF00Du, what + " start marker");
            uint byteLength = U32(what + " byte length");
            if ((byteLength & 1) != 0)
                throw new MimicFormatException(Pos - 4, what, "odd byte length " + byteLength);
            if (byteLength == 0)
            {
                Expect(0xC001D00Du, what + " end marker");
                return string.Empty;
            }
            Need((int)byteLength, what);
            string text = Encoding.Unicode.GetString(_data, Pos, (int)byteLength);
            Pos += (int)byteLength;
            Expect(0xC001D00Du, what + " end marker");
            return text;
        }

        /// <summary>
        /// SerializeTag: 0xDEADBEEF, byte length, DWORD 0, UTF-16 bytes,
        /// 0xCABBA6E5. Used by script tags and by the trace source references of a graph.
        /// </summary>
        public string Tag(string what = "tag")
        {
            int at = Pos;
            Expect(0xDEADBEEFu, what + " start marker");
            uint byteLength = U32(what + " byte length");
            if ((byteLength & 1) != 0)
                throw new MimicFormatException(Pos - 4, what, "odd byte length " + byteLength);
            Expect(0u, what + " reserved");
            if (byteLength > 1u << 20)
                throw new MimicFormatException(at, what, "implausible length " + byteLength);
            Need((int)byteLength, what);
            string text = Encoding.Unicode.GetString(_data, Pos, (int)byteLength);
            Pos += (int)byteLength;
            Expect(0xCABBA6E5u, what + " end marker");
            return text;
        }

        /// <summary>CDrwPoint: version byte, optional flag, x, y.</summary>
        public void Point(out int x, out int y, string what = "point")
        {
            int at = Pos;
            byte version = U8(what + " version");
            if (version == 1) U8(what + " flag");
            else if (version != 2)
                throw new MimicFormatException(at, what, "unexpected point version " + version);
            x = I32(what + " x");
            y = I32(what + " y");
        }

        public MimicFormatException Fail(string what, string detail) =>
            new MimicFormatException(Pos, what, detail);
    }
}

