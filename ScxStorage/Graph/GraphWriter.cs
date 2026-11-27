// Writes a GraphDocument back into the CArchive stream in exactly the field order produced by
// CGraphDoc and its parts. Nothing is derived or recomputed: the reader kept
// every value (version words, presence flags, raw 8-byte blobs), so the writer replays them.
using System;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Graph
{
    public static class GraphDocumentWriter
    {
        public static byte[] Write(GraphDocument document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (document.Version != GraphDocument.CurrentVersion)
                throw new GraphFormatException(0, "document version",
                    "only version 0x" + GraphDocument.CurrentVersion.ToString("X2") + " can be written");
            if (document.Fonts.Count != 4)
                throw new GraphFormatException(0, "fonts",
                    "version 0x" + document.Version.ToString("X2") + " requires exactly 4 fonts, found " +
                    document.Fonts.Count);

            var writer = new ArchiveWriter();
            writer.U16(document.Version);
            foreach (GraphFont font in document.Fonts)
            {
                writer.WStr(font.Name);
                writer.F64(font.Size);
                writer.U32(font.Flags);
            }
            writer.U32(document.Rgb);
            writer.U32(document.GridRgb);

            WriteTitle(writer, document.Title);
            WriteXAxis(writer, document.XAxis);

            writer.U32((uint)document.YAxes.Count);
            foreach (GraphYAxis axis in document.YAxes) WriteYAxis(writer, axis);

            writer.U32((uint)document.Traces.Count);
            foreach (GraphTrace trace in document.Traces) WriteTrace(writer, trace);

            writer.U32((uint)document.Strings.Count);
            foreach (string text in document.Strings) writer.WStr(text);

            writer.U32((uint)document.Columns.Count);
            foreach (GraphColumn column in document.Columns)
            {
                writer.U32(column.Id);
                writer.U32(column.Column);
            }

            writer.U8(document.B483);
            writer.U8(document.B481);
            writer.U8(document.B482);
            writer.U32(document.F410);
            return writer.ToArray();
        }

        private static void WriteTitle(ArchiveWriter writer, GraphTitle title)
        {
            if (title == null) throw new GraphFormatException(0, "title", "missing");
            if (title.Version != 1)
                throw new GraphFormatException(0, "title version", "expected 1, found " + title.Version);
            writer.U16(title.Version);
            writer.WStr(title.Text);
            WriteTargets(writer, title.Targets ?? new GraphDataTarget(), "title");
        }

        private static void WriteXAxis(ArchiveWriter writer, GraphXAxis axis)
        {
            if (axis == null) throw new GraphFormatException(0, "x-axis", "missing");
            if (axis.Version != 8)
                throw new GraphFormatException(0, "x-axis version",
                    "only version 8 can be written, found " + axis.Version);

            writer.U16(axis.Version);
            writer.U32(axis.C4);
            writer.U32(axis.Mode);
            writer.U32(axis.F28);
            if (axis.Mode == 0)
            {
                writer.U64(axis.StartBits);
                writer.U64(axis.EndBits);
            }
            else
            {
                writer.WStr(axis.S58);
                writer.WStr(axis.S60);
            }
            writer.U8(axis.B34);
            if (axis.Version > 7) writer.U8(axis.B35);
            writer.U32(axis.Rgb);
            writer.U8(axis.C8);
            writer.U8(axis.C9);
            writer.U8(axis.B24);
        }

        private static void WriteYAxis(ArchiveWriter writer, GraphYAxis axis)
        {
            if (axis == null) throw new GraphFormatException(0, "y-axis", "missing");
            if (axis.Version != GraphYAxis.CurrentVersion)
                throw new GraphFormatException(0, "y-axis version",
                    "only version 0x" + GraphYAxis.CurrentVersion.ToString("X") + " can be written");

            writer.U16(axis.Version);
            writer.WStr(axis.Label);
            writer.U8(axis.B68);
            writer.U8(axis.B6D);
            if (axis.B6D != 0)
            {
                writer.WStr(axis.S70);
                if (axis.S78IsTag) writer.Tag(axis.S78);
                else writer.WStr(axis.S78);
            }
            writer.U32(axis.C8);
            writer.U8(axis.E0);
            if (axis.C8 == 0)
            {
                writer.U64(axis.D0);
                writer.U64(axis.D8);
            }
            writer.U8(axis.E1);
            writer.U8(axis.X128);
            if (axis.X128 == 0)
            {
                writer.U32(axis.D12C);
                writer.U32(axis.D130);
            }
            writer.WStr(axis.S170);
            writer.U32(axis.F178);
            writer.U32(axis.F17C);
            writer.WStr(axis.S180);
            writer.U8(axis.B198);
            writer.U32(axis.Rgb);
            writer.U8(axis.B6C);
            WriteTargets(writer, axis.Targets ?? new GraphDataTarget(), "y-axis");
        }

        private static void WriteTrace(ArchiveWriter writer, GraphTrace trace)
        {
            if (trace == null) throw new GraphFormatException(0, "trace", "missing");
            if (trace.Version != GraphTrace.CurrentVersion)
                throw new GraphFormatException(0, "trace version",
                    "only version 0x" + GraphTrace.CurrentVersion.ToString("X") + " can be written");

            writer.U16(trace.Version);
            writer.WStr(trace.C8);
            writer.WStr(trace.AxisName);
            writer.U8(trace.D8);
            writer.U8(trace.DC);
            writer.Raw(Check8(trace.RawE0, "trace e0"));
            writer.Raw(Check8(trace.RawE8, "trace e8"));
            writer.U8(trace.F0);
            writer.U32(trace.F4);
            writer.Raw(Check8(trace.RawF8, "trace f8"));
            writer.U8(trace.B100);
            writer.U8(trace.B104);
            writer.Raw(Check8(trace.Raw108, "trace 108"));
            writer.U32(trace.Rgb);
            writer.U8(trace.B110);
            writer.U32(trace.F118);
            writer.U8(trace.B11C);
            writer.U8(trace.B120);
            writer.U8(trace.B124);
            writer.U8(trace.B128);
            writer.WStr(trace.SystemName);

            writer.U32((uint)trace.Sources.Count);
            bool tagSources = trace.SystemName == ".";
            foreach (GraphTraceSource source in trace.Sources) WriteTraceSource(writer, source, tagSources);

            writer.U8(trace.B299);
            writer.U8(trace.B298);
            writer.U8(trace.B29A);
            if (trace.BitCount != trace.Bits.Length)
                throw new GraphFormatException(0, "trace bits",
                    "bit count " + trace.BitCount + " does not match " + trace.Bits.Length + " byte(s)");
            writer.U32(trace.BitCount);
            writer.Raw(trace.Bits);
            WriteTargets(writer, trace.Targets ?? new GraphDataTarget(), "trace");
        }

        private static void WriteTraceSource(ArchiveWriter writer, GraphTraceSource source, bool tagSources)
        {
            if (source == null) throw new GraphFormatException(0, "trace source", "missing");
            if (source.Version < 1 || source.Version > 3)
                throw new GraphFormatException(0, "trace source version",
                    "expected 1..3, found " + source.Version);
            if (source.IsTag != tagSources)
                throw new GraphFormatException(0, "trace source",
                    "the tag/string form must match the trace system name");

            writer.U16(source.Version);
            if (source.IsTag) writer.Tag(source.Reference);
            else writer.WStr(source.Reference);
            writer.U32(source.F18);
            writer.WStr(source.F20);
            writer.U64(source.F28);
            writer.U64(source.F30);
            writer.Raw(Check8(source.Raw38, "trace source 38"));
            if (source.Version > 1) writer.U8(source.B1A4);
            if (source.Version > 2) writer.U32(source.F1A8);
        }

        private static void WriteTargets(ArchiveWriter writer, GraphDataTarget targets, string owner)
        {
            if (targets.Version != 0x0F && targets.Version != 0x10 && targets.Version != 0x11)
                throw new GraphFormatException(0, owner + " targets version",
                    "unexpected CDataTarget version 0x" + targets.Version.ToString("X"));
            writer.U16(targets.Version);
            writer.U32((uint)targets.Animations.Count);
            foreach (GraphAnimation animation in targets.Animations)
            {
                writer.U32((uint)animation.Blob.Length);
                writer.Raw(animation.Blob);
                writer.WStr(animation.Name);
                writer.U16(animation.Word);
                writer.U32(animation.Dword);
                writer.U32(animation.Rate);
            }
        }

        private static byte[] Check8(byte[] bytes, string what)
        {
            if (bytes == null || bytes.Length != 8)
                throw new GraphFormatException(0, what,
                    "expected 8 byte(s), found " + (bytes == null ? 0 : bytes.Length));
            return bytes;
        }
    }
}
