// The concrete drawing objects of a mimic, one class per object kind the format carries.
//
// Every class reads and writes exactly the byte sequence of its block; the field-by-field
// reasoning is in docs/MIMIC.md. Members whose meaning is not established keep the offset of the
// member in the name.
using System;
using System.Collections.Generic;
using ScxStorage.Json;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Mimic
{
    /// <summary>One CDrwSegment group of a version 19 polyline.</summary>
    public sealed class SegmentGroup
    {
        public List<MimicSegment> Segments { get; } = new List<MimicSegment>();
    }

    /// <summary>One entry of the CDrwAlarmList item vector: DWORD +8, CStringW +0, DWORD +0xc.</summary>
    public sealed class AlarmListItem
    {
        public uint D8 { get; set; }

        public string Name { get; set; } = string.Empty;

        public uint DC { get; set; }
    }

    /// <summary>CDrwPieChartSlice: WORD 1, QWORD +0x10, DWORD +0x18, CStringW.</summary>
    public sealed class PieChartSlice
    {
        public ushort Version { get; set; } = 1;

        public ulong Q10 { get; set; }

        public uint D18 { get; set; }

        public string Name { get; set; } = string.Empty;

        public static PieChartSlice Read(ArchiveReader reader)
        {
            var slice = new PieChartSlice { Version = reader.U16("pie slice version") };
            if (slice.Version != 1)
                throw reader.Fail("CDrwPieChartSlice", "unexpected version " + slice.Version);
            slice.Q10 = reader.U64("pie slice +0x10");
            slice.D18 = reader.U32("pie slice +0x18");
            slice.Name = reader.WStr("pie slice name");
            return slice;
        }

        public void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.U64(Q10);
            writer.U32(D18);
            writer.WStr(Name);
        }
    }

    /// <summary>
    /// CDrwGroup:
    ///   BYTE 0x10,
    ///   [layer only] extended header,
    ///   CDrwGroup (WORD 3, DWORD n, n x (DWORD DrwType, child)),
    ///   CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawGroup : DrawObject
    {
        public const byte TagVersion = 0x10;

        /// <summary>Extended header; non-null exactly for the top-level layers of the document.</summary>
        public LayerHeader Header { get; set; }

        public ushort ContentsVersion { get; set; } = 3;

        public List<DrawObject> Children { get; } = new List<DrawObject>();

        /// <summary>
        /// The flag CDrwImage writes right after a layer record ("this layer is the active one").
        /// Null for nested groups, which the image does not visit.
        /// </summary>
        public byte? ImageActive { get; set; }

        [JsonIgnore]
        public bool IsLayer => Header != null;

        internal override void ReadRecord(ArchiveReader reader)
        {
            reader.Expect(TagVersion, "group tag");
            if (Header != null) Header = LayerHeader.Read(reader);

            ContentsVersion = reader.U16("contents version");
            if (ContentsVersion != 3)
                throw reader.Fail("CDrwGroup", "unexpected contents version " + ContentsVersion);

            uint count = reader.U32("contents count");
            if (count > 65536) throw reader.Fail("contents", "implausible child count " + count);
            for (uint i = 0; i < count; i++)
            {
                var type = (DrwType)reader.U32("child typeId");
                Children.Add(DrawObjectFactory.Read(reader, type, this));
            }

            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U8(TagVersion);
            if (Header != null) Header.Write(writer);

            writer.U16(ContentsVersion);
            writer.U32((uint)Children.Count);
            foreach (DrawObject child in Children) child.Write(writer);

            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
        }

        public override void GetBounds(out int x1, out int y1, out int x2, out int y2)
        {
            x1 = y1 = x2 = y2 = 0;
            bool any = false;
            foreach (DrawObject child in Children)
            {
                child.GetBounds(out int cx1, out int cy1, out int cx2, out int cy2);
                Include(ref x1, ref y1, ref x2, ref y2, ref any, cx1, cy1);
                Include(ref x1, ref y1, ref x2, ref y2, ref any, cx2, cy2);
            }
        }

        public override IEnumerable<DrawObject> SelfAndDescendants()
        {
            yield return this;
            foreach (DrawObject child in Children)
            {
                foreach (DrawObject nested in child.SelfAndDescendants()) yield return nested;
            }
        }

        public override string ToString() =>
            (IsLayer ? "layer" : "group") + " '" + (Header != null ? Header.Name : Name) + "' children=" + Children.Count;
    }

    /// <summary>
    /// CDrwPolyline, store branch:
    /// BYTE version (17/18/19), CDrwPenInfo (+0x1c8), CDrwBrushInfo (+0x250),
    /// [19] BYTE +0x2d8, QWORD +0x2e0, BYTE +0x300, [mode != 0] QWORD +0x2e8/+0x2f0/+0x2f8,
    /// BYTE +0x188, segments (17/18: DWORD count + segments; 19: DWORD groups + per group
    /// DWORD count + segments), CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawPolyline : DrawObject
    {
        public byte Version { get; set; } = 19;

        public PenInfo Pen { get; set; } = new PenInfo();

        public BrushInfo Brush { get; set; } = new BrushInfo();

        public byte? B2D8 { get; set; }

        public ulong Q2E0 { get; set; }

        public byte Mode { get; set; }

        public ulong? Q2E8 { get; set; }

        public ulong? Q2F0 { get; set; }

        public ulong? Q2F8 { get; set; }

        public byte B188 { get; set; }

        public List<SegmentGroup> Groups { get; } = new List<SegmentGroup>();

        /// <summary>All segments of all groups, in order.</summary>
        public IEnumerable<MimicSegment> AllSegments()
        {
            foreach (SegmentGroup group in Groups)
            {
                foreach (MimicSegment segment in group.Segments) yield return segment;
            }
        }

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U8("polyline version");
            if (Version < 17 || Version > 19)
                throw reader.Fail("CDrwPolyline", "version " + Version +
                    ": only the 17/18/19 store layouts are reconstructed");

            Pen = PenInfo.Read(reader);
            Brush = BrushInfo.Read(reader);

            if (Version >= 19) B2D8 = reader.U8("polyline +0x2d8");
            Q2E0 = reader.U64("polyline +0x2e0");
            Mode = reader.U8("polyline +0x300");
            if (Version == 17 && Mode > 7)
                throw reader.Fail("CDrwPolyline", "mode code " + Mode +
                    ": version 17 writes a re-encoded mode code 0..7 here");
            if (Mode != 0)
            {
                Q2E8 = reader.U64("polyline +0x2e8");
                Q2F0 = reader.U64("polyline +0x2f0");
                Q2F8 = reader.U64("polyline +0x2f8");
            }
            B188 = reader.U8("polyline +0x188");

            if (Version >= 19)
            {
                uint groups = reader.U32("polyline group count");
                for (uint g = 0; g < groups; g++)
                {
                    uint count = reader.U32("polyline group segment count");
                    var group = new SegmentGroup();
                    for (uint i = 0; i < count; i++) group.Segments.Add(MimicSegment.Read(reader));
                    Groups.Add(group);
                }
            }
            else
            {
                uint count = reader.U32("polyline segment count");
                var group = new SegmentGroup();
                for (uint i = 0; i < count; i++) group.Segments.Add(MimicSegment.Read(reader));
                Groups.Add(group);
            }

            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U8(Version);
            Pen.Write(writer);
            Brush.Write(writer);
            if (Version >= 19) writer.U8(B2D8.GetValueOrDefault());
            writer.U64(Q2E0);
            writer.U8(Mode);
            if (Mode != 0)
            {
                writer.U64(Q2E8.GetValueOrDefault());
                writer.U64(Q2F0.GetValueOrDefault());
                writer.U64(Q2F8.GetValueOrDefault());
            }
            writer.U8(B188);

            if (Version >= 19)
            {
                writer.U32((uint)Groups.Count);
                foreach (SegmentGroup group in Groups)
                {
                    writer.U32((uint)group.Segments.Count);
                    foreach (MimicSegment segment in group.Segments) segment.Write(writer);
                }
            }
            else
            {
                SegmentGroup group = Groups.Count > 0 ? Groups[0] : new SegmentGroup();
                writer.U32((uint)group.Segments.Count);
                foreach (MimicSegment segment in group.Segments) segment.Write(writer);
            }

            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            foreach (MimicSegment segment in AllSegments())
            {
                foreach (MimicPoint point in segment.Points)
                    yield return new PathPoint { X = point.X, Y = point.Y };
            }
        }
    }

    /// <summary>
    /// CDrwText, store branch:
    /// WORD version (0x0E/0x0F), CDrwPoint +0x188, CDrwPoint +0x190,
    /// CDrwBrushInfo +0x218, CDrwBrushInfo +0x2A0, CStringW +0x1C0, COleVariant +0x198,
    /// DWORD +0x1BC, [0x0F] CDrwPenInfo +0x328,
    /// CDataTarget, CDrwObject, then CDrwFontInfo +0x1C8 - the font block comes after the base.
    /// </summary>
    public sealed class DrawText : DrawObject
    {
        public ushort Version { get; set; } = 0x0F;

        public MimicPoint P1 { get; set; } = new MimicPoint();

        public MimicPoint P2 { get; set; } = new MimicPoint();

        public BrushInfo Brush1 { get; set; } = new BrushInfo();

        public BrushInfo Brush2 { get; set; } = new BrushInfo();

        public string Text { get; set; } = string.Empty;

        public Variant Value { get; set; } = new Variant();

        public uint VariantSource { get; set; }

        /// <summary>Only present for text version 0x0F.</summary>
        public PenInfo Pen { get; set; }

        /// <summary>Written after the base block; in ViewX this is the text font.</summary>
        public FontInfo Font { get; set; } = new FontInfo();

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("text version");
            if (Version != 0x0E && Version != 0x0F)
                throw reader.Fail("CDrwText", "version 0x" + Version.ToString("X") +
                    ": only the 0x0E/0x0F store layouts are reconstructed");

            P1 = MimicPoint.Read(reader, "text +0x188");
            P2 = MimicPoint.Read(reader, "text +0x190");
            Brush1 = BrushInfo.Read(reader);
            Brush2 = BrushInfo.Read(reader);
            Text = reader.WStr("text string");
            Value = Variant.Read(reader, "text value");
            VariantSource = reader.U32("text variant source");
            if (Version == 0x0F) Pen = PenInfo.Read(reader);

            ReadTargets(reader);
            ReadBaseBlock(reader);
            Font = FontInfo.Read(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            P1.Write(writer);
            P2.Write(writer);
            Brush1.Write(writer);
            Brush2.Write(writer);
            writer.WStr(Text);
            Value.Write(writer);
            writer.U32(VariantSource);
            if (Version == 0x0F) (Pen ?? new PenInfo { VersionByte = 4 }).Write(writer);

            WriteTargets(writer);
            WriteBaseBlock(writer);
            (Font ?? new FontInfo()).Write(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P1.X, Y = P1.Y };
            yield return new PathPoint { X = P2.X, Y = P2.Y };
        }
    }

    /// <summary>
    /// CDrwMimic: WORD 7, moniker, CDrwPoint, CDrwPoint, BYTE, DWORD,
    /// CDataTarget, CDrwObject. The moniker is the SCX path of the embedded mimic.
    /// </summary>
    public sealed class DrawEmbeddedMimic : DrawObject
    {
        public ushort Version { get; set; } = 7;

        public string Moniker { get; set; } = string.Empty;

        public MimicPoint P1 { get; set; } = new MimicPoint();

        public MimicPoint P2 { get; set; } = new MimicPoint();

        public byte Flag { get; set; }

        public uint Dword { get; set; }

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("mimic version");
            if (Version != 7)
                throw reader.Fail("CDrwMimic", "unexpected version " + Version);
            Moniker = reader.Moniker("mimic moniker");
            P1 = MimicPoint.Read(reader, "mimic point 1");
            P2 = MimicPoint.Read(reader, "mimic point 2");
            Flag = reader.U8("mimic flag");
            Dword = reader.U32("mimic dword");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.Moniker(Moniker);
            P1.Write(writer);
            P2.Write(writer);
            writer.U8(Flag);
            writer.U32(Dword);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P1.X, Y = P1.Y };
            yield return new PathPoint { X = P2.X, Y = P2.Y };
        }
    }

    /// <summary>
    /// CDrwOLE: WORD 2, CDrwPoint +0x198, CDrwPoint +0x1a0,
    /// CDrwFontInfo +0x190, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawOle : DrawObject
    {
        public ushort Version { get; set; } = 2;

        public MimicPoint P1 { get; set; } = new MimicPoint();

        public MimicPoint P2 { get; set; } = new MimicPoint();

        public FontInfo Font { get; set; } = new FontInfo();

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("ole version");
            if (Version != 2)
                throw reader.Fail("CDrwOLE", "unexpected version " + Version + ", the writer only produces 2");
            P1 = MimicPoint.Read(reader, "ole +0x198");
            P2 = MimicPoint.Read(reader, "ole +0x1a0");
            Font = FontInfo.Read(reader);
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            P1.Write(writer);
            P2.Write(writer);
            Font.Write(writer);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P1.X, Y = P1.Y };
            yield return new PathPoint { X = P2.X, Y = P2.Y };
        }
    }

    /// <summary>CDrwDeleted (type 5): the record is the base block and nothing else.</summary>
    public sealed class DrawDeleted : DrawObject
    {
        internal override void ReadRecord(ArchiveReader reader)
        {
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            WriteBaseBlock(writer);
        }
    }

    /// <summary>
    /// CDrwLocalBitmap: WORD 4, CDrwPoint +0x1b0, CDrwPoint +0x1b8,
    /// DWORD +0x1c0, [version 3] 8 legacy bytes, DWORD blob length + blob, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawLocalBitmap : DrawObject
    {
        public ushort Version { get; set; } = 4;

        public MimicPoint P1 { get; set; } = new MimicPoint();

        public MimicPoint P2 { get; set; } = new MimicPoint();

        public uint Dword { get; set; }

        /// <summary>Eight bytes the version 3 loader discards; null for version 4.</summary>
        public byte[] LegacyData { get; set; }

        /// <summary>Bitmap payload; null when the stored length is zero.</summary>
        public byte[] Data { get; set; }

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("bitmap version");
            if (Version != 3 && Version != 4)
                throw reader.Fail("CDrwLocalBitmap", "version " + Version + "; the loader accepts 3 and 4");

            P1 = MimicPoint.Read(reader, "bitmap +0x1b0");
            P2 = MimicPoint.Read(reader, "bitmap +0x1b8");
            Dword = reader.U32("bitmap +0x1c0");
            if (Version < 4) LegacyData = reader.Raw(8, "bitmap legacy 8 bytes");

            uint length = reader.U32("bitmap blob length");
            if (length > 64u << 20) throw reader.Fail("CDrwLocalBitmap", "implausible blob length " + length);
            if (length != 0) Data = reader.Raw((int)length, "bitmap blob");

            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            P1.Write(writer);
            P2.Write(writer);
            writer.U32(Dword);
            if (Version < 4) writer.Raw(LegacyData ?? new byte[8]);
            writer.U32(Data == null ? 0u : (uint)Data.Length);
            writer.Raw(Data ?? new byte[0]);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P1.X, Y = P1.Y };
            yield return new PathPoint { X = P2.X, Y = P2.Y };
        }
    }

    /// <summary>
    /// CDrwRemoteBitmap: WORD 1, CDrwPoint +0x1b0, CDrwPoint +0x1b8,
    /// DWORD +0x1c0, CStringW +0x1d8 (the URL), DWORD +0x1f0, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawRemoteBitmap : DrawObject
    {
        public ushort Version { get; set; } = 1;

        public MimicPoint P1 { get; set; } = new MimicPoint();

        public MimicPoint P2 { get; set; } = new MimicPoint();

        public uint Dword { get; set; }

        public string Url { get; set; } = string.Empty;

        public uint Dword2 { get; set; }

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("remote bitmap version");
            if (Version != 1)
                throw reader.Fail("CDrwRemoteBitmap", "version " + Version + "; the loader accepts only 1");
            P1 = MimicPoint.Read(reader, "remote +0x1b0");
            P2 = MimicPoint.Read(reader, "remote +0x1b8");
            Dword = reader.U32("remote +0x1c0");
            Url = reader.WStr("remote url");
            Dword2 = reader.U32("remote +0x1f0");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            P1.Write(writer);
            P2.Write(writer);
            writer.U32(Dword);
            writer.WStr(Url);
            writer.U32(Dword2);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P1.X, Y = P1.Y };
            yield return new PathPoint { X = P2.X, Y = P2.Y };
        }
    }

    /// <summary>
    /// CDrwPipe: BYTE 1, QWORD (the width, a double), CDrwPipeBrush,
    /// DWORD segment count, segments, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawPipe : DrawObject
    {
        public byte Version { get; set; } = 1;

        public double Width { get; set; }

        public PipeBrushInfo Fill { get; set; } = new PipeBrushInfo();

        public List<MimicSegment> Segments { get; } = new List<MimicSegment>();

        internal override void ReadRecord(ArchiveReader reader)
        {
            reader.Expect(1, "pipe version");
            Width = reader.F64("pipe width");
            Fill = PipeBrushInfo.Read(reader);

            uint count = reader.U32("pipe segment count");
            if (count > 65535) throw reader.Fail("CDrwPipe", "implausible segment count " + count);
            for (uint i = 0; i < count; i++) Segments.Add(MimicSegment.Read(reader));

            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U8(Version);
            writer.F64(Width);
            Fill.Write(writer);
            writer.U32((uint)Segments.Count);
            foreach (MimicSegment segment in Segments) segment.Write(writer);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            foreach (MimicSegment segment in Segments)
            {
                foreach (MimicPoint point in segment.Points)
                    yield return new PathPoint { X = point.X, Y = point.Y };
            }
        }
    }

    /// <summary>
    /// CDrwGraph: WORD 6..9, moniker, DWORD +0x1a8,
    /// CDrwFontInfo +0x198, attribute +0x1e8, attribute +0x270, [>=8] CDrwFontInfo +0x2a0,
    /// [>=7] BYTE +0x2f0..+0x2f3, [>=9] BYTE +0x2f4, CDrwPoint +0x2f8, CDrwPoint +0x300,
    /// CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawGraph : DrawObject
    {
        public ushort Version { get; set; } = 9;

        public string Moniker { get; set; } = string.Empty;

        public uint Dword1A8 { get; set; }

        public FontInfo Font1 { get; set; } = new FontInfo();

        public GdiAttribute Attribute1 { get; set; } = new BrushInfo();

        public GdiAttribute Attribute2 { get; set; } = new BrushInfo();

        public FontInfo Font2 { get; set; }

        public byte? B2F0 { get; set; }

        public byte? B2F1 { get; set; }

        public byte? B2F2 { get; set; }

        public byte? B2F3 { get; set; }

        public byte? B2F4 { get; set; }

        public MimicPoint P2F8 { get; set; } = new MimicPoint();

        public MimicPoint P300 { get; set; } = new MimicPoint();

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("graph version");
            if (Version < 6 || Version > 9)
                throw reader.Fail("CDrwGraph", "unexpected version " + Version + ", expected 6..9");
            Moniker = reader.Moniker("graph moniker");
            Dword1A8 = reader.U32("graph +0x1a8");
            Font1 = FontInfo.Read(reader);
            Attribute1 = GdiAttribute.ReadPolymorphic(reader);
            Attribute2 = GdiAttribute.ReadPolymorphic(reader);
            if (Version >= 8) Font2 = FontInfo.Read(reader);
            if (Version >= 7)
            {
                B2F0 = reader.U8("graph +0x2f0");
                B2F1 = reader.U8("graph +0x2f1");
                B2F2 = reader.U8("graph +0x2f2");
                B2F3 = reader.U8("graph +0x2f3");
            }
            if (Version >= 9) B2F4 = reader.U8("graph +0x2f4");
            P2F8 = MimicPoint.Read(reader, "graph +0x2f8");
            P300 = MimicPoint.Read(reader, "graph +0x300");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.Moniker(Moniker);
            writer.U32(Dword1A8);
            Font1.Write(writer);
            Attribute1.Write(writer);
            Attribute2.Write(writer);
            if (Version >= 8) (Font2 ?? new FontInfo()).Write(writer);
            if (Version >= 7)
            {
                writer.U8(B2F0.GetValueOrDefault());
                writer.U8(B2F1.GetValueOrDefault());
                writer.U8(B2F2.GetValueOrDefault());
                writer.U8(B2F3.GetValueOrDefault());
            }
            if (Version >= 9) writer.U8(B2F4.GetValueOrDefault());
            P2F8.Write(writer);
            P300.Write(writer);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P2F8.X, Y = P2F8.Y };
            yield return new PathPoint { X = P300.X, Y = P300.Y };
        }
    }

    /// <summary>
    /// CDrwList: WORD 3/4, CStringW +0x190, CStringW +0x198,
    /// CDrwPoint +0x1a0, CDrwPoint +0x1a8, CDrwFontInfo +0x1b0, DWORD +0x250, DWORD +0x254,
    /// CDrwFontInfo +0x200, DWORD +0x258..+0x270, [>3] BYTE +0x274, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawList : DrawObject
    {
        public ushort Version { get; set; } = 4;

        public string Text1 { get; set; } = string.Empty;

        public string Text2 { get; set; } = string.Empty;

        public MimicPoint P1A0 { get; set; } = new MimicPoint();

        public MimicPoint P1A8 { get; set; } = new MimicPoint();

        public FontInfo Font1 { get; set; } = new FontInfo();

        public uint Dw250 { get; set; }

        public uint Dw254 { get; set; }

        public FontInfo Font2 { get; set; } = new FontInfo();

        public uint Dw258 { get; set; }

        public uint Dw25C { get; set; }

        public uint Dw260 { get; set; }

        public uint Dw264 { get; set; }

        public uint Dw268 { get; set; }

        public uint Dw26C { get; set; }

        public uint Dw270 { get; set; }

        public byte? B274 { get; set; }

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("list version");
            if (Version != 3 && Version != 4)
                throw reader.Fail("CDrwList", "unexpected version " + Version + ", expected 3 or 4");
            Text1 = reader.WStr("list text 1");
            Text2 = reader.WStr("list text 2");
            P1A0 = MimicPoint.Read(reader, "list +0x1a0");
            P1A8 = MimicPoint.Read(reader, "list +0x1a8");
            Font1 = FontInfo.Read(reader);
            Dw250 = reader.U32("list +0x250");
            Dw254 = reader.U32("list +0x254");
            Font2 = FontInfo.Read(reader);
            Dw258 = reader.U32("list +0x258");
            Dw25C = reader.U32("list +0x25c");
            Dw260 = reader.U32("list +0x260");
            Dw264 = reader.U32("list +0x264");
            Dw268 = reader.U32("list +0x268");
            Dw26C = reader.U32("list +0x26c");
            Dw270 = reader.U32("list +0x270");
            if (Version > 3) B274 = reader.U8("list +0x274");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.WStr(Text1);
            writer.WStr(Text2);
            P1A0.Write(writer);
            P1A8.Write(writer);
            Font1.Write(writer);
            writer.U32(Dw250);
            writer.U32(Dw254);
            Font2.Write(writer);
            writer.U32(Dw258);
            writer.U32(Dw25C);
            writer.U32(Dw260);
            writer.U32(Dw264);
            writer.U32(Dw268);
            writer.U32(Dw26C);
            writer.U32(Dw270);
            if (Version > 3) writer.U8(B274.GetValueOrDefault());
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P1A0.X, Y = P1A0.Y };
            yield return new PathPoint { X = P1A8.X, Y = P1A8.Y };
        }
    }

    /// <summary>
    /// CDrwButton: WORD 1/2, CDrwPoint +0x188, CDrwPoint +0x190,
    /// CDrwFontInfo +0x198, attribute +0x1e8, attribute +0x270, BYTE style, CStringW +0x300,
    /// [>=2] DWORD +0x308, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawButton : DrawObject
    {
        public ushort Version { get; set; } = 2;

        public MimicPoint P188 { get; set; } = new MimicPoint();

        public MimicPoint P190 { get; set; } = new MimicPoint();

        public FontInfo Font { get; set; } = new FontInfo();

        public GdiAttribute Attribute1 { get; set; } = new BrushInfo();

        public GdiAttribute Attribute2 { get; set; } = new BrushInfo();

        public byte Style { get; set; }

        public string Text { get; set; } = string.Empty;

        public uint? Dw308 { get; set; }

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("button version");
            if (Version != 1 && Version != 2)
                throw reader.Fail("CDrwButton", "unexpected version " + Version + ", expected 1 or 2");
            P188 = MimicPoint.Read(reader, "button +0x188");
            P190 = MimicPoint.Read(reader, "button +0x190");
            Font = FontInfo.Read(reader);
            Attribute1 = GdiAttribute.ReadPolymorphic(reader);
            Attribute2 = GdiAttribute.ReadPolymorphic(reader);
            Style = reader.U8("button style");
            Text = reader.WStr("button text");
            if (Version >= 2) Dw308 = reader.U32("button +0x308");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            P188.Write(writer);
            P190.Write(writer);
            Font.Write(writer);
            Attribute1.Write(writer);
            Attribute2.Write(writer);
            writer.U8(Style);
            writer.WStr(Text);
            if (Version >= 2) writer.U32(Dw308.GetValueOrDefault());
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P188.X, Y = P188.Y };
            yield return new PathPoint { X = P190.X, Y = P190.Y };
        }
    }

    /// <summary>
    /// CDrwAlarmList: WORD 1/3/4/5, CStringW +0x190, [>1] CStringW +0x198,
    /// [>2] DWORD n + n x item, CDrwPoint +0x1b8, CDrwPoint +0x1c0, CDrwFontInfo +0x1c8,
    /// DWORD +0x268, DWORD +0x26c, CDrwFontInfo +0x218, DWORD +0x270..+0x288,
    /// [>3] BYTE +0x28c, [>4] DWORD +0x290, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawAlarmList : DrawObject
    {
        public ushort Version { get; set; } = 5;

        public string Text1 { get; set; } = string.Empty;

        public string Text2 { get; set; }

        public List<AlarmListItem> Items { get; } = new List<AlarmListItem>();

        public MimicPoint P1B8 { get; set; } = new MimicPoint();

        public MimicPoint P1C0 { get; set; } = new MimicPoint();

        public FontInfo Font1 { get; set; } = new FontInfo();

        public uint Dw268 { get; set; }

        public uint Dw26C { get; set; }

        public FontInfo Font2 { get; set; } = new FontInfo();

        public uint Dw270 { get; set; }

        public uint Dw274 { get; set; }

        public uint Dw278 { get; set; }

        public uint Dw27C { get; set; }

        public uint Dw280 { get; set; }

        public uint Dw284 { get; set; }

        public uint Dw288 { get; set; }

        public byte? B28C { get; set; }

        public uint? Dw290 { get; set; }

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("alarm list version");
            if (Version != 1 && Version != 3 && Version != 4 && Version != 5)
                throw reader.Fail("CDrwAlarmList", "unexpected version " + Version + ", expected 1/3/4/5");
            Text1 = reader.WStr("alarm list text 1");
            if (Version > 1) Text2 = reader.WStr("alarm list text 2");
            if (Version > 2)
            {
                uint count = reader.U32("alarm item count");
                if (count > 65536) throw reader.Fail("CDrwAlarmList", "implausible item count " + count);
                for (uint i = 0; i < count; i++)
                {
                    Items.Add(new AlarmListItem
                    {
                        D8 = reader.U32("alarm item +0x8"),
                        Name = reader.WStr("alarm item name"),
                        DC = reader.U32("alarm item +0xc"),
                    });
                }
            }
            P1B8 = MimicPoint.Read(reader, "alarm +0x1b8");
            P1C0 = MimicPoint.Read(reader, "alarm +0x1c0");
            Font1 = FontInfo.Read(reader);
            Dw268 = reader.U32("alarm +0x268");
            Dw26C = reader.U32("alarm +0x26c");
            Font2 = FontInfo.Read(reader);
            Dw270 = reader.U32("alarm +0x270");
            Dw274 = reader.U32("alarm +0x274");
            Dw278 = reader.U32("alarm +0x278");
            Dw27C = reader.U32("alarm +0x27c");
            Dw280 = reader.U32("alarm +0x280");
            Dw284 = reader.U32("alarm +0x284");
            Dw288 = reader.U32("alarm +0x288");
            if (Version > 3) B28C = reader.U8("alarm +0x28c");
            if (Version > 4) Dw290 = reader.U32("alarm +0x290");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.WStr(Text1);
            if (Version > 1) writer.WStr(Text2 ?? string.Empty);
            if (Version > 2)
            {
                writer.U32((uint)Items.Count);
                foreach (AlarmListItem item in Items)
                {
                    writer.U32(item.D8);
                    writer.WStr(item.Name);
                    writer.U32(item.DC);
                }
            }
            P1B8.Write(writer);
            P1C0.Write(writer);
            Font1.Write(writer);
            writer.U32(Dw268);
            writer.U32(Dw26C);
            Font2.Write(writer);
            writer.U32(Dw270);
            writer.U32(Dw274);
            writer.U32(Dw278);
            writer.U32(Dw27C);
            writer.U32(Dw280);
            writer.U32(Dw284);
            writer.U32(Dw288);
            if (Version > 3) writer.U8(B28C.GetValueOrDefault());
            if (Version > 4) writer.U32(Dw290.GetValueOrDefault());
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P1B8.X, Y = P1B8.Y };
            yield return new PathPoint { X = P1C0.X, Y = P1C0.Y };
        }
    }

    /// <summary>
    /// CDrwPieChart: WORD 1/2, CDrwPoint +0x188, CDrwPoint +0x190,
    /// CDrwFontInfo +0x198, BYTE +0x1e8, BYTE +0x1ec, [>1] DWORD +0x1f0,
    /// BYTE slice count + slices, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawPieChart : DrawObject
    {
        public ushort Version { get; set; } = 2;

        public MimicPoint P188 { get; set; } = new MimicPoint();

        public MimicPoint P190 { get; set; } = new MimicPoint();

        public FontInfo Font { get; set; } = new FontInfo();

        public byte B1E8 { get; set; }

        public byte B1EC { get; set; }

        public uint? Dw1F0 { get; set; }

        public List<PieChartSlice> Slices { get; } = new List<PieChartSlice>();

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("pie chart version");
            if (Version != 1 && Version != 2)
                throw reader.Fail("CDrwPieChart", "unexpected version " + Version + ", expected 1 or 2");
            P188 = MimicPoint.Read(reader, "pie +0x188");
            P190 = MimicPoint.Read(reader, "pie +0x190");
            Font = FontInfo.Read(reader);
            B1E8 = reader.U8("pie +0x1e8");
            B1EC = reader.U8("pie +0x1ec");
            if (Version > 1) Dw1F0 = reader.U32("pie +0x1f0");

            byte slices = reader.U8("pie slice count");
            for (int i = 0; i < slices; i++) Slices.Add(PieChartSlice.Read(reader));

            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            P188.Write(writer);
            P190.Write(writer);
            Font.Write(writer);
            writer.U8(B1E8);
            writer.U8(B1EC);
            if (Version > 1) writer.U32(Dw1F0.GetValueOrDefault());
            writer.U8((byte)Slices.Count);
            foreach (PieChartSlice slice in Slices) slice.Write(writer);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P188.X, Y = P188.Y };
            yield return new PathPoint { X = P190.X, Y = P190.Y };
        }
    }

    /// <summary>
    /// CDrwXYPlot: WORD 1, moniker, DWORD +0x1a8, CDrwFontInfo +0x198,
    /// attribute +0x1e8, attribute +0x270, CDrwPoint +0x2a0, CDrwPoint +0x2a8,
    /// CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawXYPlot : DrawObject
    {
        public ushort Version { get; set; } = 1;

        public string Moniker { get; set; } = string.Empty;

        public uint Dword1A8 { get; set; }

        public FontInfo Font { get; set; } = new FontInfo();

        public GdiAttribute Attribute1 { get; set; } = new BrushInfo();

        public GdiAttribute Attribute2 { get; set; } = new BrushInfo();

        public MimicPoint P2A0 { get; set; } = new MimicPoint();

        public MimicPoint P2A8 { get; set; } = new MimicPoint();

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("xy plot version");
            if (Version != 1)
                throw reader.Fail("CDrwXYPlot", "unexpected version " + Version + ", the format has only version 1");
            Moniker = reader.Moniker("xy plot moniker");
            Dword1A8 = reader.U32("xy plot +0x1a8");
            Font = FontInfo.Read(reader);
            Attribute1 = GdiAttribute.ReadPolymorphic(reader);
            Attribute2 = GdiAttribute.ReadPolymorphic(reader);
            P2A0 = MimicPoint.Read(reader, "xy plot +0x2a0");
            P2A8 = MimicPoint.Read(reader, "xy plot +0x2a8");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.Moniker(Moniker);
            writer.U32(Dword1A8);
            Font.Write(writer);
            Attribute1.Write(writer);
            Attribute2.Write(writer);
            P2A0.Write(writer);
            P2A8.Write(writer);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P2A0.X, Y = P2A0.Y };
            yield return new PathPoint { X = P2A8.X, Y = P2A8.Y };
        }
    }

    /// <summary>
    /// CDrwDynagraph: WORD 2, moniker, DWORD +0x1a8,
    /// CDrwFontInfo +0x198, attribute +0x1e8, attribute +0x270, CDrwFontInfo +0x2a0,
    /// BYTE +0x2f0, CDrwPoint +0x2f8, CDrwPoint +0x300, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawDynagraph : DrawObject
    {
        public ushort Version { get; set; } = 2;

        public string Moniker { get; set; } = string.Empty;

        public uint Dword1A8 { get; set; }

        public FontInfo Font1 { get; set; } = new FontInfo();

        public GdiAttribute Attribute1 { get; set; } = new BrushInfo();

        public GdiAttribute Attribute2 { get; set; } = new BrushInfo();

        public FontInfo Font2 { get; set; } = new FontInfo();

        public byte B2F0 { get; set; }

        public MimicPoint P2F8 { get; set; } = new MimicPoint();

        public MimicPoint P300 { get; set; } = new MimicPoint();

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("dynagraph version");
            if (Version != 2)
                throw reader.Fail("CDrwDynagraph", "unexpected version " + Version + ", the writer only produces 2");
            Moniker = reader.Moniker("dynagraph moniker");
            Dword1A8 = reader.U32("dynagraph +0x1a8");
            Font1 = FontInfo.Read(reader);
            Attribute1 = GdiAttribute.ReadPolymorphic(reader);
            Attribute2 = GdiAttribute.ReadPolymorphic(reader);
            Font2 = FontInfo.Read(reader);
            B2F0 = reader.U8("dynagraph +0x2f0");
            P2F8 = MimicPoint.Read(reader, "dynagraph +0x2f8");
            P300 = MimicPoint.Read(reader, "dynagraph +0x300");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.Moniker(Moniker);
            writer.U32(Dword1A8);
            Font1.Write(writer);
            Attribute1.Write(writer);
            Attribute2.Write(writer);
            Font2.Write(writer);
            writer.U8(B2F0);
            P2F8.Write(writer);
            P300.Write(writer);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P2F8.X, Y = P2F8.Y };
            yield return new PathPoint { X = P300.X, Y = P300.Y };
        }
    }

    /// <summary>
    /// CDrwXYZPlot: WORD 1, moniker, DWORD +0x1a8, CDrwFontInfo +0x1b0,
    /// CDrwPoint +0x200, CDrwPoint +0x208, CDataTarget, CDrwObject.
    /// </summary>
    public sealed class DrawXYZPlot : DrawObject
    {
        public ushort Version { get; set; } = 1;

        public string Moniker { get; set; } = string.Empty;

        public uint Dword1A8 { get; set; }

        public FontInfo Font { get; set; } = new FontInfo();

        public MimicPoint P200 { get; set; } = new MimicPoint();

        public MimicPoint P208 { get; set; } = new MimicPoint();

        internal override void ReadRecord(ArchiveReader reader)
        {
            Version = reader.U16("xyz plot version");
            if (Version != 1)
                throw reader.Fail("CDrwXYZPlot", "unexpected version " + Version + ", the format has only version 1");
            Moniker = reader.Moniker("xyz plot moniker");
            Dword1A8 = reader.U32("xyz plot +0x1a8");
            Font = FontInfo.Read(reader);
            P200 = MimicPoint.Read(reader, "xyz plot +0x200");
            P208 = MimicPoint.Read(reader, "xyz plot +0x208");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.Moniker(Moniker);
            writer.U32(Dword1A8);
            Font.Write(writer);
            P200.Write(writer);
            P208.Write(writer);
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P200.X, Y = P200.Y };
            yield return new PathPoint { X = P208.X, Y = P208.Y };
        }
    }

    /// <summary>
    /// CDrwMap: WORD 1, CStringW +0x298, CStringW +0x2a0,
    /// DWORD +0x2a8, then the inherited CDrwList block (which writes the base blocks
    /// itself, so the map does not add another CDataTarget/CDrwObject).
    /// </summary>
    public sealed class DrawMap : DrawObject
    {
        public ushort MapVersion { get; set; } = 1;

        public string MapText1 { get; set; } = string.Empty;

        public string MapText2 { get; set; } = string.Empty;

        public uint MapDword { get; set; }

        public ushort ListVersion { get; set; } = 4;

        public string ListText1 { get; set; } = string.Empty;

        public string ListText2 { get; set; } = string.Empty;

        public MimicPoint P1A0 { get; set; } = new MimicPoint();

        public MimicPoint P1A8 { get; set; } = new MimicPoint();

        public FontInfo Font1 { get; set; } = new FontInfo();

        public uint Dw250 { get; set; }

        public uint Dw254 { get; set; }

        public FontInfo Font2 { get; set; } = new FontInfo();

        public uint Dw258 { get; set; }

        public uint Dw25C { get; set; }

        public uint Dw260 { get; set; }

        public uint Dw264 { get; set; }

        public uint Dw268 { get; set; }

        public uint Dw26C { get; set; }

        public uint Dw270 { get; set; }

        public byte? B274 { get; set; }

        internal override void ReadRecord(ArchiveReader reader)
        {
            MapVersion = reader.U16("map version");
            if (MapVersion != 1)
                throw reader.Fail("CDrwMap", "unexpected version " + MapVersion + ", the format has only version 1");
            MapText1 = reader.WStr("map text 1");
            MapText2 = reader.WStr("map text 2");
            MapDword = reader.U32("map +0x2a8");

            ListVersion = reader.U16("map list version");
            if (ListVersion != 3 && ListVersion != 4)
                throw reader.Fail("CDrwMap", "unexpected list version " + ListVersion);
            ListText1 = reader.WStr("map list text 1");
            ListText2 = reader.WStr("map list text 2");
            P1A0 = MimicPoint.Read(reader, "map list +0x1a0");
            P1A8 = MimicPoint.Read(reader, "map list +0x1a8");
            Font1 = FontInfo.Read(reader);
            Dw250 = reader.U32("map list +0x250");
            Dw254 = reader.U32("map list +0x254");
            Font2 = FontInfo.Read(reader);
            Dw258 = reader.U32("map list +0x258");
            Dw25C = reader.U32("map list +0x25c");
            Dw260 = reader.U32("map list +0x260");
            Dw264 = reader.U32("map list +0x264");
            Dw268 = reader.U32("map list +0x268");
            Dw26C = reader.U32("map list +0x26c");
            Dw270 = reader.U32("map list +0x270");
            if (ListVersion > 3) B274 = reader.U8("map list +0x274");
            ReadTargets(reader);
            ReadBaseBlock(reader);
        }

        internal override void WriteRecord(ArchiveWriter writer)
        {
            writer.U16(MapVersion);
            writer.WStr(MapText1);
            writer.WStr(MapText2);
            writer.U32(MapDword);
            writer.U16(ListVersion);
            writer.WStr(ListText1);
            writer.WStr(ListText2);
            P1A0.Write(writer);
            P1A8.Write(writer);
            Font1.Write(writer);
            writer.U32(Dw250);
            writer.U32(Dw254);
            Font2.Write(writer);
            writer.U32(Dw258);
            writer.U32(Dw25C);
            writer.U32(Dw260);
            writer.U32(Dw264);
            writer.U32(Dw268);
            writer.U32(Dw26C);
            writer.U32(Dw270);
            if (ListVersion > 3) writer.U8(B274.GetValueOrDefault());
            WriteTargets(writer);
            WriteBaseBlock(writer);
        }

        protected override IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in base.GeometryPoints()) yield return point;
            yield return new PathPoint { X = P1A0.X, Y = P1A0.Y };
            yield return new PathPoint { X = P1A8.X, Y = P1A8.Y };
        }
    }
}

