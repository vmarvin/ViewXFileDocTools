// Bodies of the CDBArchive documents: structured text, function block diagram, schedule and
// XY plot. Each one is the document content ViewX stores for the DB object; the CDBArchive tail
// (CDBObject / CLogicCore / CLogicDebug sections) is server metadata kept verbatim by the
// container.
using System;
using System.Collections.Generic;
using System.Text;
using ScxStorage.Graph;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Docs
{
    /// <summary>One run of a structured text source: plain text or a tag reference.</summary>
    public abstract class LogicTextRun
    {
    }

    public sealed class LogicTextRunText : LogicTextRun
    {
        public string Text { get; set; } = string.Empty;
    }

    public sealed class LogicTextRunTag : LogicTextRun
    {
        public string Reference { get; set; } = string.Empty;
    }

    /// <summary>
    /// Structured Text program body (CLogicST):
    /// WORD 1, DWORD character count, UTF-16 content with embedded SerializeTag references,
    /// WORD 0.
    /// </summary>
    public sealed class LogicStDocBody : IDocBody
    {
        public ushort Version { get; set; } = 1;

        /// <summary>Character count as stored (content bytes / 2, tags included).</summary>
        public uint CharCount { get; set; }

        public List<LogicTextRun> Runs { get; } = new List<LogicTextRun>();

        public ushort Terminator { get; set; }

        public static LogicStDocBody Parse(byte[] body)
        {
            var reader = new ArchiveReader(body);
            var doc = new LogicStDocBody { Version = reader.U16("st version") };
            if (doc.Version != 1)
                throw new DocFormatException(0, "st version", "expected 1, found " + doc.Version);

            doc.CharCount = reader.U32("st character count");
            int contentBytes = checked((int)doc.CharCount * 2);
            if (contentBytes > reader.Remaining)
                throw new DocFormatException(reader.Pos - 4, "st character count",
                    "declared " + doc.CharCount + " chars, only " + (reader.Remaining / 2) + " available");
            byte[] content = reader.Raw(contentBytes, "st text");
            doc.Terminator = reader.U16("st terminator");
            if (!reader.AtEnd)
                throw new DocFormatException(reader.Pos, "st body", reader.Remaining + " trailing byte(s)");
            doc.SplitRuns(content);
            return doc;
        }

        private void SplitRuns(byte[] content)
        {
            var text = new StringBuilder();
            int i = 0;
            while (i < content.Length)
            {
                if (i + 4 <= content.Length && IsTagStart(content, i))
                {
                    if (text.Length > 0)
                    {
                        Runs.Add(new LogicTextRunText { Text = text.ToString() });
                        text.Clear();
                    }
                    var reader = new ArchiveReader(content, i);
                    Runs.Add(new LogicTextRunTag { Reference = reader.Tag("st tag") });
                    i = reader.Pos;
                    continue;
                }

                if (i + 2 > content.Length)
                    throw new DocFormatException(i, "st text", "odd trailing byte");
                text.Append((char)(content[i] | (content[i + 1] << 8)));
                i += 2;
            }
            if (text.Length > 0) Runs.Add(new LogicTextRunText { Text = text.ToString() });
        }

        private static bool IsTagStart(byte[] data, int index) =>
            data[index] == 0xEF && data[index + 1] == 0xBE && data[index + 2] == 0xAD && data[index + 3] == 0xDE;

        public byte[] ToBytes()
        {
            var content = new ArchiveWriter();
            foreach (LogicTextRun run in Runs)
            {
                if (run is LogicTextRunText text) WriteText(content, text.Text);
                else if (run is LogicTextRunTag tag) content.Tag(tag.Reference);
            }
            byte[] bytes = content.ToArray();

            var writer = new ArchiveWriter();
            writer.U16(Version);
            writer.U32((uint)(bytes.Length / 2));
            writer.Raw(bytes);
            writer.U16(Terminator);
            return writer.ToArray();
        }

        private static void WriteText(ArchiveWriter writer, string text)
        {
            text = text ?? string.Empty;
            for (int i = 0; i < text.Length; i++)
            {
                writer.U8((byte)text[i]);
                writer.U8((byte)(text[i] >> 8));
            }
        }

        /// <summary>The source text with tag references inlined.</summary>
        public string PlainText
        {
            get
            {
                var text = new StringBuilder();
                foreach (LogicTextRun run in Runs)
                {
                    if (run is LogicTextRunText part) text.Append(part.Text);
                    else if (run is LogicTextRunTag tag) text.Append(tag.Reference);
                }
                return text.ToString();
            }
        }

        public string Describe
        {
            get
            {
                int tags = 0;
                foreach (LogicTextRun run in Runs) if (run is LogicTextRunTag) tags++;
                return "CLogicST v" + Version + ": " + CharCount + " chars, " +
                       Runs.Count + " run(s), " + tags + " tag(s)";
            }
        }
    }

    /// <summary>One class definition of the FBD payload header.</summary>
    public sealed class LogicClassDef
    {
        public ushort Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public override string ToString() => Id + ":" + Name;
    }

    /// <summary>
    /// Function Block Diagram body (CLogicFBD):
    /// WORD 1, DWORD byte length, binary FBD payload.
    ///
    /// The payload starts with the class table:
    ///   WORD count, count x { WORD id; WORD name length; UTF-16 name; WORD 0 }
    /// followed by the diagram graph (variables, blocks, connections). The class table is decoded;
    /// the graph is preserved verbatim - its layout is a separate reverse-engineering task.
    /// </summary>
    public sealed class LogicFbdDocBody : IDocBody
    {
        public ushort Version { get; set; } = 1;

        public List<LogicClassDef> Classes { get; } = new List<LogicClassDef>();

        /// <summary>Byte length of the decoded class table inside <see cref="Graph"/>.</summary>
        public int ClassTableBytes { get; set; }

        /// <summary>The whole FBD payload: class table followed by the graph.</summary>
        public byte[] Graph { get; set; } = new byte[0];

        public static LogicFbdDocBody Parse(byte[] body)
        {
            var reader = new ArchiveReader(body);
            var doc = new LogicFbdDocBody { Version = reader.U16("fbd version") };
            if (doc.Version != 1)
                throw new DocFormatException(0, "fbd version", "expected 1, found " + doc.Version);

            uint length = reader.U32("fbd payload length");
            if (length > reader.Remaining)
                throw new DocFormatException(reader.Pos - 4, "fbd payload length",
                    "declared " + length + " byte(s), only " + reader.Remaining + " left");
            doc.Graph = reader.Raw((int)length, "fbd payload");
            if (!reader.AtEnd)
                throw new DocFormatException(reader.Pos, "fbd body", reader.Remaining + " trailing byte(s)");
            doc.ReadClassTable();
            return doc;
        }

        private void ReadClassTable()
        {
            int position = 0;
            try
            {
                int count = Graph[position] | (Graph[position + 1] << 8);
                position += 2;
                if (count <= 0 || count > 4096) throw new FormatException();
                for (int i = 0; i < count; i++)
                {
                    int id = Graph[position] | (Graph[position + 1] << 8);
                    position += 2;
                    int length = Graph[position] | (Graph[position + 1] << 8);
                    position += 2;
                    if (length <= 0 || length > 512 || position + length * 2 + 2 > Graph.Length)
                        throw new FormatException();
                    string name = Encoding.Unicode.GetString(Graph, position, length * 2);
                    position += length * 2;
                    position += 2; // WORD 0
                    Classes.Add(new LogicClassDef { Id = (ushort)id, Name = name });
                }
                ClassTableBytes = position;
            }
            catch
            {
                // The header is not the expected class table: keep the payload untouched.
                Classes.Clear();
                ClassTableBytes = 0;
            }
        }

        public byte[] ToBytes()
        {
            var payload = new ArchiveWriter();
            if (Classes.Count > 0 && ClassTableBytes > 0 && ClassTableBytes <= Graph.Length)
            {
                payload.U16((ushort)Classes.Count);
                foreach (LogicClassDef definition in Classes)
                {
                    payload.U16(definition.Id);
                    payload.U16((ushort)definition.Name.Length);
                    for (int i = 0; i < definition.Name.Length; i++)
                    {
                        payload.U8((byte)definition.Name[i]);
                        payload.U8((byte)(definition.Name[i] >> 8));
                    }
                    payload.U16(0);
                }
                var rest = new byte[Graph.Length - ClassTableBytes];
                Buffer.BlockCopy(Graph, ClassTableBytes, rest, 0, rest.Length);
                payload.Raw(rest);
            }
            else
            {
                payload.Raw(Graph);
            }

            byte[] bytes = payload.ToArray();
            var writer = new ArchiveWriter();
            writer.U16(Version);
            writer.U32((uint)bytes.Length);
            writer.Raw(bytes);
            return writer.ToArray();
        }

        public string Describe =>
            "CLogicFBD v" + Version + ": " + Classes.Count + " class definition(s), " +
            (Graph.Length - ClassTableBytes) + " graph byte(s)";
    }

    /// <summary>
    /// Schedule body (CSchedule, version 3, mode 2):
    ///   WORD 3, BYTE flag2b8, DWORD mode, BYTE flag2c0,
    ///   CDBTempRef: DWORD 1, DWORD refId, WORD length, (length + 1) x 2 string bytes,
    ///   DWORD field318, DWORD groupCount, groupCount x { DWORD n, n x DWORD },
    ///   DWORD actionCount, then the action records (kept verbatim).
    /// A document with another version or mode keeps its whole body in <see cref="Raw"/>.
    /// </summary>
    public sealed class ScheduleDocBody : IDocBody
    {
        public ushort Version { get; set; }

        public byte Flag2B8 { get; set; }

        public uint Mode { get; set; }

        public byte Flag2C0 { get; set; }

        public uint TempRefConstant { get; set; }

        public uint TempRefId { get; set; }

        public ushort TempRefLength { get; set; }

        public byte[] TempRefText { get; set; } = new byte[0];

        public uint Field318 { get; set; }

        public List<uint[]> Groups { get; } = new List<uint[]>();

        public uint ActionCount { get; set; }

        public byte[] ActionBytes { get; set; } = new byte[0];

        /// <summary>The whole body, when the version/mode combination is not modelled.</summary>
        public byte[] Raw { get; set; } = new byte[0];

        public static ScheduleDocBody Parse(byte[] body)
        {
            var reader = new ArchiveReader(body);
            var doc = new ScheduleDocBody { Version = reader.U16("schedule version") };
            if (doc.Version != 3)
            {
                doc.Raw = body;
                return doc;
            }

            doc.Flag2B8 = reader.U8("schedule flag 2b8");
            doc.Mode = reader.U32("schedule mode");
            if (doc.Mode != 2)
            {
                doc.Raw = body;
                return doc;
            }

            doc.Flag2C0 = reader.U8("schedule flag 2c0");
            doc.TempRefConstant = reader.U32("schedule temp ref constant");
            doc.TempRefId = reader.U32("schedule temp ref id");
            doc.TempRefLength = reader.U16("schedule temp ref length");
            doc.TempRefText = reader.Raw((doc.TempRefLength + 1) * 2, "schedule temp ref text");
            doc.Field318 = reader.U32("schedule field 318");

            uint groupCount = reader.U32("schedule group count");
            if (groupCount > 64)
                throw new DocFormatException(reader.Pos - 4, "schedule group count", "implausible " + groupCount);
            for (uint i = 0; i < groupCount; i++)
            {
                uint count = reader.U32("schedule group[" + i + "] count");
                if (count > 4096)
                    throw new DocFormatException(reader.Pos - 4, "schedule group[" + i + "] count",
                        "implausible " + count);
                var values = new uint[count];
                for (uint k = 0; k < count; k++) values[k] = reader.U32("schedule group[" + i + "] value");
                doc.Groups.Add(values);
            }

            doc.ActionCount = reader.U32("schedule action count");
            doc.ActionBytes = reader.Raw(reader.Remaining, "schedule actions");
            return doc;
        }

        public byte[] ToBytes()
        {
            if (Raw.Length > 0) return Raw;
            var writer = new ArchiveWriter();
            writer.U16(Version);
            writer.U8(Flag2B8);
            writer.U32(Mode);
            writer.U8(Flag2C0);
            writer.U32(TempRefConstant);
            writer.U32(TempRefId);
            writer.U16(TempRefLength);
            writer.Raw(TempRefText);
            writer.U32(Field318);
            writer.U32((uint)Groups.Count);
            foreach (uint[] group in Groups)
            {
                writer.U32((uint)group.Length);
                foreach (uint value in group) writer.U32(value);
            }
            writer.U32(ActionCount);
            writer.Raw(ActionBytes);
            return writer.ToArray();
        }

        public string Describe
        {
            get
            {
                if (Raw.Length > 0)
                    return "CSchedule v" + Version + ": unparsed version/mode (" + Raw.Length + " bytes)";
                int elements = 0;
                foreach (uint[] group in Groups) elements += group.Length;
                return "CSchedule v" + Version + ": mode=" + Mode + ", " + Groups.Count + " group(s), " +
                       elements + " element(s), " + ActionCount + " action(s)";
            }
        }
    }

    /// <summary>
    /// XY plot body (CXYZPlotDoc).
    ///
    /// The stream starts with the plot's CDataTarget (the animations carry the plot title and the
    /// axis captions), followed by fonts, colours and the axis/curve components. Only the
    /// CDataTarget is decoded; the remainder is preserved verbatim until the plot components are
    /// modelled.
    /// </summary>
    public sealed class XYPlotDocBody : IDocBody
    {
        public ushort TargetsVersion { get; set; } = 0x11;

        public List<GraphAnimation> Animations { get; } = new List<GraphAnimation>();

        public byte[] Rest { get; set; } = new byte[0];

        public static XYPlotDocBody Parse(byte[] body)
        {
            if (body.Length >= 2 && BitConverter.ToUInt16(body, 0) == GraphDocument.CurrentVersion)
                throw new DocFormatException(0, "xy plot body",
                    "this is a CGraphDoc stream; open it as a graph");

            var reader = new ArchiveReader(body);
            var doc = new XYPlotDocBody { TargetsVersion = reader.U16("xy targets version") };
            if (doc.TargetsVersion != 0x0F && doc.TargetsVersion != 0x10 && doc.TargetsVersion != 0x11)
                throw new DocFormatException(0, "xy targets version",
                    "unexpected CDataTarget version 0x" + doc.TargetsVersion.ToString("X"));

            uint count = reader.U32("xy animation count");
            if (count > 4096)
                throw new DocFormatException(reader.Pos - 4, "xy animation count", "implausible " + count);
            for (uint i = 0; i < count; i++)
            {
                var animation = new GraphAnimation();
                uint length = reader.U32("xy animation length");
                if (length > 1 << 20)
                    throw new DocFormatException(reader.Pos - 4, "xy animation", "implausible " + length);
                animation.Blob = reader.Raw((int)length, "xy animation blob");
                animation.Name = reader.WStr("xy animation name");
                animation.Word = reader.U16("xy animation word");
                animation.Dword = reader.U32("xy animation dword");
                animation.Rate = reader.U32("xy animation rate");
                doc.Animations.Add(animation);
            }
            doc.Rest = reader.Raw(reader.Remaining, "xy plot remainder");
            return doc;
        }

        public byte[] ToBytes()
        {
            var writer = new ArchiveWriter();
            writer.U16(TargetsVersion);
            writer.U32((uint)Animations.Count);
            foreach (GraphAnimation animation in Animations)
            {
                writer.U32((uint)animation.Blob.Length);
                writer.Raw(animation.Blob);
                writer.WStr(animation.Name);
                writer.U16(animation.Word);
                writer.U32(animation.Dword);
                writer.U32(animation.Rate);
            }
            writer.Raw(Rest);
            return writer.ToArray();
        }

        /// <summary>Plot title taken from the "Title" animation, when present.</summary>
        public string Title
        {
            get
            {
                foreach (GraphAnimation animation in Animations)
                    if (animation.Name == "Title" && animation.Blob.Length > 0)
                        return Encoding.Unicode.GetString(animation.Blob).Trim('\'');
                return string.Empty;
            }
        }

        public string Describe =>
            "CXYZPlot: " + Animations.Count + " animation(s), title '" + Title + "', " +
            Rest.Length + " trailing byte(s)";
    }
}
