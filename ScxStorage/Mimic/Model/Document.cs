// The document: CMimicDoc, its parameter section
// (CDataGroupParam/CDataItemParam), the CDrwImage layer container and the optional script
// section (CScriptConfiguration).
using System;
using System.Collections.Generic;
using ScxStorage.Json;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Mimic
{
    /// <summary>
    /// CDataItemParam:
    /// DWORD id, CStringW name, GUID, VARIANT value, BYTE hasChildren, DWORD parentId,
    /// [hasChildren != 0] two GUIDs. Version 5 documents carry a legacy WORD + CStringW pair
    /// before the value.
    /// </summary>
    public sealed class Parameter
    {
        public uint Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public Guid Guid { get; set; }

        /// <summary>Two legacy bytes read only by version 5 parameter sections.</summary>
        public byte[] LegacyWord { get; set; }

        /// <summary>Legacy string read only by version 5 parameter sections.</summary>
        public string LegacyValue { get; set; }

        public Variant Value { get; set; } = new Variant();

        public byte HasChildren { get; set; }

        /// <summary>Parent parameter id; 0xFFFFFFFF means "none".</summary>
        public uint ParentId { get; set; } = 0xFFFFFFFF;

        public Guid ChildGuid0 { get; set; }

        public Guid ChildGuid1 { get; set; }

        internal static Parameter Read(ArchiveReader reader, ushort version)
        {
            var parameter = new Parameter
            {
                Id = reader.U32("param id"),
                Name = reader.WStr("param name"),
                Guid = reader.Guid("param guid"),
            };

            if (version < 6)
            {
                parameter.LegacyWord = reader.Raw(2, "param legacy word");
                parameter.LegacyValue = reader.WStr("param legacy value");
            }

            parameter.Value = Variant.Read(reader, "param value");

            if (version > 5)
            {
                parameter.HasChildren = reader.U8("param hasChildren");
                parameter.ParentId = reader.U32("param parentId");
                if (parameter.HasChildren != 0)
                {
                    parameter.ChildGuid0 = reader.Guid("param child guid 0");
                    parameter.ChildGuid1 = reader.Guid("param child guid 1");
                }
            }
            return parameter;
        }

        internal void Write(ArchiveWriter writer, ushort version)
        {
            writer.U32(Id);
            writer.WStr(Name);
            writer.Guid(Guid);
            if (version < 6)
            {
                writer.Raw(LegacyWord ?? new byte[2]);
                writer.WStr(LegacyValue ?? string.Empty);
            }
            Value.Write(writer);
            if (version > 5)
            {
                writer.U8(HasChildren);
                writer.U32(ParentId);
                if (HasChildren != 0)
                {
                    writer.Guid(ChildGuid0);
                    writer.Guid(ChildGuid1);
                }
            }
        }

        public override string ToString() => Name + " = " + Value.Value;
    }

    /// <summary>
    /// CDataGroupParam: WORD version (5 or 6), DWORD count,
    /// count parameters.
    /// </summary>
    public sealed class ParameterCollection
    {
        public ushort Version { get; set; } = 6;

        public List<Parameter> Items { get; } = new List<Parameter>();

        public Parameter this[string name]
        {
            get
            {
                foreach (Parameter parameter in Items)
                    if (string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase)) return parameter;
                return null;
            }
        }

        internal static ParameterCollection Read(ArchiveReader reader)
        {
            var collection = new ParameterCollection { Version = reader.U16("params version") };
            if (collection.Version != 5 && collection.Version != 6)
                throw reader.Fail("params.version", "CDataGroup accepts versions 5..6, found " + collection.Version);

            uint count = reader.U32("params count");
            if (count > 1u << 20) throw reader.Fail("params.count", "implausible parameter count " + count);
            for (uint i = 0; i < count; i++) collection.Items.Add(Parameter.Read(reader, collection.Version));
            return collection;
        }

        internal void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.U32((uint)Items.Count);
            foreach (Parameter parameter in Items) parameter.Write(writer, Version);
        }
    }

    /// <summary>One SerializeTag entry: 0xDEADBEEF, byte length, four bytes, text, 0xCABBA6E5.</summary>
    public sealed class ScriptTag
    {
        public const uint StartMarker = 0xDEADBEEF;
        public const uint EndMarker = 0xCABBA6E5;

        /// <summary>The four bytes the store branch writes as a DWORD 0.</summary>
        public uint Pad { get; set; }

        /// <summary>UTF-16 text bytes.</summary>
        public byte[] Data { get; set; } = new byte[0];

        internal static ScriptTag Read(ArchiveReader reader)
        {
            uint start = reader.U32("script tag start");
            if (start != StartMarker)
                throw reader.Fail("script.tag.start",
                    "expected 0x" + StartMarker.ToString("X8") + ", found 0x" + start.ToString("X8"));
            uint length = reader.U32("script tag byte length");
            if (length > 1u << 20) throw reader.Fail("script.tag.byteLen", "implausible tag length " + length);
            var tag = new ScriptTag { Pad = reader.U32("script tag pad"), Data = reader.Raw((int)length, "script tag text") };
            uint end = reader.U32("script tag end");
            if (end != EndMarker)
                throw reader.Fail("script.tag.end",
                    "expected 0x" + EndMarker.ToString("X8") + ", found 0x" + end.ToString("X8"));
            return tag;
        }

        internal void Write(ArchiveWriter writer)
        {
            writer.U32(StartMarker);
            writer.U32((uint)Data.Length);
            writer.U32(Pad);
            writer.Raw(Data);
            writer.U32(EndMarker);
        }
    }

    /// <summary>One entry of the trailing script record vector: three DWORDs and a byte.</summary>
    public sealed class ScriptRecord
    {
        public uint A { get; set; }

        public uint B { get; set; }

        public uint C { get; set; }

        public byte D { get; set; }
    }

    /// <summary>
    /// CScriptConfiguration: WORD version (1..3), GUID engine,
    /// CStringW text, [version &gt; 1] tags, [version &gt; 2] records.
    /// </summary>
    public sealed class ScriptConfiguration
    {
        public ushort Version { get; set; } = 3;

        public Guid Engine { get; set; }

        public string Text { get; set; } = string.Empty;

        public List<ScriptTag> Tags { get; } = new List<ScriptTag>();

        public List<ScriptRecord> Records { get; } = new List<ScriptRecord>();

        internal static ScriptConfiguration Read(ArchiveReader reader)
        {
            var script = new ScriptConfiguration { Version = reader.U16("script version") };
            if (script.Version < 1 || script.Version > 3)
                throw reader.Fail("script.version", "CScriptConfiguration accepts versions 1..3, found " + script.Version);

            script.Engine = reader.Guid("script engine");
            script.Text = reader.WStr("script text");

            if (script.Version > 1)
            {
                uint tags = reader.U32("script tag count");
                if (tags > 1u << 20) throw reader.Fail("script.tagCount", "implausible tag count " + tags);
                for (uint i = 0; i < tags; i++) script.Tags.Add(ScriptTag.Read(reader));
            }

            if (script.Version > 2)
            {
                uint records = reader.U32("script item count");
                if (records > 1u << 20) throw reader.Fail("script.itemCount", "implausible item count " + records);
                for (uint i = 0; i < records; i++)
                {
                    script.Records.Add(new ScriptRecord
                    {
                        A = reader.U32("script item a"),
                        B = reader.U32("script item b"),
                        C = reader.U32("script item c"),
                        D = reader.U8("script item d"),
                    });
                }
            }
            return script;
        }

        internal void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.Guid(Engine);
            writer.WStr(Text);
            if (Version > 1)
            {
                writer.U32((uint)Tags.Count);
                foreach (ScriptTag tag in Tags) tag.Write(writer);
            }
            if (Version > 2)
            {
                writer.U32((uint)Records.Count);
                foreach (ScriptRecord record in Records)
                {
                    writer.U32(record.A);
                    writer.U32(record.B);
                    writer.U32(record.C);
                    writer.U8(record.D);
                }
            }
        }
    }

    /// <summary>
    /// CDrwImage: WORD 10, WORD layer count,
    /// layer count x (layer, BYTE active), WORD view count, views,
    /// DWORD +0xE8, DWORD +0xEC, QWORD +0xD8, QWORD +0xE0, DWORD +0xFC, BYTE +0xF0,
    /// DWORD +0xF4, DWORD +0xF8.
    /// </summary>
    public sealed class ImageSection
    {
        public const ushort CurrentVersion = 10;

        public ushort Version { get; set; } = CurrentVersion;

        public List<DrawGroup> Layers { get; } = new List<DrawGroup>();

        /// <summary>Number of CDrwView entries; the view serializer is not reconstructed, so a
        /// non-zero value is rejected instead of being guessed.</summary>
        public ushort ViewCount { get; set; }

        public uint E8 { get; set; }

        public uint EC { get; set; }

        public ulong D8 { get; set; }

        public ulong E0 { get; set; }

        public uint FC { get; set; }

        public byte F0 { get; set; }

        public uint F4 { get; set; }

        public uint F8 { get; set; }

        internal static ImageSection Read(ArchiveReader reader)
        {
            var image = new ImageSection { Version = reader.U16("image version") };
            if (image.Version != CurrentVersion)
                throw reader.Fail("CDrwImage", "version " + image.Version +
                    "; the writer always emits 10 and the older layouts differ");

            ushort layerCount = reader.U16("image layer count");
            if (layerCount > 4096) throw reader.Fail("CDrwImage", "implausible layer count " + layerCount);
            for (int i = 0; i < layerCount; i++)
            {
                DrawGroup layer = DrawObjectFactory.ReadLayer(reader);
                layer.ImageActive = reader.U8("image layer active flag");
                image.Layers.Add(layer);
            }

            image.ViewCount = reader.U16("image view count");
            if (image.ViewCount != 0)
                throw reader.Fail("CDrwImage.view", image.ViewCount +
                    " view(s): the CDrwView serializer behind the view list is not reconstructed");

            image.E8 = reader.U32("image +0xE8");
            image.EC = reader.U32("image +0xEC");
            image.D8 = reader.U64("image +0xD8");
            image.E0 = reader.U64("image +0xE0");
            image.FC = reader.U32("image +0xFC");
            image.F0 = reader.U8("image +0xF0");
            image.F4 = reader.U32("image +0xF4");
            image.F8 = reader.U32("image +0xF8");
            return image;
        }

        internal void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.U16((ushort)Layers.Count);
            foreach (DrawGroup layer in Layers)
            {
                layer.WriteRecord(writer);
                writer.U8(layer.ImageActive.GetValueOrDefault());
            }
            writer.U16(ViewCount);
            if (ViewCount != 0)
                throw new InvalidOperationException("CDrwImage views are not reconstructed; ViewCount must be 0");
            writer.U32(E8);
            writer.U32(EC);
            writer.U64(D8);
            writer.U64(E0);
            writer.U32(FC);
            writer.U8(F0);
            writer.U32(F4);
            writer.U32(F8);
        }
    }

    /// <summary>
    /// A whole mimic document - CMimicDoc, store branch:
    /// WORD version (0x35..0x3B), 5 GUIDs, DWORD +0x388, [version &gt; 0x39] BYTE +0x38c,
    /// CDataGroupParam, CDrwImage, BYTE script present + CScriptConfiguration,
    /// [version &gt; 0x3A] BYTE +0x6c0.
    /// </summary>
    public sealed class MimicDocument
    {
        public const ushort MinVersion = 0x35;
        public const ushort MaxVersion = 0x3B;

        public ushort Version { get; set; } = MaxVersion;

        public Guid[] Ids { get; set; } = new Guid[5];

        public uint Flags { get; set; }

        public byte Flags2 { get; set; }

        public ParameterCollection Parameters { get; set; } = new ParameterCollection();

        public ImageSection Image { get; set; } = new ImageSection();

        /// <summary>Script section; null when the document has none.</summary>
        public ScriptConfiguration Script { get; set; }

        /// <summary>The byte after the script section (document versions above 0x3A).</summary>
        public byte? TailByte { get; set; }

        /// <summary>Top-level layers, in stream order.</summary>
        [JsonIgnore]
        public IList<DrawGroup> Layers => Image.Layers;

        /// <summary>Every object of every layer, depth first.</summary>
        public IEnumerable<DrawObject> AllObjects()
        {
            foreach (DrawGroup layer in Image.Layers)
            {
                foreach (DrawObject o in layer.SelfAndDescendants()) yield return o;
            }
        }

        [JsonIgnore]
        public int ObjectCount
        {
            get
            {
                int count = 0;
                foreach (DrawObject unused in AllObjects()) count++;
                return count;
            }
        }

        public static MimicDocument Parse(byte[] payload)
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));
            var reader = new ArchiveReader(payload);
            var document = new MimicDocument { Version = reader.U16("document version") };
            if (document.Version < MinVersion || document.Version > MaxVersion)
                throw reader.Fail("document version",
                    "unsupported 0x" + document.Version.ToString("X4") + " (supported 0x35..0x3B)");

            for (int i = 0; i < 5; i++) document.Ids[i] = reader.Guid("document guid");
            document.Flags = reader.U32("document flags");
            if (document.Version > 0x39) document.Flags2 = reader.U8("document flags 2");

            document.Parameters = ParameterCollection.Read(reader);
            document.Image = ImageSection.Read(reader);

            byte scriptFlag = reader.U8("script flag");
            if (scriptFlag != 0)
            {
                if (scriptFlag != 1)
                    throw reader.Fail("script flag", "unexpected value " + scriptFlag);
                document.Script = ScriptConfiguration.Read(reader);
            }

            if (document.Version > 0x3A) document.TailByte = reader.U8("document tail byte");

            if (!reader.AtEnd)
                throw reader.Fail("document end", reader.Remaining + " byte(s) left after the last section");
            return document;
        }

        /// <summary>Rebuilds the document payload byte for byte.</summary>
        public byte[] ToArray()
        {
            var writer = new ArchiveWriter();
            writer.U16(Version);
            for (int i = 0; i < 5; i++) writer.Guid(Ids[i]);
            writer.U32(Flags);
            if (Version > 0x39) writer.U8(Flags2);

            Parameters.Write(writer);
            Image.Write(writer);

            writer.U8(Script == null ? (byte)0 : (byte)1);
            if (Script != null) Script.Write(writer);

            if (Version > 0x3A) writer.U8(TailByte.GetValueOrDefault());
            return writer.ToArray();
        }

        /// <summary>Parses and immediately serializes again, returning the original bytes.</summary>
        public static byte[] RoundTrip(byte[] payload) => Parse(payload).ToArray();
    }
}

