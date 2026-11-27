// Inverse of ArchiveReader: writes the same primitives, in the order the caller asks for them.
using System;
using System.IO;

namespace ScxStorage.Mimic.Wire
{
    /// <summary>Sequential writer that produces a document payload byte for byte.</summary>
    public sealed class ArchiveWriter
    {
        private readonly MemoryStream _stream = new MemoryStream();

        public int Pos => (int)_stream.Length;

        public byte[] ToArray() => _stream.ToArray();

        public void U8(byte value) => _stream.WriteByte(value);

        public void U16(ushort value)
        {
            _stream.WriteByte((byte)value);
            _stream.WriteByte((byte)(value >> 8));
        }

        public void U32(uint value)
        {
            _stream.WriteByte((byte)value);
            _stream.WriteByte((byte)(value >> 8));
            _stream.WriteByte((byte)(value >> 16));
            _stream.WriteByte((byte)(value >> 24));
        }

        public void I32(int value) => U32(unchecked((uint)value));

        public void U64(ulong value)
        {
            U32((uint)value);
            U32((uint)(value >> 32));
        }

        public void I64(long value) => U64(unchecked((ulong)value));

        public void F32(float value) => U32((uint)BitConverter.ToInt32(BitConverter.GetBytes(value), 0));

        public void F64(double value) => I64(BitConverter.DoubleToInt64Bits(value));

        public void Guid(Guid value)
        {
            byte[] bytes = value.ToByteArray();
            _stream.Write(bytes, 0, 16);
        }

        public void Raw(byte[] bytes)
        {
            if (bytes != null && bytes.Length > 0) _stream.Write(bytes, 0, bytes.Length);
        }

        /// <summary>CDBArchive string: WORD length followed by UTF-16 code units.</summary>
        public void CStr(string text)
        {
            text = text ?? string.Empty;
            U16((ushort)text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                _stream.WriteByte((byte)text[i]);
                _stream.WriteByte((byte)(text[i] >> 8));
            }
        }

        public void WStr(string text)
        {
            text = text ?? string.Empty;
            _stream.WriteByte(0xFF);
            _stream.WriteByte(0xFE);
            _stream.WriteByte(0xFF);
            if (text.Length < 0xFF)
            {
                _stream.WriteByte((byte)text.Length);
            }
            else
            {
                _stream.WriteByte(0xFF);
                U16((ushort)text.Length);
            }
            for (int i = 0; i < text.Length; i++)
            {
                _stream.WriteByte((byte)text[i]);
                _stream.WriteByte((byte)(text[i] >> 8));
            }
        }

        public void Moniker(string text)
        {
            text = text ?? string.Empty;
            U32(0x0BADF00D);
            U32((uint)(text.Length * 2));
            for (int i = 0; i < text.Length; i++)
            {
                _stream.WriteByte((byte)text[i]);
                _stream.WriteByte((byte)(text[i] >> 8));
            }
            U32(0xC001D00D);
        }

        /// <summary>SerializeTag: 0xDEADBEEF, byte length, DWORD 0, UTF-16, 0xCABBA6E5.</summary>
        public void Tag(string text)
        {
            text = text ?? string.Empty;
            U32(0xDEADBEEF);
            U32((uint)(text.Length * 2));
            U32(0);
            for (int i = 0; i < text.Length; i++)
            {
                _stream.WriteByte((byte)text[i]);
                _stream.WriteByte((byte)(text[i] >> 8));
            }
            U32(0xCABBA6E5);
        }

        public void Point(int x, int y)
        {
            U8(2);
            I32(x);
            I32(y);
        }
    }
}

