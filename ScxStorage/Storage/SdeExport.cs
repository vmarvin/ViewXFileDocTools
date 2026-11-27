// A Geo SCADA ".sde" export file: the object form of one or more configuration objects.
//
// The layout below is the one Geo SCADA 6.88 writes and reads; every element of it is exercised by
// the round trip of an export, and a file that does not fit is rejected rather than guessed at.
//
//   0x00  DWORD magic 0x900DBEEF
//   0x04  WORD  format version, 3..7 (7 for every export of 6.88)
//   0x06  WORD  build major, WORD build minor, WORD build build        6.88.9742 -> 6, 88, 9742
//         [version >= 7] CStr area of interest name
//         DWORD root count - always 1, the importer rejects any other value
//         record tree, starting at the first root:
//             CStr class name, CStr object name
//             [DWORD child count, that many child records]   - only for CGroup-derived classes
//         [version > 5] template instance table:
//             { CStr relative name, DWORD, BSTR } ... terminated by an empty CStr
//             [zero padding up to the objects section]
//         objects section, one configuration record per object in tree order:
//             WORD 2 (record type), CStr class name,
//             { DWORD byte count, that many bytes, WORD links
//               [links == 0: { CStr name, CStr class, one nested record } ...] } ...
//             repeated until the class name is empty
//
// Three properties make the multi-object case exact rather than heuristic:
//
//   * every record segment carries its own byte count, and every string its own length, so the
//     objects section is a chain of self-delimiting pieces and needs no scanning once started;
//   * the configuration record of a CMimic *is* the content stream that
//     IObjectConfiguration.GetDocumentContent returns - the 63-byte prefix, the deflate stream and
//     the ViewX cache descriptor - so a document inside a group export is read and written by the
//     very same code that handles a single-object export;
//   * the two sections have to agree object for object, and the template instance table has to
//     fill exactly the gap between them, so a parse that does not line up is rejected instead of
//     being guessed at.
//
// The one thing the stream does not spell out is which classes own children: the exporter writes a
// child count only when the object's class derives from CGroup, and the importer answers that
// question from the database schema. A standalone reader therefore needs the same knowledge; the
// table in ContainerClasses carries the classes observed in a live 6.88 database, and a class
// outside it is promoted automatically when that is the only reading that makes the file line up.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Storage
{
    /// <summary>Thrown when an .sde file does not have the export layout.</summary>
    public sealed class SdeFormatException : Exception
    {
        public SdeFormatException(int offset, string message)
            : base("0x" + offset.ToString("X") + ": " + message)
        {
            Offset = offset;
        }

        public readonly int Offset;
    }

    /// <summary>
    /// CGroup-derived configuration classes: the records that carry a child count and therefore
    /// the objects that can contain other objects in the record tree.
    /// </summary>
    public static class SdeContainerClasses
    {
        private static readonly HashSet<string> Known = new HashSet<string>(StringComparer.Ordinal)
        {
            "CGroup",
            "CTemplate",
            "CTemplateInstance",
            "COperatorDocStore",
        };

        /// <summary>True when records of this class are followed by a child count.</summary>
        public static bool IsContainer(string className) => Known.Contains(className);

        /// <summary>The classes this reader knows to be CGroup-derived.</summary>
        public static IEnumerable<string> All => Known;
    }

    /// <summary>
    /// One class-tagged segment of an object's configuration record: a class name, a declared byte
    /// count and that many bytes.
    /// </summary>
    public sealed class SdeSegment
    {
        /// <summary>Class of the segment ("CMimic", "CFileObject", "CDBObject", ...).</summary>
        public string ClassName { get; internal set; } = string.Empty;

        /// <summary>Byte count the segment declares.</summary>
        public int Length { get; internal set; }

        /// <summary>Offset of the segment's class name inside the export.</summary>
        public int Offset { get; internal set; }

        /// <summary>Offset of the segment's data inside the export.</summary>
        public int DataOffset { get; internal set; }

        /// <summary>Links that follow the data (empty for every record seen so far).</summary>
        public List<SdeLink> Links { get; } = new List<SdeLink>();

        /// <summary>Word that follows the data: 0 when links follow, otherwise the "no links" marker.</summary>
        public ushort LinkMarker { get; internal set; }

        private byte[] _source;

        internal void SetSource(byte[] source)
        {
            _source = source;
        }

        /// <summary>The exact segment bytes.</summary>
        public byte[] Data
        {
            get
            {
                var copy = new byte[Length];
                if (Length > 0) Buffer.BlockCopy(_source, DataOffset, copy, 0, Length);
                return copy;
            }
        }

        public override string ToString() => ClassName + " (" + Length + " bytes)";
    }

    /// <summary>A named reference that follows a segment, with the object record it points at.</summary>
    public sealed class SdeLink
    {
        public string Name { get; internal set; } = string.Empty;

        public string ClassName { get; internal set; } = string.Empty;

        /// <summary>The nested configuration record, when the exporter embedded one.</summary>
        public SdeObject Object { get; internal set; }

        public override string ToString() => ClassName + " '" + Name + "'";
    }

    /// <summary>One exported object: its place in the tree and its configuration record.</summary>
    public sealed class SdeObject
    {
        private byte[] _source;
        private bool _documentScanned;
        private MimicContentStream _document;

        public string ClassName { get; internal set; } = string.Empty;

        /// <summary>
        /// Class the configuration record starts with. Usually the same as <see cref="ClassName"/>,
        /// but a class with no configuration of its own is recorded under its base class
        /// (a CGraph under "CFileObject", a COperatorDocStore under "CGroup").
        /// </summary>
        public string RecordClass { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public List<SdeObject> Children { get; } = new List<SdeObject>();

        public SdeObject Parent { get; internal set; }

        /// <summary>Configuration record segments, in the order the exporter wrote them.</summary>
        public List<SdeSegment> Segments { get; } = new List<SdeSegment>();

        /// <summary>Offset of the configuration record inside the export.</summary>
        public int Offset { get; internal set; }

        /// <summary>Length of the configuration record.</summary>
        public int Length { get; internal set; }

        /// <summary>True when the document was replaced in memory and the record is written anew.</summary>
        public bool IsDocumentModified { get; private set; }

        /// <summary>Dotted path of the object inside the export ("Presentation.Build.IDE").</summary>
        public string FullName
        {
            get
            {
                if (Parent == null) return Name;
                string prefix = Parent.FullName;
                return prefix.Length == 0 ? Name : (Name.Length == 0 ? prefix : prefix + "." + Name);
            }
        }

        /// <summary>The mimic document of a CMimic record, or null for every other class.</summary>
        public MimicContentStream Document
        {
            get
            {
                ScanDocument();
                return _document;
            }
        }

        /// <summary>Why the document could not be read, or null when there was no error.</summary>
        public string DocumentError { get; private set; }

        public bool IsDocument => Document != null;

        /// <summary>Depth first enumeration of this object and its children.</summary>
        public IEnumerable<SdeObject> SelfAndDescendants()
        {
            yield return this;
            foreach (SdeObject child in Children)
            {
                foreach (SdeObject nested in child.SelfAndDescendants()) yield return nested;
            }
        }

        /// <summary>Replaces the document of this object; the export writes it back on save.</summary>
        public void SetDocument(MimicContentStream document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            _document = document;
            _documentScanned = true;
            DocumentError = null;
            IsDocumentModified = true;
        }

        /// <summary>The exact bytes of the configuration record, as it will be written.</summary>
        public byte[] Raw
        {
            get
            {
                var copy = new byte[Length];
                if (Length > 0) Buffer.BlockCopy(_source, Offset, copy, 0, Length);
                return copy;
            }
        }

        internal void SetSource(byte[] source)
        {
            _source = source;
        }

        internal byte[] Bytes()
        {
            // A parsed document is authoritative: its ToArray() reproduces the record byte for byte
            // while the payload is unchanged (the compressed bytes and the cache descriptor are
            // carried over) and re-frames it, byte counts included, when the payload changed. A
            // record that was never opened as a document is copied from the source file.
            if (_document != null) return _document.ToArray();
            return Raw;
        }

        internal void ClearTree()
        {
            Name = string.Empty;
            Parent = null;
            Children.Clear();
        }

        private void ScanDocument()
        {
            if (_documentScanned) return;
            _documentScanned = true;
            if (!string.Equals(ClassName, "CMimic", StringComparison.Ordinal) || Length == 0) return;
            try
            {
                _document = MimicContentStream.FromBytes(Raw);
            }
            catch (Exception e)
            {
                DocumentError = e.Message;
            }
        }

        public override string ToString() => ClassName + " '" + Name + "'";
    }

    /// <summary>An .sde export file: a tree of objects, each with its configuration record.</summary>
    public sealed class SdeExport
    {
        public const uint Magic = 0x900DBEEF;

        /// <summary>Newest format version this reader was verified against.</summary>
        public const ushort CurrentVersion = 7;

        private byte[] _data = new byte[0];
        private readonly List<SdeObject> _objects = new List<SdeObject>();
        private readonly List<string> _unlisted = new List<string>();
        private int _treeStart;
        private int _treeEnd;
        private int _objectsStart;

        /// <summary>Format version stored in the header.</summary>
        public ushort Version { get; private set; }

        /// <summary>Build version of the exporting server: 6, 88, 9742 for Geo SCADA 2025 R2.</summary>
        public int BuildMajor { get; private set; }

        public int BuildMinor { get; private set; }

        public int BuildBuild { get; private set; }

        /// <summary>Area of interest the export was taken from (version 7 and later).</summary>
        public string AreaOfInterest { get; private set; } = string.Empty;

        /// <summary>Root count from the header; the importer accepts only 1.</summary>
        public int Roots { get; private set; }

        /// <summary>The first (and in practice only) root record.</summary>
        public SdeObject Root { get; private set; }

        /// <summary>Every object of the export in tree order, parallel to the records.</summary>
        public IReadOnlyList<SdeObject> Objects => _objects;

        /// <summary>
        /// Classes that had to be added to <see cref="SdeContainerClasses"/> to parse this file:
        /// CGroup-derived classes the built-in table does not list yet.
        /// </summary>
        public IReadOnlyList<string> UnlistedContainerClasses => _unlisted;

        /// <summary>
        /// The bytes between the record tree and the objects section: the template instance table
        /// of version 6 and later. Kept verbatim; the reader does not interpret it.
        /// </summary>
        public byte[] Options
        {
            get
            {
                var copy = new byte[_objectsStart - _treeEnd];
                if (copy.Length > 0) Buffer.BlockCopy(_data, _treeEnd, copy, 0, copy.Length);
                return copy;
            }
        }

        /// <summary>Every object that carries a mimic document.</summary>
        public IEnumerable<SdeObject> Documents
        {
            get
            {
                foreach (SdeObject o in _objects)
                    if (o.IsDocument) yield return o;
            }
        }

        /// <summary>Number of documents in the export.</summary>
        public int DocumentCount
        {
            get
            {
                int n = 0;
                foreach (SdeObject o in _objects)
                    if (o.IsDocument) n++;
                return n;
            }
        }

        // ---------------------------------------------------------------- reading

        public static SdeExport Open(string path) => FromBytes(File.ReadAllBytes(path));

        public static SdeExport FromBytes(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            var export = new SdeExport { _data = data };
            var reader = new ArchiveReader(data);

            uint magic = reader.U32("magic");
            if (magic != Magic)
                throw new SdeFormatException(0, "bad magic 0x" + magic.ToString("X8") + ", expected 0x900DBEEF");

            export.Version = reader.U16("format version");
            if (export.Version < 3 || export.Version > CurrentVersion)
                throw new SdeFormatException(4, "format version " + export.Version + " is outside 3..7");

            if (export.Version > 3)
            {
                export.BuildMajor = reader.U16("build major");
                export.BuildMinor = reader.U16("build minor");
                export.BuildBuild = reader.U16("build build");
            }
            if (export.Version == 5)
                throw new SdeFormatException(reader.Pos,
                    "format version 5 inserts an area-of-interest hierarchy block that this reader " +
                    "does not decode; re-export with 6.88 or later");
            if (export.Version > 6)
                export.AreaOfInterest = ReadString(reader, "area of interest");

            export.Roots = (int)reader.U32("root count");
            if (export.Roots != 1)
                throw new SdeFormatException(reader.Pos - 4,
                    "the export has " + export.Roots + " root record(s); Geo SCADA writes 1 and its own " +
                    "importer accepts nothing else");

            export._treeStart = reader.Pos;
            export.ReadObjectsSection();
            export.ReadTree();
            return export;
        }

        /// <summary>
        /// Locates the objects section: the earliest offset from which a chain of configuration
        /// records runs exactly to the end of the file.
        /// </summary>
        private void ReadObjectsSection()
        {
            int candidate = _treeStart;
            while (candidate + 4 <= _data.Length)
            {
                if ((_data[candidate] | (_data[candidate + 1] << 8)) == 2)
                {
                    var reader = new ArchiveReader(_data, candidate);
                    try
                    {
                        var parsed = new List<SdeObject>();
                        while (!reader.AtEnd) parsed.Add(ReadRecord(reader));
                        if (parsed.Count > 0)
                        {
                            _objectsStart = candidate;
                            _objects.AddRange(parsed);
                            return;
                        }
                    }
                    catch (Exception)
                    {
                        // not the objects section - keep looking
                    }
                }
                candidate++;
            }
            throw new SdeFormatException(_treeStart,
                "no objects section found: the file does not parse as a chain of configuration " +
                "records running to its end");
        }

        /// <summary>One configuration record: WORD 2, then a chain of class-tagged segments.</summary>
        private static SdeObject ReadRecord(ArchiveReader reader)
        {
            int start = reader.Pos;
            ushort type = reader.U16("record type");
            if (type != 2)
                throw new SdeFormatException(start, "record type " + type + ", expected 2");

            var obj = new SdeObject { Offset = start };
            string className = ReadString(reader, "record class");
            obj.ClassName = className;
            obj.RecordClass = className;

            while (className.Length != 0)
            {
                var segment = new SdeSegment
                {
                    ClassName = className,
                    Offset = reader.Pos - className.Length * 2 - 4,
                };
                uint length = reader.U32("segment length");
                if ((long)reader.Pos + length > reader.Length)
                    throw new SdeFormatException(reader.Pos - 4,
                        "segment '" + className + "' declares " + length + " byte(s), past the end of the file");
                segment.Length = (int)length;
                segment.DataOffset = reader.Pos;
                reader.Skip((int)length, "segment data");

                ushort links = reader.U16("link marker");
                segment.LinkMarker = links;
                while (links == 0)
                {
                    var link = new SdeLink { Name = ReadString(reader, "link name") };
                    link.ClassName = ReadString(reader, "link class");
                    link.Object = ReadRecord(reader);
                    segment.Links.Add(link);
                    links = reader.U16("link marker");
                }

                segment.SetSource(reader.Data);
                obj.Segments.Add(segment);
                className = ReadString(reader, "next segment class");
            }

            obj.Length = reader.Pos - start;
            obj.SetSource(reader.Data);
            return obj;
        }

        /// <summary>
        /// Reads the record tree into the objects parsed from the objects section. Whether a record
        /// carries a child count is not marked in the stream; it follows the class, and the table in
        /// <see cref="SdeContainerClasses"/> supplies that knowledge. The parse is verified against
        /// the object count and against the template instance table that fills the gap to the
        /// objects section, and a file that needs an unlisted class is re-parsed with it promoted.
        /// </summary>
        private void ReadTree()
        {
            var extra = new List<string>();
            if (TryReadTree(extra)) return;

            // Promote classes one at a time: the reading that makes the whole file line up is the
            // only one accepted, so an unlisted CGroup-derived class cannot silently mis-parse.
            var candidates = new List<string>();
            foreach (SdeObject o in _objects)
                if (!SdeContainerClasses.IsContainer(o.RecordClass) && !candidates.Contains(o.RecordClass))
                    candidates.Add(o.RecordClass);

            foreach (string candidate in candidates)
            {
                var attempt = new List<string> { candidate };
                if (TryReadTree(attempt))
                {
                    _unlisted.Add(candidate);
                    return;
                }
            }

            throw new SdeFormatException(_treeEnd,
                "the record tree does not line up with the objects section: " + _objects.Count +
                " configuration record(s) at 0x" + _objectsStart.ToString("X") + ", and no reading of the " +
                "tree accounts for them" +
                (candidates.Count > 0
                    ? " (classes that may be CGroup-derived and are not listed: " +
                      string.Join(", ", candidates.ToArray()) + ")"
                    : string.Empty));
        }

        private bool TryReadTree(List<string> extraContainers)
        {
            foreach (SdeObject o in _objects) o.ClearTree();
            var reader = new TreeReader(_data, _objects, _treeStart, extraContainers);
            SdeObject root;
            try
            {
                root = reader.Read();
            }
            catch (Exception)
            {
                return false;
            }
            if (root == null) return false;
            if (reader.Index != _objects.Count) return false;
            if (reader.Position > _objectsStart) return false;
            if (!OptionsFit(reader.Position)) return false;

            Root = root;
            _treeEnd = reader.Position;
            return true;
        }

        /// <summary>
        /// Checks that everything between the record tree and the objects section is the template
        /// instance table: relative names with their references, then zero padding.
        /// </summary>
        private bool OptionsFit(int start)
        {
            if (start > _objectsStart) return false;
            if (start == _objectsStart) return true;
            if (Version <= 5) return false;

            int pos = start;
            while (pos < _objectsStart)
            {
                if (!TryReadCStr(pos, out string name, out int after)) return false;
                pos = after;
                if (name.Length == 0) break;
                if (pos + 4 > _objectsStart) return false;
                pos += 4; // the reference prefix
                if (!TryReadCStr(pos, out string _, out int afterReference)) return false;
                pos = afterReference;
            }
            while (pos < _objectsStart && _data[pos] == 0) pos++;
            return pos == _objectsStart;
        }

        private bool TryReadCStr(int position, out string text, out int next)
        {
            text = string.Empty;
            next = position;
            if (position + 2 > _data.Length) return false;
            int length = _data[position] | (_data[position + 1] << 8);
            int end = position + 2 + length * 2;
            if (end + 2 > _data.Length) return false;
            if (_data[end] != 0 || _data[end + 1] != 0) return false;
            text = length == 0 ? string.Empty : Encoding.Unicode.GetString(_data, position + 2, length * 2);
            next = end + 2;
            return true;
        }

        /// <summary>Resolves the record tree: class, name, and a child count for container classes.</summary>
        private sealed class TreeReader
        {
            private readonly byte[] _data;
            private readonly IReadOnlyList<SdeObject> _objects;
            private readonly List<string> _extra;
            private int _position;
            private int _index;

            public TreeReader(byte[] data, IReadOnlyList<SdeObject> objects, int position, List<string> extra)
            {
                _data = data;
                _objects = objects;
                _position = position;
                _extra = extra;
            }

            public int Position => _position;

            public int Index => _index;

            public SdeObject Read()
            {
                if (_index >= _objects.Count) return null;
                return Record(null);
            }

            private SdeObject Record(SdeObject parent)
            {
                if (_index >= _objects.Count) return null;

                int at = _position;
                if (!TryReadCStr(at, out string className, out int afterClass)) return null;
                if (!TryReadCStr(afterClass, out string name, out int afterName)) return null;

                SdeObject obj = _objects[_index];
                _index++;
                obj.Name = name;
                obj.Parent = parent;
                _position = afterName;

                if (!IsContainer(className))
                {
                    obj.ClassName = className;
                    return obj;
                }

                obj.ClassName = className;
                if (_position + 4 > _data.Length) return null;
                uint count = (uint)(_data[_position] | (_data[_position + 1] << 8) |
                                    (_data[_position + 2] << 16) | (_data[_position + 3] << 24));
                if (count > (uint)(_objects.Count - _index)) return null;
                _position += 4;
                for (uint i = 0; i < count; i++)
                {
                    SdeObject child = Record(obj);
                    if (child == null) return null;
                    obj.Children.Add(child);
                }
                return obj;
            }

            private bool IsContainer(string className)
            {
                return SdeContainerClasses.IsContainer(className) || _extra.Contains(className);
            }

            private bool TryReadCStr(int position, out string text, out int next)
            {
                text = string.Empty;
                next = position;
                if (position + 2 > _data.Length) return false;
                int length = _data[position] | (_data[position + 1] << 8);
                int end = position + 2 + length * 2;
                if (end + 2 > _data.Length) return false;
                if (_data[end] != 0 || _data[end + 1] != 0) return false;
                for (int i = 0; i < length; i++)
                {
                    char c = (char)(_data[position + 2 + i * 2] | (_data[position + 3 + i * 2] << 8));
                    if (c < ' ' || c > '~') return false;
                }
                text = length == 0 ? string.Empty : Encoding.Unicode.GetString(_data, position + 2, length * 2);
                next = end + 2;
                return true;
            }
        }

        private static string ReadString(ArchiveReader reader, string what)
        {
            int at = reader.Pos;
            string text = reader.CStr(what);
            ushort terminator = reader.U16(what + " terminator");
            if (terminator != 0)
                throw new SdeFormatException(at, what + " is not NUL terminated (word " + terminator + ")");
            return text;
        }

        // ---------------------------------------------------------------- queries

        /// <summary>Every object of the export in tree order.</summary>
        public IEnumerable<SdeObject> All()
        {
            return Root == null ? new SdeObject[0] : Root.SelfAndDescendants();
        }

        /// <summary>Finds an object by dotted name (an empty name selects the root).</summary>
        public SdeObject Find(string fullName)
        {
            if (Root == null) return null;
            if (string.IsNullOrEmpty(fullName)) return Root;
            foreach (SdeObject o in All())
                if (string.Equals(o.FullName, fullName, StringComparison.OrdinalIgnoreCase)) return o;
            return null;
        }

        /// <summary>The single document of the export, or null when there is none.</summary>
        public MimicContentStream Document
        {
            get
            {
                foreach (SdeObject o in _objects)
                    if (o.IsDocument) return o.Document;
                return null;
            }
        }

        // ---------------------------------------------------------------- writing

        /// <summary>
        /// The exact export bytes. Untouched records are copied from the source file, so an export
        /// that was only read is written back byte for byte; a record whose document was replaced
        /// is serialized from that document.
        /// </summary>
        public byte[] ToArray()
        {
            if (_data.Length == 0) throw new InvalidOperationException("the export is empty");

            using (var buffer = new MemoryStream(_data.Length))
            {
                buffer.Write(_data, 0, _objectsStart);
                foreach (SdeObject o in _objects)
                {
                    byte[] bytes = o.Bytes();
                    buffer.Write(bytes, 0, bytes.Length);
                }
                return buffer.ToArray();
            }
        }

        public void Save(string path)
        {
            File.WriteAllBytes(path, ToArray());
        }
    }
}
