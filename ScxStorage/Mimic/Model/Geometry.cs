// Small value types shared by the drawing objects: points, path points, polyline segments and
// the CDataTarget animation list.
using System;
using System.Collections.Generic;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Mimic
{
    /// <summary>
    /// CDrwPoint: BYTE version, [version 1: one extra byte], LONG x,
    /// LONG y. The version and the extra byte are preserved so ancient documents round-trip.
    /// </summary>
    public sealed class MimicPoint
    {
        public byte Version { get; set; } = 2;

        /// <summary>Only present when <see cref="Version"/> is 1.</summary>
        public byte Extra { get; set; }

        public int X { get; set; }

        public int Y { get; set; }

        public MimicPoint()
        {
        }

        public MimicPoint(int x, int y)
        {
            X = x;
            Y = y;
        }

        public static MimicPoint Read(ArchiveReader reader, string what)
        {
            var point = new MimicPoint { Version = reader.U8(what + " version") };
            if (point.Version == 1) point.Extra = reader.U8(what + " flag");
            else if (point.Version != 2)
                throw reader.Fail(what, "unexpected point version " + point.Version);
            point.X = reader.I32(what + " x");
            point.Y = reader.I32(what + " y");
            return point;
        }

        public void Write(ArchiveWriter writer)
        {
            writer.U8(Version);
            if (Version == 1) writer.U8(Extra);
            writer.I32(X);
            writer.I32(Y);
        }

        public override string ToString() => "(" + X + "," + Y + ")";
    }

    /// <summary>
    /// One element of CDrwPath. CDrwPath stores raw LONG pairs - there is no per-point version
    /// byte, unlike CDrwPoint.
    /// </summary>
    public sealed class PathPoint
    {
        public int X { get; set; }

        public int Y { get; set; }

        public override string ToString() => "(" + X + "," + Y + ")";
    }

    /// <summary>
    /// CDrwSegment: BYTE 3, BYTE (style &lt;&lt; 4 | pointCount),
    /// then pointCount CDrwPoint values.
    /// </summary>
    public sealed class MimicSegment
    {
        public byte Version { get; set; } = 3;

        /// <summary>Packed byte: high nibble is <see cref="Style"/>, low nibble the point count.</summary>
        public byte Packed { get; set; }

        public List<MimicPoint> Points { get; } = new List<MimicPoint>();

        public int Style
        {
            get => Packed >> 4;
            set => Packed = (byte)((Packed & 0x0F) | ((value & 0x0F) << 4));
        }

        /// <summary>Point count actually stored in the low nibble of the packed byte.</summary>
        public int StoredPointCount => Packed & 0x0F;

        public static MimicSegment Read(ArchiveReader reader)
        {
            var segment = new MimicSegment();
            reader.Expect(3, "segment version");
            segment.Packed = reader.U8("segment style/count");
            int count = segment.Packed & 0x0F;
            for (int i = 0; i < count; i++) segment.Points.Add(MimicPoint.Read(reader, "segment point"));
            return segment;
        }

        public void Write(ArchiveWriter writer)
        {
            writer.U8(3);
            writer.U8((byte)((Packed & 0xF0) | (Points.Count & 0x0F)));
            foreach (MimicPoint point in Points) point.Write(writer);
        }

        public override string ToString() => "segment style=" + Style + " points=" + Points.Count;
    }

    /// <summary>
    /// One CDataTarget entry:
    /// DWORD byteLength, that many bytes, CStringW name, WORD, DWORD, DWORD.
    /// The bytes in front are a serialized inner animation whose class is not reconstructed, so
    /// they are kept verbatim.
    /// </summary>
    public sealed class Animation
    {
        public byte[] Data { get; set; } = new byte[0];

        public string Name { get; set; } = string.Empty;

        public ushort B { get; set; }

        public uint C { get; set; }

        public uint Rate { get; set; }

        public override string ToString() => Name + " [" + Data.Length + " bytes]";
    }

    /// <summary>
    /// CDataTarget, store branch:
    /// WORD version (0x0F/0x10/0x11), DWORD count, count x animation.
    /// </summary>
    public sealed class AnimationList
    {
        public ushort Version { get; set; } = 0x0F;

        public List<Animation> Items { get; } = new List<Animation>();

        public static AnimationList Read(ArchiveReader reader)
        {
            var list = new AnimationList { Version = reader.U16("targets version") };
            if (list.Version != 0x0F && list.Version != 0x10 && list.Version != 0x11)
                throw reader.Fail("targets", "unexpected CDataTarget version 0x" + list.Version.ToString("X"));

            uint count = reader.U32("targets count");
            if (count > 65536) throw reader.Fail("targets", "implausible animation count " + count);
            for (uint i = 0; i < count; i++) list.Items.Add(ReadAnimation(reader));
            return list;
        }

        private static Animation ReadAnimation(ArchiveReader reader)
        {
            uint length = reader.U32("animation blob length");
            if (length > 1u << 20) throw reader.Fail("animation", "implausible blob length " + length);
            var animation = new Animation { Data = reader.Raw((int)length, "animation blob") };
            animation.Name = reader.WStr("animation name");
            animation.B = reader.U16("animation word");
            animation.C = reader.U32("animation dword");
            animation.Rate = reader.U32("animation rate");
            return animation;
        }

        public void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.U32((uint)Items.Count);
            foreach (Animation animation in Items)
            {
                writer.U32((uint)animation.Data.Length);
                writer.Raw(animation.Data);
                writer.WStr(animation.Name);
                writer.U16(animation.B);
                writer.U32(animation.C);
                writer.U32(animation.Rate);
            }
        }

        public override string ToString() => Items.Count + " animation(s)";
    }
}
