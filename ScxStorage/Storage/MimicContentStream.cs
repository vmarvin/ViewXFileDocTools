// The mimic document as Geo SCADA stores and serves it: the "content stream" returned by
// IObjectConfiguration.GetDocumentContent (ClearScada.Client.dll) and written back by
// SetDocumentContent.
//
// Layout (verified on all 1184 live documents; the 63-byte prefix is byte-identical in every one
// of them except the two length fields):
//
//   0x00  WORD  2
//   0x02  WORD  6, "CMimic", WORD 0            class of the payload
//   0x12  DWORD 3
//   0x16  WORD  1, BYTE 0
//   0x19  WORD  0xFFFF
//   0x1B  WORD  11, "CFileObject", WORD 0      name of the payload
//   0x35  DWORD size1 = compressedLength + 22
//   0x39  WORD  5
//   0x3B  DWORD size2 = compressedLength + 8
//   0x3F  "ZLIB"
//   0x43  DWORD uncompressed length
//   0x47  zlib stream (compressedLength bytes)
//         cache descriptor ("CDBObject" ...), kept verbatim
//
// The cache descriptor after the deflate stream is not re-generated: it is a ViewX cache record
// (user, timestamps, related object ids) whose layout is outside this library, so the original
// bytes are carried through unchanged.
using System;
using System.IO;
using ScxStorage.Mimic;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Storage
{
    /// <summary>Thrown when a content stream does not have the layout above.</summary>
    public sealed class ContentStreamException : Exception
    {
        public ContentStreamException(string message) : base(message)
        {
        }
    }

    /// <summary>A mimic document together with the container Geo SCADA stores it in.</summary>
    public sealed class MimicContentStream
    {
        /// <summary>Total size of the fixed prefix in front of the "ZLIB" marker.</summary>
        public const int PrefixLength = 0x3F;

        /// <summary>Offset of the deflate stream.</summary>
        public const int DataOffset = 0x47;

        private byte[] _compressed = new byte[0];
        private byte[] _originalPayload = new byte[0];

        /// <summary>Class name stored in the prefix (always "CMimic" for a mimic document).</summary>
        public string ClassName { get; set; } = "CMimic";

        /// <summary>Payload name stored in the prefix (always "CFileObject").</summary>
        public string PayloadName { get; set; } = "CFileObject";



        /// <summary>The uncompressed document body - the CArchive payload of CMimicDoc.</summary>
        public byte[] Payload { get; private set; }

        /// <summary>The ViewX cache descriptor that follows the deflate stream.</summary>
        public byte[] Trailer { get; private set; }

        /// <summary>The parsed document.</summary>
        public MimicDocument Document { get; private set; }

        private MimicContentStream()
        {
        }

        /// <summary>Compressed length stored in the stream.</summary>
        public int CompressedLength => _compressed.Length;

        /// <summary>True when the payload differs from the bytes the stream was read from.</summary>
        public bool IsModified => !BytesEqual(_originalPayload, Payload);

        // ---------------------------------------------------------------- reading

        public static bool LooksLikeContentStream(byte[] data)
        {
            return data != null && data.Length > DataOffset
                   && data[0] == 0x02 && data[1] == 0x00
                   && data[0x3F] == (byte)'Z' && data[0x40] == (byte)'L'
                   && data[0x41] == (byte)'I' && data[0x42] == (byte)'B';
        }

        /// <summary>Reads the content stream Geo SCADA's GetDocumentContent produced.</summary>
        public static MimicContentStream FromBytes(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (!LooksLikeContentStream(data))
                throw new ContentStreamException(
                    "not a mimic content stream: expected the 63-byte prefix and the ZLIB marker");

            var stream = new MimicContentStream();
            stream.ClassName = ReadPrefixString(data, 2);
            stream.PayloadName = ReadPrefixString(data, 0x1B);

            uint size1 = ReadU32(data, 0x35);
            uint size2 = ReadU32(data, 0x3B);
            uint uncompressed = ReadU32(data, 0x43);
            if (size2 < 8) throw new ContentStreamException("size2 = " + size2 + " is below the 8-byte overhead");
            int compressedLength = (int)(size2 - 8);
            if (size1 != size2 + 14)
                throw new ContentStreamException(
                    "size1 (" + size1 + ") is not size2 + 14 (" + (size2 + 14) + ")");
            if ((long)DataOffset + compressedLength > data.Length)
                throw new ContentStreamException(
                    "the deflate stream (" + compressedLength + " bytes at 0x47) overruns the " + data.Length + "-byte stream");

            stream._compressed = new byte[compressedLength];
            Buffer.BlockCopy(data, DataOffset, stream._compressed, 0, compressedLength);

            stream.Payload = Zlib.Inflate(data, DataOffset, compressedLength);
            if (stream.Payload.Length != uncompressed)
                throw new ContentStreamException(
                    "the stream declares " + uncompressed + " uncompressed bytes but deflate produced " + stream.Payload.Length);

            int trailerLength = data.Length - DataOffset - compressedLength;
            stream.Trailer = new byte[trailerLength];
            Buffer.BlockCopy(data, DataOffset + compressedLength, stream.Trailer, 0, trailerLength);

            stream._originalPayload = (byte[])stream.Payload.Clone();
            stream.Document = MimicDocument.Parse(stream.Payload);
            return stream;
        }

        /// <summary>Reads a content stream from a MemoryStream (the ClearScada.Client return type).</summary>
        public static MimicContentStream FromStream(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            var memory = stream as MemoryStream;
            if (memory != null) return FromBytes(memory.ToArray());

            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return FromBytes(buffer.ToArray());
            }
        }

        public static MimicContentStream FromFile(string path)
        {
            return FromBytes(File.ReadAllBytes(path));
        }

        /// <summary>Wraps an existing document, e.g. one built or edited in memory.</summary>
        public static MimicContentStream FromDocument(MimicDocument document, byte[] trailer)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            var stream = new MimicContentStream
            {
                Document = document,
                Payload = document.ToArray(),
                Trailer = trailer ?? new byte[0],
            };
            stream._originalPayload = stream.Payload;
            return stream;
        }

        // ---------------------------------------------------------------- writing

        /// <summary>Replaces the payload from the in-memory document.</summary>
        public void UpdatePayload()
        {
            Payload = Document.ToArray();
        }

        public byte[] ToArray()
        {
            // The document model is authoritative: serialize it, and only recompress when the
            // bytes changed. An unmodified document therefore reproduces the original stream
            // byte for byte, including the exact deflate output of the server.
            Payload = Document.ToArray();
            bool modified = !BytesEqual(_originalPayload, Payload);
            byte[] compressed = modified || _compressed.Length == 0 ? Zlib.Deflate(Payload) : _compressed;

            var writer = new ArchiveWriter();
            // 0x00: WORD 2
            writer.U16(2);
            // 0x02: class name
            writer.U16(6);
            WriteUtf16(writer, "CMimic");
            writer.U16(0);
            // 0x12: DWORD 3
            writer.U32(3);
            // 0x16: WORD 1, BYTE 0
            writer.U16(1);
            writer.U8(0);
            // 0x19: WORD 0xFFFF
            writer.U16(0xFFFF);
            // 0x1B: payload name
            writer.U16(11);
            WriteUtf16(writer, "CFileObject");
            writer.U16(0);
            // 0x35: lengths
            writer.U32((uint)(compressed.Length + 22));
            writer.U16(5);
            writer.U32((uint)(compressed.Length + 8));
            // 0x3F: marker and uncompressed length
            writer.U8((byte)'Z');
            writer.U8((byte)'L');
            writer.U8((byte)'I');
            writer.U8((byte)'B');
            writer.U32((uint)Payload.Length);
            writer.Raw(compressed);
            writer.Raw(Trailer);
            return writer.ToArray();
        }

        public void WriteTo(Stream stream)
        {
            byte[] bytes = ToArray();
            stream.Write(bytes, 0, bytes.Length);
        }

        /// <summary>The exact MemoryStream shape ClearScada.Client expects for SetDocumentContent.</summary>
        public MemoryStream ToMemoryStream()
        {
            return new MemoryStream(ToArray(), false);
        }

        public void Save(string path)
        {
            File.WriteAllBytes(path, ToArray());
        }

        // ---------------------------------------------------------------- helpers

        private static void WriteUtf16(ArchiveWriter writer, string text)
        {
            foreach (char c in text)
            {
                writer.U8((byte)c);
                writer.U8((byte)(c >> 8));
            }
        }

        private static string ReadPrefixString(byte[] data, int offset)
        {
            int length = data[offset] | (data[offset + 1] << 8);
            if (length < 0 || offset + 2 + length * 2 + 2 > data.Length)
                throw new ContentStreamException("string at 0x" + offset.ToString("X") + " overruns the stream");
            var chars = new char[length];
            for (int i = 0; i < length; i++)
                chars[i] = (char)(data[offset + 2 + i * 2] | (data[offset + 3 + i * 2] << 8));
            return new string(chars);
        }

        private static uint ReadU32(byte[] data, int offset)
        {
            return (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24));
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i]) return false;
            return true;
        }
    }
}

