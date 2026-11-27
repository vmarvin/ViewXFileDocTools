// The remaining Geo SCADA file objects, unified behind one small API - like MimicFile and
// GraphFile, but for the documents that are neither a mimic nor a graph:
//
//   CDBArchive   WORD 2, CString class name, WORD 0, DWORD bodyLength, body, tail
//                (CDataGrid, CLogicST, CLogicFBD, CSchedule; the tail holds CDBObject /
//                 CLogicCore / CLogicDebug sections written by the server)
//
//   CFileObject  WORD 2, "CFileObject", WORD 0, size1, WORD 5, size2, body, trailer
//                (CXYPlot; the same wrapper graphs use, told apart by the body version word)
//
//   plain        Python:     WORD 1, DWORD char count, UTF-16 text, WORD 0
//                CDataTable: WORD 3, then the field table (no wrapper, no tail)
//
// The body is decoded by DocBodies; the tail and the trailer are server metadata and are kept
// verbatim, so every document round-trips byte for byte.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ScxStorage.Docs;
using ScxStorage.Json;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Storage
{
    /// <summary>A parsed file object that can be written back byte for byte.</summary>
    public abstract class DocFile
    {
        /// <summary>Container and class, e.g. "CDBArchive:CDataGrid" or "Python".</summary>
        public abstract string Kind { get; }

        /// <summary>One line summary.</summary>
        public abstract string Describe { get; }

        /// <summary>Path this document was opened from or last saved to.</summary>
        public string SavedPath { get; protected set; }

        public abstract byte[] ToBytes();

        public void Save(string path = null)
        {
            path = path ?? SavedPath;
            if (path == null) throw new ArgumentNullException(nameof(path));
            File.WriteAllBytes(path, ToBytes());
            SavedPath = path;
        }

        public static DocFile Open(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            DocFile file = FromBytes(File.ReadAllBytes(path), path);
            file.SavedPath = path;
            return file;
        }

        public static DocFile FromBytes(byte[] data, string path = null)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.Length < 2)
                throw new DocFormatException(0, "input", "file is too short");

            ushort first = BitConverter.ToUInt16(data, 0);
            if (first == PythonDoc.CurrentVersion)
            {
                PythonDoc python = PythonDoc.Parse(data);
                python.SavedPath = path;
                return python;
            }
            if (first == DataTableDoc.CurrentVersion)
            {
                DataTableDoc table = DataTableDoc.Parse(data);
                table.SavedPath = path;
                return table;
            }
            if (first == CdbArchiveDoc.ContainerVersion)
            {
                string name = PeekClass(data);
                if (name == "CMimic")
                    throw new DocFormatException(0, "input", "a CMimic document; open it as a mimic");
                DocFile file = name == "CFileObject"
                    ? (DocFile)FileObjectDoc.Parse(data)
                    : CdbArchiveDoc.Parse(data);
                file.SavedPath = path;
                return file;
            }
            throw new DocFormatException(0, "input",
                "unknown document header 0x" + first.ToString("X4"));
        }

        /// <summary>True when the bytes are one of the documents this class handles.</summary>
        public static bool LooksLike(byte[] data)
        {
            if (data == null || data.Length < 4) return false;
            ushort first = BitConverter.ToUInt16(data, 0);
            if (first == PythonDoc.CurrentVersion || first == DataTableDoc.CurrentVersion) return true;
            if (first != CdbArchiveDoc.ContainerVersion) return false;

            string name = PeekClass(data);
            if (name == null || name == "CMimic") return false;
            if (name == "CFileObject") return !GraphContentStream.LooksLikeContainer(data);
            return Array.IndexOf(DocBodies.KnownClasses, name) >= 0;
        }

        /// <summary>Reads the CString class name that follows the container version word.</summary>
        private static string PeekClass(byte[] data)
        {
            int length = data[2] | (data[3] << 8);
            if (length < 0 || 4 + length * 2 > data.Length) return null;
            return Encoding.Unicode.GetString(data, 4, length * 2);
        }

        public override string ToString() => Describe;
    }

    /// <summary>
    /// CDBArchive wrapper: WORD 2, class name, WORD 0, DWORD body length, body, tail.
    /// The tail is server metadata (CDBObject / CLogicCore / CLogicDebug) kept verbatim;
    /// bodyLength covers only the document body.
    /// </summary>
    public sealed class CdbArchiveDoc : DocFile
    {
        public const ushort ContainerVersion = 2;

        public ushort Version { get; set; } = ContainerVersion;

        public string ClassName { get; set; } = string.Empty;

        public ushort Reserved { get; set; }

        public IDocBody Model { get; set; } = new RawBody();

        public byte[] Tail { get; set; } = new byte[0];

        public override string Kind => "CDBArchive:" + ClassName;

        public override string Describe => (Model == null ? "no body" : Model.Describe) +
                                           ", tail=" + Tail.Length + " byte(s)";

        public static CdbArchiveDoc Parse(byte[] data)
        {
            var reader = new ArchiveReader(data);
            var doc = new CdbArchiveDoc { Version = reader.U16("cdb version") };
            if (doc.Version != ContainerVersion)
                throw new DocFormatException(0, "cdb version", "expected 2, found " + doc.Version);

            doc.ClassName = reader.CStr("cdb class");
            doc.Reserved = reader.U16("cdb reserved");
            uint length = reader.U32("cdb body length");
            if (length > reader.Remaining)
                throw new DocFormatException(reader.Pos - 4, "cdb body length",
                    "declared " + length + " byte(s), only " + reader.Remaining + " left");

            byte[] body = reader.Raw((int)length, "cdb body");
            doc.Tail = reader.Raw(reader.Remaining, "cdb tail");
            doc.Model = DocBodies.Parse(doc.ClassName, body);
            return doc;
        }

        public override byte[] ToBytes()
        {
            if (Model == null) throw new InvalidOperationException("no body model");
            byte[] body = Model.ToBytes();

            var writer = new ArchiveWriter();
            writer.U16(Version);
            writer.CStr(ClassName);
            writer.U16(Reserved);
            writer.U32((uint)body.Length);
            writer.Raw(body);
            writer.Raw(Tail ?? new byte[0]);
            return writer.ToArray();
        }
    }

    /// <summary>
    /// CFileObject wrapper used by XY plots (and by graphs, which have their own class):
    /// WORD 2, name, WORD 0, size1 = size2 + 14, WORD method 5, DWORD size2, body, trailer.
    /// </summary>
    public sealed class FileObjectDoc : DocFile
    {
        public ushort Version { get; set; } = CdbArchiveDoc.ContainerVersion;

        public string Name { get; set; } = "CFileObject";

        public ushort Reserved { get; set; }

        public ushort Method { get; set; } = 5;

        public IDocBody Model { get; set; } = new RawBody();

        public byte[] Trailer { get; set; } = new byte[0];

        public override string Kind => "CFileObject:" + (Model == null ? "raw" : Model.GetType().Name);

        public override string Describe => (Model == null ? "no body" : Model.Describe) +
                                           ", trailer=" + Trailer.Length + " byte(s)";

        public static FileObjectDoc Parse(byte[] data)
        {
            var reader = new ArchiveReader(data);
            var doc = new FileObjectDoc { Version = reader.U16("container version") };
            if (doc.Version != CdbArchiveDoc.ContainerVersion)
                throw new DocFormatException(0, "container version", "expected 2, found " + doc.Version);

            doc.Name = reader.CStr("container name");
            doc.Reserved = reader.U16("container reserved");
            uint size1 = reader.U32("container size1");
            doc.Method = reader.U16("container method");
            uint size2 = reader.U32("container size2");
            if (doc.Method != 5)
                throw new DocFormatException(reader.Pos - 6, "container method",
                    "expected stored method 5, found " + doc.Method);
            if (size1 != size2 + 14u)
                throw new DocFormatException(0, "container size",
                    "size1 " + size1 + " != size2 + 14 (" + size2 + " + 14)");
            if (size2 > reader.Remaining)
                throw new DocFormatException(reader.Pos, "container body",
                    "declared " + size2 + " byte(s), only " + reader.Remaining + " left");

            byte[] body = reader.Raw((int)size2, "container body");
            doc.Trailer = reader.Raw(reader.Remaining, "container trailer");
            doc.Model = DocBodies.Parse(doc.Name, body);
            return doc;
        }

        public override byte[] ToBytes()
        {
            if (Model == null) throw new InvalidOperationException("no body model");
            byte[] body = Model.ToBytes();

            var writer = new ArchiveWriter();
            writer.U16(Version);
            writer.CStr(Name);
            writer.U16(Reserved);
            writer.U32((uint)(body.Length + 14));
            writer.U16(Method);
            writer.U32((uint)body.Length);
            writer.Raw(body);
            writer.Raw(Trailer ?? new byte[0]);
            return writer.ToArray();
        }
    }

    /// <summary>
    /// Python program or library (CPythonProgram, CPythonLibrary):
    /// WORD 1, DWORD character count, UTF-16 text, WORD 0.
    /// </summary>
    public sealed class PythonDoc : DocFile
    {
        public const ushort CurrentVersion = 1;

        public ushort Version { get; set; } = CurrentVersion;

        public string Text { get; set; } = string.Empty;

        public ushort Terminator { get; set; }

        public override string Kind => "Python";

        public override string Describe => "Python: " + Text.Length + " character(s)";

        public static PythonDoc Parse(byte[] data)
        {
            var reader = new ArchiveReader(data);
            var doc = new PythonDoc { Version = reader.U16("python version") };
            if (doc.Version != CurrentVersion)
                throw new DocFormatException(0, "python version", "expected 1, found " + doc.Version);

            uint chars = reader.U32("python character count");
            if (chars > reader.Remaining / 2)
                throw new DocFormatException(reader.Pos - 4, "python character count",
                    "declared " + chars + " chars, only " + (reader.Remaining / 2) + " available");
            doc.Text = Encoding.Unicode.GetString(reader.Raw((int)chars * 2, "python text"));
            doc.Terminator = reader.U16("python terminator");
            if (!reader.AtEnd)
                throw new DocFormatException(reader.Pos, "python document", reader.Remaining + " trailing byte(s)");
            return doc;
        }

        public override byte[] ToBytes()
        {
            var writer = new ArchiveWriter();
            writer.U16(Version);
            writer.U32((uint)Text.Length);
            for (int i = 0; i < Text.Length; i++)
            {
                writer.U8((byte)Text[i]);
                writer.U8((byte)(Text[i] >> 8));
            }
            writer.U16(Terminator);
            return writer.ToArray();
        }
    }

    /// <summary>One field of a CDataTable document.</summary>
    public sealed class DataTableField
    {
        public uint Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public uint Type { get; set; }

        public byte Indexed { get; set; }

        public uint Size { get; set; }

        public uint Flags { get; set; }

        /// <summary>Extra DWORD when <see cref="Type"/> is 6.</summary>
        public uint Extra { get; set; }

        public override string ToString() =>
            Id + ":" + Name + " type=" + Type + " indexed=" + Indexed + " size=" + Size +
            " flags=" + Flags + (Type == 6 ? " extra=" + Extra : string.Empty);
    }

    /// <summary>
    /// CDataTable document - one field record per field, and nothing else. The file is exactly the
    /// fields block:
    ///   WORD 3, DWORD base, DWORD fieldCount,
    ///   fieldCount x { DWORD id; SaveString name; DWORD type; BYTE indexed; DWORD size;
    ///                  DWORD flags; type == 6 ? DWORD extra : nothing }
    /// </summary>
    public sealed class DataTableDoc : DocFile
    {
        public const ushort CurrentVersion = 3;

        public ushort Version { get; set; } = CurrentVersion;

        /// <summary>TableDefDataFile field id base (+0x30c).</summary>
        public uint Base { get; set; }

        public List<DataTableField> Fields { get; } = new List<DataTableField>();

        public override string Kind => "CDataTable";

        public override string Describe =>
            "CDataTable v" + Version + ": base=" + Base + ", " + Fields.Count + " field(s)";

        public static DataTableDoc Parse(byte[] data)
        {
            var reader = new ArchiveReader(data);
            var doc = new DataTableDoc { Version = reader.U16("table version") };
            if (doc.Version != CurrentVersion)
                throw new DocFormatException(0, "table version", "expected 3, found " + doc.Version);

            doc.Base = reader.U32("table field base");
            uint count = reader.U32("table field count");
            if (count > 65536)
                throw new DocFormatException(reader.Pos - 4, "table field count", "implausible " + count);
            for (uint i = 0; i < count; i++)
            {
                var field = new DataTableField { Id = reader.U32("table field[" + i + "] id") };
                field.Name = TableString(reader, "table field[" + i + "] name");
                field.Type = reader.U32("table field[" + i + "] type");
                field.Indexed = reader.U8("table field[" + i + "] indexed");
                field.Size = reader.U32("table field[" + i + "] size");
                field.Flags = reader.U32("table field[" + i + "] flags");
                if (field.Type == 6) field.Extra = reader.U32("table field[" + i + "] extra");
                doc.Fields.Add(field);
            }
            if (!reader.AtEnd)
                throw new DocFormatException(reader.Pos, "table document", reader.Remaining + " trailing byte(s)");
            return doc;
        }

        private static string TableString(ArchiveReader reader, string what)
        {
            int at = reader.Pos;
            string text = reader.CStr(what);
            ushort terminator = reader.U16(what + " terminator");
            if (terminator != 0)
                throw new DocFormatException(at, what, "expected terminator 0, found " + terminator);
            return text;
        }

        public override byte[] ToBytes()
        {
            var writer = new ArchiveWriter();
            writer.U16(Version);
            writer.U32(Base);
            writer.U32((uint)Fields.Count);
            foreach (DataTableField field in Fields)
            {
                writer.U32(field.Id);
                writer.CStr(field.Name);
                writer.U16(0);
                writer.U32(field.Type);
                writer.U8(field.Indexed);
                writer.U32(field.Size);
                writer.U32(field.Flags);
                if (field.Type == 6) writer.U32(field.Extra);
            }
            return writer.ToArray();
        }
    }

    /// <summary>The JSON representation of a file object document.</summary>
    public static class DocJson
    {
        /// <summary>Value of the "format" member of every file-object JSON document.</summary>
        public const string FormatId = "GeoSCADA.FileObject";

        /// <summary>Version of the JSON schema itself.</summary>
        public const int SchemaVersion = 1;

        public static string Serialize(DocFile document, bool indented = true)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            JsonValue root = JsonValue.Object();
            root.Add("format", JsonValue.String(FormatId));
            root.Add("schemaVersion", JsonValue.Number((long)SchemaVersion));
            root.Add("document", JsonMapper.ToJson(document));
            return root.ToJson(indented);
        }

        public static DocFile Deserialize(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            JsonValue root = JsonValue.Parse(json);
            JsonValue format = root["format"];
            if (format == null || format.Kind != JsonKind.String || format.StringValue != FormatId)
                throw new FormatException("not a " + FormatId + " JSON document");
            JsonValue document = root["document"];
            if (document == null) throw new FormatException("the JSON document has no 'document' member");
            return JsonMapper.FromJson<DocFile>(document);
        }
    }
}
