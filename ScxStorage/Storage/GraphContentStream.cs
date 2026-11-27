// The CFileObject container of a graph document, as returned by
// IObjectConfiguration.GetDocumentContent for a CGraph object.
//
// Layout (all nine documents of the live database have exactly this shape):
//   WORD   2
//   WORD   name length, UTF-16 "CFileObject"
//   WORD   0
//   DWORD  size1          always size2 + 14
//   WORD   method         5 = stored, uncompressed; a graph has no "ZLIB" stage
//   DWORD  size2          document body length
//   BYTE[] body           CGraphDoc archive
//   BYTE[] trailer        opaque DB metadata (document specific)
//
// The trailer carries per-document identity/CRC metadata, so it is preserved verbatim and never
// regenerated; a container created from scratch has to be given a trailer (see GraphFile and the
// `graph-pack` command of ViewXFileDocTools, which wraps a body with the trailer of a template document).
using System;
using System.IO;
using System.Text;
using ScxStorage.Graph;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Storage
{
    /// <summary>The CFileObject wrapper of a graph document.</summary>
    public sealed class GraphContentStream
    {
        public const ushort CurrentVersion = 2;
        public const string DefaultName = "CFileObject";
        public const ushort StoredMethod = 5;

        public ushort Version { get; set; } = CurrentVersion;

        public string Name { get; set; } = DefaultName;

        public ushort Reserved { get; set; }

        /// <summary>Storage method; 5 means "stored", the only one a graph uses.</summary>
        public ushort Method { get; set; } = StoredMethod;

        /// <summary>Per-document DB trailer, kept verbatim.</summary>
        public byte[] Trailer { get; set; } = new byte[0];

        public GraphDocument Document { get; private set; }

        /// <summary>Body bytes of the last read or write.</summary>
        public byte[] Body { get; private set; } = new byte[0];

        private GraphContentStream()
        {
        }

        /// <summary>
        /// True when the bytes are a CFileObject container whose body is a CGraphDoc stream.
        /// The wrapper alone is not enough: XY plots use the same one, so the body version word
        /// decides (graphs start with 0x10, an XY plot body starts with its CDataTarget version).
        /// </summary>
        public static bool LooksLikeContainer(byte[] data)
        {
            if (data == null || data.Length < 8) return false;
            int length = data[2] | (data[3] << 8);
            if (length <= 0 || 4 + length * 2 > data.Length) return false;
            if (Encoding.Unicode.GetString(data, 4, length * 2) != DefaultName) return false;

            // version(2) name(2n) reserved(2) size1(4) method(2) size2(4) body
            int bodyOffset = 4 + length * 2 + 2 + 4 + 2 + 4;
            if (bodyOffset + 2 > data.Length) return false;
            return BitConverter.ToUInt16(data, bodyOffset) == GraphDocument.CurrentVersion;
        }

        public static GraphContentStream FromBytes(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (!LooksLikeContainer(data))
                throw new GraphFormatException(0, "graph container",
                    "expected the CFileObject wrapper (WORD 2, 'CFileObject')");

            var reader = new ArchiveReader(data);
            var container = new GraphContentStream { Version = reader.U16("container version") };
            if (container.Version != CurrentVersion)
                throw new GraphFormatException(0, "container version",
                    "only version " + CurrentVersion + " is modelled, found " + container.Version);

            int length = reader.U16("container name length");
            if (length <= 0 || length > 4096)
                throw new GraphFormatException(2, "container name length", "implausible length " + length);
            byte[] nameBytes = reader.Raw(length * 2, "container name");
            container.Name = Encoding.Unicode.GetString(nameBytes, 0, nameBytes.Length);
            container.Reserved = reader.U16("container reserved");

            uint size1 = reader.U32("container size1");
            container.Method = reader.U16("container method");
            uint size2 = reader.U32("container size2");
            if (container.Method != StoredMethod)
                throw new GraphFormatException(0, "container method",
                    "method " + container.Method + " is not stored/uncompressed (5); " +
                    "compressed CFileObject bodies are not graph documents");
            if (size1 != size2 + 14u)
                throw new GraphFormatException(0, "container size",
                    "size1 " + size1 + " does not equal size2 + 14 (" + size2 + " + 14)");
            if (size2 > reader.Remaining)
                throw new GraphFormatException(reader.Pos, "container body",
                    "declared " + size2 + " byte(s), only " + reader.Remaining + " left");

            container.Body = reader.Raw((int)size2, "container body");
            container.Trailer = reader.Raw(reader.Remaining, "container trailer");
            container.Document = GraphDocumentReader.Read(container.Body);
            return container;
        }

        public static GraphContentStream FromFile(string path) => FromBytes(File.ReadAllBytes(path));

        public static GraphContentStream FromStream(Stream stream)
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

        /// <summary>Wraps an existing document; the trailer must come from a real document.</summary>
        public static GraphContentStream FromDocument(GraphDocument document, byte[] trailer)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            return new GraphContentStream { Document = document, Trailer = trailer ?? new byte[0] };
        }

        /// <summary>Body length that <see cref="ToArray"/> will write.</summary>
        public int BodyLength => GraphDocumentWriter.Write(Document).Length;

        public byte[] ToArray()
        {
            if (Document == null) throw new InvalidOperationException("no document to save");
            if (Version != CurrentVersion)
                throw new GraphFormatException(0, "container version",
                    "only version " + CurrentVersion + " can be written, found " + Version);
            if (Method != StoredMethod)
                throw new GraphFormatException(0, "container method",
                    "only stored/uncompressed method " + StoredMethod + " can be written, found " + Method);
            if (Name == null || Name.Length * 2 > 0xFFFF)
                throw new GraphFormatException(0, "container name", "name is missing or too long");
            if (Trailer.Length == 0)
                throw new GraphFormatException(0, "container trailer",
                    "the DB trailer is document specific and cannot be regenerated; " +
                    "load an existing document or assign Trailer explicitly");

            Body = GraphDocumentWriter.Write(Document);
            var writer = new ArchiveWriter();
            writer.U16(Version);
            writer.U16((ushort)Name.Length);
            for (int i = 0; i < Name.Length; i++)
            {
                writer.U8((byte)Name[i]);
                writer.U8((byte)(Name[i] >> 8));
            }
            writer.U16(Reserved);
            writer.U32((uint)(Body.Length + 14));
            writer.U16(Method);
            writer.U32((uint)Body.Length);
            writer.Raw(Body);
            writer.Raw(Trailer);
            return writer.ToArray();
        }

        /// <summary>Rebuilds the container around a different document, keeping the trailer.</summary>
        public void ReplaceDocument(GraphDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            Document = document;
        }

        public void WriteTo(Stream stream)
        {
            byte[] bytes = ToArray();
            stream.Write(bytes, 0, bytes.Length);
        }

        /// <summary>The MemoryStream shape ClearScada.Client expects for SetDocumentContent.</summary>
        public MemoryStream ToMemoryStream() => new MemoryStream(ToArray(), false);

        public void Save(string path) => File.WriteAllBytes(path, ToArray());

        public override string ToString() =>
            "CFileObject v" + Version + " method=" + Method + " body=" + Body.Length +
            " trailer=" + Trailer.Length;
    }
}
