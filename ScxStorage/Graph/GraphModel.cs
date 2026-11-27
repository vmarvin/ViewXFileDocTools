// Object model of a CGraphDoc document - the content Geo SCADA Expert / ClearSCADA stores for a
// CGraph object (a trend document).
//
// Every property corresponds to a field of CGraphDoc or of one of its parts; the declaration order
// is the stream order, and GraphDocumentWriter writes them back in exactly that order, which is
// what makes the round trip byte exact.
//
// Names keep the member offsets when the meaning is not established (YAxis.C8, Trace.F118, ...);
// established ones read as such (Font.Size, Trace.SystemName, TraceSource.Reference). Field
// specification: docs/GRAPH.md.
using System;
using System.Collections.Generic;
using ScxStorage.Json;

namespace ScxStorage.Graph
{
    /// <summary>One of the four font descriptors in the document header.</summary>
    public sealed class GraphFont
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>Point size, stored as a double (10.0, 14.0, ...).</summary>
        public double Size { get; set; }

        /// <summary>Flags word (0 in the whole corpus).</summary>
        public uint Flags { get; set; }

        public override string ToString() => Name + " " + Size.ToString("0.##") + "pt flags=0x" + Flags.ToString("X");
    }

    /// <summary>CDataTarget item.</summary>
    public sealed class GraphAnimation
    {
        /// <summary>
        /// Opaque animation payload: for the title it is the quoted display text, for a trace
        /// label a tag/reference structure, so it stays bytes and is never reinterpreted.
        /// </summary>
        public byte[] Blob { get; set; } = new byte[0];

        public string Name { get; set; } = string.Empty;

        public ushort Word { get; set; }

        public uint Dword { get; set; }

        public uint Rate { get; set; }
    }

    /// <summary>
    /// CDataTarget: WORD version (0x0F/0x10/0x11), DWORD count, count x animation.
    /// Present on the title, on every Y axis and on every trace.
    /// </summary>
    public sealed class GraphDataTarget
    {
        public const ushort DefaultVersion = 0x11;

        public ushort Version { get; set; } = DefaultVersion;

        public List<GraphAnimation> Animations { get; } = new List<GraphAnimation>();

        public override string ToString() =>
            "targets v0x" + Version.ToString("X") + " n=" + Animations.Count;
    }

    /// <summary>CGraphTitle: WORD 1, CStringW text, CDataTarget.</summary>
    public sealed class GraphTitle
    {
        public ushort Version { get; set; } = 1;

        public string Text { get; set; } = string.Empty;

        public GraphDataTarget Targets { get; set; } = new GraphDataTarget();
    }

    /// <summary>CGraphXAxis. This class has no CDataTarget block.</summary>
    public sealed class GraphXAxis
    {
        public ushort Version { get; set; } = 8;

        public uint C4 { get; set; }

        /// <summary>0 = fixed start/end times, non-zero = named period (the two strings below).</summary>
        public uint Mode { get; set; }

        public uint F28 { get; set; }

        /// <summary>Raw 8-byte start time when <see cref="Mode"/> is 0.</summary>
        public ulong StartBits { get; set; }

        /// <summary>Raw 8-byte end time when <see cref="Mode"/> is 0.</summary>
        public ulong EndBits { get; set; }

        /// <summary>Period caption when <see cref="Mode"/> is not 0 (e.g. "Hour").</summary>
        public string S58 { get; set; } = string.Empty;

        /// <summary>Period description when <see cref="Mode"/> is not 0 (e.g. "1 Hour").</summary>
        public string S60 { get; set; } = string.Empty;

        public byte B34 { get; set; }

        /// <summary>Only present when <see cref="Version"/> is above 7.</summary>
        public byte B35 { get; set; }

        /// <summary>Axis colour as stored: 0x00RRGGBB.</summary>
        public uint Rgb { get; set; }

        public byte C8 { get; set; }

        public byte C9 { get; set; }

        public byte B24 { get; set; }

        public override string ToString() =>
            Mode == 0
                ? "x-axis v" + Version + " fixed times"
                : "x-axis v" + Version + " '" + S58 + "' / '" + S60 + "'";
    }

    /// <summary>CGraphYAxis.</summary>
    public sealed class GraphYAxis
    {
        public const ushort CurrentVersion = 0x0E;

        public ushort Version { get; set; } = CurrentVersion;

        public string Label { get; set; } = string.Empty;

        public byte B68 { get; set; }

        /// <summary>When non-zero, a reference string follows (S70, and S78 or a tag).</summary>
        public byte B6D { get; set; }

        public string S70 { get; set; } = string.Empty;

        /// <summary>True when S70 was the relative marker "." and S78 is a tag.</summary>
        public bool S78IsTag { get; set; }

        public string S78 { get; set; } = string.Empty;

        public uint C8 { get; set; }

        public byte E0 { get; set; }

        /// <summary>Only present when <see cref="C8"/> is 0.</summary>
        public ulong D0 { get; set; }

        /// <summary>Only present when <see cref="C8"/> is 0.</summary>
        public ulong D8 { get; set; }

        public byte E1 { get; set; }

        public byte X128 { get; set; }

        /// <summary>Only present when <see cref="X128"/> is 0.</summary>
        public uint D12C { get; set; }

        /// <summary>Only present when <see cref="X128"/> is 0.</summary>
        public uint D130 { get; set; }

        public string S170 { get; set; } = string.Empty;

        public uint F178 { get; set; }

        public uint F17C { get; set; }

        public string S180 { get; set; } = string.Empty;

        public byte B198 { get; set; }

        /// <summary>Axis colour as stored: 0x00RRGGBB.</summary>
        public uint Rgb { get; set; }

        public byte B6C { get; set; }

        public GraphDataTarget Targets { get; set; } = new GraphDataTarget();

        public override string ToString() => "y-axis '" + Label + "' (" + Targets + ")";
    }

    /// <summary>
    /// CGraphTraceSource. When the trace's system name is ".", the
    /// reference is a Tag instead of a CStringW.
    /// </summary>
    public sealed class GraphTraceSource
    {
        public ushort Version { get; set; } = 3;

        /// <summary>True when the reference was stored as a SerializeTag.</summary>
        public bool IsTag { get; set; }

        /// <summary>Tag text or plain reference, depending on <see cref="IsTag"/>.</summary>
        public string Reference { get; set; } = string.Empty;

        public uint F18 { get; set; }

        public string F20 { get; set; } = string.Empty;

        public ulong F28 { get; set; }

        public ulong F30 { get; set; }

        public byte[] Raw38 { get; set; } = new byte[8];

        /// <summary>Only present when <see cref="Version"/> is above 1.</summary>
        public byte B1A4 { get; set; }

        /// <summary>Only present when <see cref="Version"/> is above 2.</summary>
        public uint F1A8 { get; set; }

        public override string ToString() =>
            "source " + (IsTag ? "tag" : "ref") + " '" + Reference + "' '" + F20 + "'";
    }

    /// <summary>CGraphTrace.</summary>
    public sealed class GraphTrace
    {
        public const ushort CurrentVersion = 0x16;

        public ushort Version { get; set; } = CurrentVersion;

        /// <summary>Second string of the trace, present when the version is above 0x10.</summary>
        public string C8 { get; set; } = string.Empty;

        /// <summary>Y axis label the trace is attached to (looked up by name on load).</summary>
        public string AxisName { get; set; } = string.Empty;

        public byte D8 { get; set; }

        public byte DC { get; set; }

        public byte[] RawE0 { get; set; } = new byte[8];

        public byte[] RawE8 { get; set; } = new byte[8];

        public byte F0 { get; set; }

        public uint F4 { get; set; }

        public byte[] RawF8 { get; set; } = new byte[8];

        /// <summary>Only present when the version is above 0x12.</summary>
        public byte B100 { get; set; }

        /// <summary>Only present when the version is above 0x14.</summary>
        public byte B104 { get; set; }

        /// <summary>Only present when the version is above 0x15.</summary>
        public byte[] Raw108 { get; set; } = new byte[8];

        /// <summary>Trace colour as stored: 0x00RRGGBB.</summary>
        public uint Rgb { get; set; }

        public byte B110 { get; set; }

        public uint F118 { get; set; }

        public byte B11C { get; set; }

        public byte B120 { get; set; }

        /// <summary>Only present when the version is above 0x13.</summary>
        public byte B124 { get; set; }

        /// <summary>Only present when the version is above 0x13.</summary>
        public byte B128 { get; set; }

        /// <summary>System name; "." marks a relative (tag-based) trace.</summary>
        public string SystemName { get; set; } = string.Empty;

        public List<GraphTraceSource> Sources { get; } = new List<GraphTraceSource>();

        public byte B299 { get; set; }

        public byte B298 { get; set; }

        public byte B29A { get; set; }

        /// <summary>Number of flag bytes in <see cref="Bits"/>.</summary>
        public uint BitCount { get; set; }

        /// <summary>One byte per flag (the writer emits a bool per bit, not a bitmask).</summary>
        public byte[] Bits { get; set; } = new byte[0];

        public GraphDataTarget Targets { get; set; } = new GraphDataTarget();

        [JsonIgnore]
        public bool IsRelative => SystemName == ".";

        public override string ToString() =>
            "trace '" + C8 + "' on '" + AxisName + "' sys='" + SystemName + "' sources=" + Sources.Count;
    }

    /// <summary>One (id, column) pair of the graph key/columns table.</summary>
    public sealed class GraphColumn
    {
        public uint Id { get; set; }

        public uint Column { get; set; }

        public override string ToString() => "0x" + Id.ToString("X") + "/" + Column;
    }

    /// <summary>
    /// CGraphDoc, version 0x10. Every list is in stream order; the writer emits
    /// exactly these fields and nothing derived.
    /// </summary>
    public sealed class GraphDocument
    {
        public const ushort CurrentVersion = 0x10;

        public ushort Version { get; set; } = CurrentVersion;

        /// <summary>Exactly four font descriptors in version 0x10 documents.</summary>
        public List<GraphFont> Fonts { get; } = new List<GraphFont>();

        /// <summary>Document back colour as stored: 0x00RRGGBB.</summary>
        public uint Rgb { get; set; }

        /// <summary>Grid colour as stored: 0x00RRGGBB.</summary>
        public uint GridRgb { get; set; }

        public GraphTitle Title { get; set; } = new GraphTitle();

        public GraphXAxis XAxis { get; set; } = new GraphXAxis();

        public List<GraphYAxis> YAxes { get; } = new List<GraphYAxis>();

        public List<GraphTrace> Traces { get; } = new List<GraphTrace>();

        /// <summary>Free-form strings at the end of the document (column labels etc.).</summary>
        public List<string> Strings { get; } = new List<string>();

        public List<GraphColumn> Columns { get; } = new List<GraphColumn>();

        public byte B483 { get; set; }

        public byte B481 { get; set; }

        public byte B482 { get; set; }

        public uint F410 { get; set; }

        public override string ToString() =>
            "CGraphDoc v0x" + Version.ToString("X") + ": " + YAxes.Count + " y-axis(es), " +
            Traces.Count + " trace(s), " + Strings.Count + " string(s), " + Columns.Count + " column(s)";
    }
}
