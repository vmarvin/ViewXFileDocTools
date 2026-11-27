// Body of a CDataGrid document.
//
// Layout (version 3):
//   WORD 3
//   SaveString name
//   SaveString title
//   DWORD fieldCount
//   fieldCount x { SaveString name; DWORD type; DWORD width;
//                  type == 6 ? DWORD extra : type == 5 ? SaveString extraText : nothing }
//   DWORD groupCount
//   groupCount x { [version > 2] DWORD id; fieldCount x SaveString cell }
//   [version > 2] DWORD tail
//
// SaveString = WORD length + UTF-16 + WORD 0 terminator (the archive string form).
using System;
using System.Collections.Generic;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Docs
{
    public sealed class DataGridField
    {
        public string Name { get; set; } = string.Empty;

        public uint Type { get; set; }

        public uint Width { get; set; }

        /// <summary>Extra DWORD when <see cref="Type"/> is 6.</summary>
        public uint Extra { get; set; }

        /// <summary>Extra string when <see cref="Type"/> is 5.</summary>
        public string ExtraText { get; set; } = string.Empty;

        public override string ToString() =>
            Name + " type=" + Type + " width=" + Width +
            (Type == 6 ? " extra=" + Extra : Type == 5 ? " text='" + ExtraText + "'" : string.Empty);
    }

    public sealed class DataGridGroup
    {
        public uint Id { get; set; }

        public List<string> Cells { get; } = new List<string>();
    }

    public sealed class DataGridDocBody : IDocBody
    {
        public ushort Version { get; set; } = 3;

        public string Name { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public List<DataGridField> Fields { get; } = new List<DataGridField>();

        public List<DataGridGroup> Groups { get; } = new List<DataGridGroup>();

        public uint Tail { get; set; }

        public static DataGridDocBody Parse(byte[] body)
        {
            var reader = new ArchiveReader(body);
            var doc = new DataGridDocBody { Version = reader.U16("grid version") };
            if (doc.Version != 2 && doc.Version != 3)
                throw new DocFormatException(0, "grid version", "expected 2 or 3, found " + doc.Version);

            doc.Name = GridString(reader, "grid name");
            doc.Title = GridString(reader, "grid title");

            uint fieldCount = reader.U32("grid field count");
            if (fieldCount > 65536)
                throw new DocFormatException(reader.Pos - 4, "grid field count", "implausible " + fieldCount);
            for (uint i = 0; i < fieldCount; i++)
            {
                var field = new DataGridField { Name = GridString(reader, "grid field[" + i + "] name") };
                field.Type = reader.U32("grid field[" + i + "] type");
                field.Width = reader.U32("grid field[" + i + "] width");
                if (field.Type == 6) field.Extra = reader.U32("grid field[" + i + "] extra");
                else if (field.Type == 5) field.ExtraText = GridString(reader, "grid field[" + i + "] extra text");
                doc.Fields.Add(field);
            }

            uint groupCount = reader.U32("grid group count");
            if (groupCount > 100000)
                throw new DocFormatException(reader.Pos - 4, "grid group count", "implausible " + groupCount);
            for (uint i = 0; i < groupCount; i++)
            {
                var group = new DataGridGroup();
                if (doc.Version > 2) group.Id = reader.U32("grid group[" + i + "] id");
                for (uint k = 0; k < fieldCount; k++)
                    group.Cells.Add(GridString(reader, "grid group[" + i + "] cell[" + k + "]"));
                doc.Groups.Add(group);
            }

            if (doc.Version > 2) doc.Tail = reader.U32("grid tail");
            if (!reader.AtEnd)
                throw new DocFormatException(reader.Pos, "grid body", reader.Remaining + " trailing byte(s)");
            return doc;
        }

        private static string GridString(ArchiveReader reader, string what)
        {
            int at = reader.Pos;
            string text = reader.CStr(what);
            ushort terminator = reader.U16(what + " terminator");
            if (terminator != 0)
                throw new DocFormatException(at, what, "expected terminator 0, found " + terminator);
            return text;
        }

        public byte[] ToBytes()
        {
            var writer = new ArchiveWriter();
            writer.U16(Version);
            WriteGridString(writer, Name);
            WriteGridString(writer, Title);
            writer.U32((uint)Fields.Count);
            foreach (DataGridField field in Fields)
            {
                WriteGridString(writer, field.Name);
                writer.U32(field.Type);
                writer.U32(field.Width);
                if (field.Type == 6) writer.U32(field.Extra);
                else if (field.Type == 5) WriteGridString(writer, field.ExtraText);
            }

            writer.U32((uint)Groups.Count);
            foreach (DataGridGroup group in Groups)
            {
                if (Version > 2) writer.U32(group.Id);
                if (group.Cells.Count != Fields.Count)
                    throw new DocFormatException(0, "grid group",
                        "group has " + group.Cells.Count + " cell(s), expected " + Fields.Count);
                foreach (string cell in group.Cells) WriteGridString(writer, cell);
            }

            if (Version > 2) writer.U32(Tail);
            return writer.ToArray();
        }

        private static void WriteGridString(ArchiveWriter writer, string text)
        {
            writer.CStr(text ?? string.Empty);
            writer.U16(0);
        }

        public string Describe
        {
            get
            {
                int cells = 0;
                foreach (DataGridGroup group in Groups) cells += group.Cells.Count;
                return "CDataGrid v" + Version + ": '" + Name + "' / '" + Title + "', " +
                       Fields.Count + " field(s), " + Groups.Count + " group(s), " + cells + " cell(s)";
            }
        }
    }
}
