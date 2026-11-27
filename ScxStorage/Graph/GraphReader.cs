// Sequential reader for CGraphDoc and its parts.
//
// The parts are read in the order the document places them: CGraphDoc (version 0x10), CGraphTitle,
// CGraphXAxis, CGraphYAxis, CGraphTrace, CGraphTraceSource and CDataTarget, with the tag markers of
// a reference written inline.
//
// Only the current combination is modelled - document 0x10 with X axis 8, Y axis 0x0E, trace
// 0x16 and trace source 3 - because that is the only one the live database produces and the only
// one that can be verified byte for byte. Older branches throw instead of guessing.
using System;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Graph
{
    /// <summary>Thrown when a CGraphDoc stream does not match the reconstructed field list.</summary>
    public sealed class GraphFormatException : MimicFormatException
    {
        public GraphFormatException(int offset, string what, string detail) : base(offset, what, detail)
        {
        }
    }

    public static class GraphDocumentReader
    {
        private const int MaxList = 65536;

        /// <summary>Parses a document body (the uncompressed part of the CFileObject container).</summary>
        public static GraphDocument Read(byte[] body)
        {
            if (body == null) throw new ArgumentNullException(nameof(body));
            var reader = new ArchiveReader(body);
            GraphDocument document = ReadDocument(reader);
            if (!reader.AtEnd)
                throw new GraphFormatException(reader.Pos, "document",
                    reader.Remaining + " trailing byte(s) after the last field");
            return document;
        }

        private static GraphDocument ReadDocument(ArchiveReader reader)
        {
            var document = new GraphDocument { Version = reader.U16("document version") };
            if (document.Version != GraphDocument.CurrentVersion)
                throw new GraphFormatException(0, "document version",
                    "only version 0x" + GraphDocument.CurrentVersion.ToString("X2") +
                    " is modelled, found 0x" + document.Version.ToString("X2"));

            for (int i = 0; i < 4; i++)
            {
                document.Fonts.Add(new GraphFont
                {
                    Name = reader.WStr("font[" + i + "] name"),
                    Size = reader.F64("font[" + i + "] size"),
                    Flags = reader.U32("font[" + i + "] flags"),
                });
            }

            document.Rgb = reader.U32("document back colour");
            document.GridRgb = reader.U32("document grid colour");

            document.Title = ReadTitle(reader);
            document.XAxis = ReadXAxis(reader);

            uint yAxisCount = reader.U32("y-axis count");
            Check(reader, yAxisCount, "y-axis");
            for (uint i = 0; i < yAxisCount; i++) document.YAxes.Add(ReadYAxis(reader));

            uint traceCount = reader.U32("trace count");
            Check(reader, traceCount, "trace");
            for (uint i = 0; i < traceCount; i++) document.Traces.Add(ReadTrace(reader));

            uint stringCount = reader.U32("string count");
            Check(reader, stringCount, "string");
            for (uint i = 0; i < stringCount; i++) document.Strings.Add(reader.WStr("string[" + i + "]"));

            uint columnCount = reader.U32("column count");
            Check(reader, columnCount, "column");
            for (uint i = 0; i < columnCount; i++)
            {
                document.Columns.Add(new GraphColumn
                {
                    Id = reader.U32("column[" + i + "] id"),
                    Column = reader.U32("column[" + i + "] value"),
                });
            }

            document.B483 = reader.U8("document flag 483");
            document.B481 = reader.U8("document flag 481");
            document.B482 = reader.U8("document flag 482");
            document.F410 = reader.U32("document field 410");
            return document;
        }

        private static void Check(ArchiveReader reader, uint count, string what)
        {
            if (count > MaxList)
                throw new GraphFormatException(reader.Pos - 4, what, "implausible count " + count);
        }

        private static GraphTitle ReadTitle(ArchiveReader reader)
        {
            var title = new GraphTitle { Version = reader.U16("title version") };
            if (title.Version != 1)
                throw new GraphFormatException(reader.Pos - 2, "title version",
                    "expected 1, found " + title.Version);
            title.Text = reader.WStr("title text");
            title.Targets = ReadTargets(reader, "title");
            return title;
        }

        private static GraphXAxis ReadXAxis(ArchiveReader reader)
        {
            var axis = new GraphXAxis { Version = reader.U16("x-axis version") };
            if (axis.Version != 8)
                throw new GraphFormatException(reader.Pos - 2, "x-axis version",
                    "only version 8 is modelled, found " + axis.Version);

            axis.C4 = reader.U32("x-axis field c4");
            axis.Mode = reader.U32("x-axis mode");
            axis.F28 = reader.U32("x-axis field 28");
            if (axis.Mode == 0)
            {
                axis.StartBits = reader.U64("x-axis start time");
                axis.EndBits = reader.U64("x-axis end time");
            }
            else
            {
                axis.S58 = reader.WStr("x-axis period");
                axis.S60 = reader.WStr("x-axis period description");
            }

            axis.B34 = reader.U8("x-axis flag 34");
            if (axis.Version > 7) axis.B35 = reader.U8("x-axis flag 35");
            axis.Rgb = reader.U32("x-axis colour");
            axis.C8 = reader.U8("x-axis flag c8");
            axis.C9 = reader.U8("x-axis flag c9");
            axis.B24 = reader.U8("x-axis flag 24");
            return axis;
        }

        private static GraphYAxis ReadYAxis(ArchiveReader reader)
        {
            var axis = new GraphYAxis { Version = reader.U16("y-axis version") };
            if (axis.Version != GraphYAxis.CurrentVersion)
                throw new GraphFormatException(reader.Pos - 2, "y-axis version",
                    "only version 0x" + GraphYAxis.CurrentVersion.ToString("X") +
                    " is modelled, found 0x" + axis.Version.ToString("X"));

            axis.Label = reader.WStr("y-axis label");
            axis.B68 = reader.U8("y-axis flag 68");
            axis.B6D = reader.U8("y-axis reference flag");
            if (axis.B6D != 0)
            {
                axis.S70 = reader.WStr("y-axis reference");
                if (axis.S70 == ".")
                {
                    axis.S78IsTag = true;
                    axis.S78 = reader.Tag("y-axis tag");
                }
                else
                {
                    axis.S78 = reader.WStr("y-axis reference text");
                }
            }

            axis.C8 = reader.U32("y-axis field c8");
            axis.E0 = reader.U8("y-axis flag e0");
            if (axis.C8 == 0)
            {
                axis.D0 = reader.U64("y-axis qword d0");
                axis.D8 = reader.U64("y-axis qword d8");
            }

            axis.E1 = reader.U8("y-axis flag e1");
            axis.X128 = reader.U8("y-axis flag 128");
            if (axis.X128 == 0)
            {
                axis.D12C = reader.U32("y-axis field 12c");
                axis.D130 = reader.U32("y-axis field 130");
            }

            axis.S170 = reader.WStr("y-axis caption");
            axis.F178 = reader.U32("y-axis field 178");
            axis.F17C = reader.U32("y-axis field 17c");
            axis.S180 = reader.WStr("y-axis format");
            axis.B198 = reader.U8("y-axis flag 198");
            axis.Rgb = reader.U32("y-axis colour");
            axis.B6C = reader.U8("y-axis flag 6c");
            axis.Targets = ReadTargets(reader, "y-axis");
            return axis;
        }

        private static GraphTrace ReadTrace(ArchiveReader reader)
        {
            var trace = new GraphTrace { Version = reader.U16("trace version") };
            if (trace.Version != GraphTrace.CurrentVersion)
                throw new GraphFormatException(reader.Pos - 2, "trace version",
                    "only version 0x" + GraphTrace.CurrentVersion.ToString("X") +
                    " is modelled, found 0x" + trace.Version.ToString("X"));

            trace.C8 = reader.WStr("trace text");
            trace.AxisName = reader.WStr("trace axis name");
            trace.D8 = reader.U8("trace flag d8");
            trace.DC = reader.U8("trace flag dc");
            trace.RawE0 = reader.Raw(8, "trace qword e0");
            trace.RawE8 = reader.Raw(8, "trace qword e8");
            trace.F0 = reader.U8("trace flag f0");
            trace.F4 = reader.U32("trace field f4");
            trace.RawF8 = reader.Raw(8, "trace qword f8");
            trace.B100 = reader.U8("trace flag 100");
            trace.B104 = reader.U8("trace flag 104");
            trace.Raw108 = reader.Raw(8, "trace qword 108");
            trace.Rgb = reader.U32("trace colour");
            trace.B110 = reader.U8("trace flag 110");
            trace.F118 = reader.U32("trace field 118");
            trace.B11C = reader.U8("trace flag 11c");
            trace.B120 = reader.U8("trace flag 120");
            trace.B124 = reader.U8("trace flag 124");
            trace.B128 = reader.U8("trace flag 128");
            trace.SystemName = reader.WStr("trace system name");

            uint sourceCount = reader.U32("trace source count");
            Check(reader, sourceCount, "trace source");
            bool tagSources = trace.SystemName == ".";
            for (uint i = 0; i < sourceCount; i++) trace.Sources.Add(ReadTraceSource(reader, tagSources));

            trace.B299 = reader.U8("trace flag 299");
            trace.B298 = reader.U8("trace flag 298");
            trace.B29A = reader.U8("trace flag 29a");
            trace.BitCount = reader.U32("trace bit count");
            if (trace.BitCount > 1 << 20)
                throw new GraphFormatException(reader.Pos - 4, "trace bit count",
                    "implausible count " + trace.BitCount);
            trace.Bits = reader.Raw((int)trace.BitCount, "trace bits");
            trace.Targets = ReadTargets(reader, "trace");
            return trace;
        }

        private static GraphTraceSource ReadTraceSource(ArchiveReader reader, bool tagSources)
        {
            var source = new GraphTraceSource { Version = reader.U16("trace source version") };
            if (source.Version < 1 || source.Version > 3)
                throw new GraphFormatException(reader.Pos - 2, "trace source version",
                    "expected 1..3, found " + source.Version);

            source.IsTag = tagSources;
            source.Reference = tagSources
                ? reader.Tag("trace source tag")
                : reader.WStr("trace source reference");
            source.F18 = reader.U32("trace source field 18");
            source.F20 = reader.WStr("trace source text");
            source.F28 = reader.U64("trace source qword 28");
            source.F30 = reader.U64("trace source qword 30");
            source.Raw38 = reader.Raw(8, "trace source qword 38");
            if (source.Version > 1) source.B1A4 = reader.U8("trace source flag 1a4");
            if (source.Version > 2) source.F1A8 = reader.U32("trace source field 1a8");
            return source;
        }

        private static GraphDataTarget ReadTargets(ArchiveReader reader, string owner)
        {
            var targets = new GraphDataTarget { Version = reader.U16(owner + " targets version") };
            if (targets.Version != 0x0F && targets.Version != 0x10 && targets.Version != 0x11)
                throw new GraphFormatException(reader.Pos - 2, owner + " targets version",
                    "unexpected CDataTarget version 0x" + targets.Version.ToString("X"));

            uint count = reader.U32(owner + " targets count");
            Check(reader, count, owner + " targets");
            for (uint i = 0; i < count; i++)
            {
                var animation = new GraphAnimation();
                uint length = reader.U32(owner + " animation length");
                if (length > 1 << 20)
                    throw new GraphFormatException(reader.Pos - 4, owner + " animation",
                        "implausible blob length " + length);
                animation.Blob = reader.Raw((int)length, owner + " animation blob");
                animation.Name = reader.WStr(owner + " animation name");
                animation.Word = reader.U16(owner + " animation word");
                animation.Dword = reader.U32(owner + " animation dword");
                animation.Rate = reader.U32(owner + " animation rate");
                targets.Animations.Add(animation);
            }
            return targets;
        }
    }
}
