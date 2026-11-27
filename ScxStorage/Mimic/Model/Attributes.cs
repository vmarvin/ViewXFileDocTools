// GDI attribute blocks and the COleVariant payload used by the mimic document.
//
// Each attribute class reproduces exactly the bytes its block carries in the stream. Values whose
// meaning is not established keep the offset of the member in their name (`B28` = the byte stored
// at +0x28), so that nothing here claims a semantics that was not proven.
using System;
using System.Text;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Mimic
{
    /// <summary>
    /// A polymorphic GDI attribute: the first byte of the block is the schema version, and the
    /// serializers are disjoint on it (font 5, brush 3, pen 4). Used for the embedded sub-objects
    /// of the chart/list/button records, where only that byte identifies the class.
    /// </summary>
    public abstract class GdiAttribute
    {
        /// <summary>Schema version byte that starts the block.</summary>
        public abstract byte Version { get; }

        public abstract void Write(ArchiveWriter writer);

        /// <summary>Reads a block whose class is selected by its own version byte.</summary>
        public static GdiAttribute ReadPolymorphic(ArchiveReader reader)
        {
            byte version = reader.PeekByte("gdi attribute version");
            switch (version)
            {
                case 5:
                    return FontInfo.Read(reader);
                case 3:
                    return BrushInfo.Read(reader);
                case 4:
                    return PenInfo.Read(reader);
                default:
                    throw reader.Fail("GDI attribute",
                        "unknown attribute schema version " + version);
            }
        }
    }

    /// <summary>
    /// CDrwFontInfo, store branch:
    /// BYTE 5, CStringW name (+0x28), FLOAT (+0x30), DWORD (+0x38),
    /// BYTE packed = (char)+0x40 &lt;&lt; 4 | (byte)+0x3C, BYTE (+0x44).
    /// Both nibble sources stay packed in the single byte that is on the wire.
    /// </summary>
    public sealed class FontInfo : GdiAttribute
    {
        public override byte Version => 5;

        public string Family { get; set; } = string.Empty;

        /// <summary>The double at +0x30, written as a FLOAT.</summary>
        public float Size { get; set; }

        public uint B38 { get; set; }

        /// <summary>Packed byte: high nibble from +0x40, low nibble from +0x3C.</summary>
        public byte Packed { get; set; }

        public byte B44 { get; set; }

        /// <summary>High nibble of <see cref="Packed"/> (text alignment in the object model).</summary>
        public int Style
        {
            get => Packed >> 4;
            set => Packed = (byte)((Packed & 0x0F) | ((value & 0x0F) << 4));
        }

        public static FontInfo Read(ArchiveReader reader)
        {
            reader.Expect(5, "font version");
            var font = new FontInfo
            {
                Family = reader.WStr("font family"),
                Size = reader.F32("font size"),
                B38 = reader.U32("font +0x38"),
                Packed = reader.U8("font packed +0x3C/+0x40"),
                B44 = reader.U8("font +0x44"),
            };
            return font;
        }

        public override void Write(ArchiveWriter writer)
        {
            writer.U8(5);
            writer.WStr(Family);
            writer.F32(Size);
            writer.U32(B38);
            writer.U8(Packed);
            writer.U8(B44);
        }

        public override string ToString() => Family + " " + Size;
    }

    /// <summary>
    /// CDrwPenInfo, store branch:
    ///   BYTE version (3, or 4 when the archive version byte [2] is above 0x40),
    ///   BYTE +0x28, BYTE +0x19,
    ///   BYTE (char)+0x1c &lt;&lt; 4 | (byte)+0x20,
    ///   DWORD +0x2c,
    ///   [style 4/5/6] DWORD +0x44,
    ///   FLOAT +0x50, BYTE +0x58, +0x5c, +0x60, +0x64,
    ///   [version 4] DWORD +0x68,
    ///   BYTE +0x6c, [non-zero] DWORD +0x74,
    ///   BYTE +0x70, [non-zero] DWORD +0x78.
    /// 18 bytes fixed, 18..34 in total.
    /// </summary>
    public sealed class PenInfo : GdiAttribute
    {
        private byte _version = 3;

        public override byte Version => _version;

        public byte VersionByte
        {
            get => _version;
            set => _version = value;
        }

        public byte B28 { get; set; }
        public byte B19 { get; set; }

        /// <summary>Packed byte: high nibble is +0x1c (style), low nibble is +0x20 (kind).</summary>
        public byte StyleKind { get; set; }

        public uint D2C { get; set; }
        public uint? D44 { get; set; }
        public float F50 { get; set; }
        public byte B58 { get; set; }
        public byte B5C { get; set; }
        public byte B60 { get; set; }
        public byte B64 { get; set; }
        public uint? D68 { get; set; }
        public byte B6C { get; set; }
        public uint? D74 { get; set; }
        public byte B70 { get; set; }
        public uint? D78 { get; set; }

        public int Style
        {
            get => StyleKind >> 4;
            set => StyleKind = (byte)((StyleKind & 0x0F) | ((value & 0x0F) << 4));
        }

        public static PenInfo Read(ArchiveReader reader)
        {
            var pen = new PenInfo { _version = reader.U8("pen version") };
            if (pen._version < 3 || pen._version > 4)
                throw reader.Fail("CDrwPenInfo", "version " + pen._version +
                    ": the store branch writes 3 or 4, versions 1..2 are a legacy layout");

            pen.B28 = reader.U8("pen +0x28");
            pen.B19 = reader.U8("pen +0x19");
            pen.StyleKind = reader.U8("pen style/kind");
            pen.D2C = reader.U32("pen +0x2c");
            if (pen.Style == 4 || pen.Style == 5 || pen.Style == 6) pen.D44 = reader.U32("pen +0x44");
            pen.F50 = reader.F32("pen +0x50");
            pen.B58 = reader.U8("pen +0x58");
            pen.B5C = reader.U8("pen +0x5c");
            pen.B60 = reader.U8("pen +0x60");
            pen.B64 = reader.U8("pen +0x64");
            if (pen._version > 3) pen.D68 = reader.U32("pen +0x68");
            pen.B6C = reader.U8("pen +0x6c");
            if (pen.B6C != 0) pen.D74 = reader.U32("pen +0x74");
            pen.B70 = reader.U8("pen +0x70");
            if (pen.B70 != 0) pen.D78 = reader.U32("pen +0x78");
            return pen;
        }

        public override void Write(ArchiveWriter writer)
        {
            writer.U8(_version);
            writer.U8(B28);
            writer.U8(B19);
            writer.U8(StyleKind);
            writer.U32(D2C);
            if (Style == 4 || Style == 5 || Style == 6) writer.U32(D44.GetValueOrDefault());
            writer.F32(F50);
            writer.U8(B58);
            writer.U8(B5C);
            writer.U8(B60);
            writer.U8(B64);
            if (_version > 3) writer.U32(D68.GetValueOrDefault());
            writer.U8(B6C);
            if (B6C != 0) writer.U32(D74.GetValueOrDefault());
            writer.U8(B70);
            if (B70 != 0) writer.U32(D78.GetValueOrDefault());
        }
    }

    /// <summary>
    /// CDrwBrushInfo, store branch:
    ///   BYTE 3, BYTE +0x28, BYTE +0x19, BYTE (char)+0x1c &lt;&lt; 4 | (byte)+0x20,
    ///   DWORD +0x2c, DWORD +0x4c,
    ///   [style 4/5/6] DWORD +0x44, DWORD +0x64,
    ///   BYTE +0x6c,
    ///   [+0x28 in 4/5/6] DWORD +0x70, +0x74, +0x78.
    /// 13 bytes fixed, 13/21/25/33 in total.
    /// </summary>
    public sealed class BrushInfo : GdiAttribute
    {
        public override byte Version => 3;

        public byte B28 { get; set; }
        public byte B19 { get; set; }
        public byte StyleKind { get; set; }
        public uint D2C { get; set; }
        public uint D4C { get; set; }
        public uint? D44 { get; set; }
        public uint? D64 { get; set; }
        public byte B6C { get; set; }
        public uint? D70 { get; set; }
        public uint? D74 { get; set; }
        public uint? D78 { get; set; }

        public int Style
        {
            get => StyleKind >> 4;
            set => StyleKind = (byte)((StyleKind & 0x0F) | ((value & 0x0F) << 4));
        }

        public static BrushInfo Read(ArchiveReader reader)
        {
            reader.Expect(3, "brush version");
            var brush = new BrushInfo
            {
                B28 = reader.U8("brush +0x28"),
                B19 = reader.U8("brush +0x19"),
                StyleKind = reader.U8("brush style/kind"),
            };
            brush.D2C = reader.U32("brush +0x2c");
            brush.D4C = reader.U32("brush +0x4c");
            if (brush.Style == 4 || brush.Style == 5 || brush.Style == 6)
            {
                brush.D44 = reader.U32("brush +0x44");
                brush.D64 = reader.U32("brush +0x64");
            }
            brush.B6C = reader.U8("brush +0x6c");
            if (brush.B28 == 4 || brush.B28 == 5 || brush.B28 == 6)
            {
                brush.D70 = reader.U32("brush +0x70");
                brush.D74 = reader.U32("brush +0x74");
                brush.D78 = reader.U32("brush +0x78");
            }
            return brush;
        }

        public override void Write(ArchiveWriter writer)
        {
            writer.U8(3);
            writer.U8(B28);
            writer.U8(B19);
            writer.U8(StyleKind);
            writer.U32(D2C);
            writer.U32(D4C);
            if (Style == 4 || Style == 5 || Style == 6)
            {
                writer.U32(D44.GetValueOrDefault());
                writer.U32(D64.GetValueOrDefault());
            }
            writer.U8(B6C);
            if (B28 == 4 || B28 == 5 || B28 == 6)
            {
                writer.U32(D70.GetValueOrDefault());
                writer.U32(D74.GetValueOrDefault());
                writer.U32(D78.GetValueOrDefault());
            }
        }
    }

    /// <summary>
    /// CDrwPipeBrush (identified by the exception literal
    /// "CDrwPipeBrush"), store branch:
    ///   BYTE 1, BYTE +0x19, BYTE (+0x1c &lt;&lt; 4 | +0x20), DWORD +0x28, DWORD +0x48,
    ///   [style 4/5/6] DWORD +0x40, DWORD +0x60.
    /// 11 bytes, or 19 for the wide fill styles.
    /// </summary>
    public sealed class PipeBrushInfo : GdiAttribute
    {
        public override byte Version => 1;

        public byte B19 { get; set; }
        public byte StyleKind { get; set; }
        public uint D28 { get; set; }
        public uint D48 { get; set; }
        public uint? D40 { get; set; }
        public uint? D60 { get; set; }

        public int Style
        {
            get => StyleKind >> 4;
            set => StyleKind = (byte)((StyleKind & 0x0F) | ((value & 0x0F) << 4));
        }

        public static PipeBrushInfo Read(ArchiveReader reader)
        {
            reader.Expect(1, "pipe brush version");
            var brush = new PipeBrushInfo
            {
                B19 = reader.U8("pipe brush +0x19"),
                StyleKind = reader.U8("pipe brush style/kind"),
            };
            brush.D28 = reader.U32("pipe brush +0x28");
            brush.D48 = reader.U32("pipe brush +0x48");
            if (brush.Style == 4 || brush.Style == 5 || brush.Style == 6)
            {
                brush.D40 = reader.U32("pipe brush +0x40");
                brush.D60 = reader.U32("pipe brush +0x60");
            }
            return brush;
        }

        public override void Write(ArchiveWriter writer)
        {
            writer.U8(1);
            writer.U8(B19);
            writer.U8(StyleKind);
            writer.U32(D28);
            writer.U32(D48);
            if (Style == 4 || Style == 5 || Style == 6)
            {
                writer.U32(D40.GetValueOrDefault());
                writer.U32(D60.GetValueOrDefault());
            }
        }
    }

    /// <summary>
    /// MFC `operator&lt;&lt;(CArchive&amp;, COleVariant&amp;)`: a WORD vartype and the payload the
    /// vartype implies. The payload is kept verbatim - it is a union, so only its width and bytes
    /// are provably round-trippable.
    /// </summary>
    public sealed class Variant
    {
        /// <summary>VT_* code as stored.</summary>
        public ushort Vt { get; set; }

        /// <summary>Raw payload: for VT_BSTR a DWORD byte length followed by UTF-16 bytes.</summary>
        public byte[] Data { get; set; } = new byte[0];

        public static readonly Variant Empty = new Variant { Vt = 0, Data = new byte[0] };

        /// <summary>Number of payload bytes the vartype implies, or -1 for VT_BSTR (length-prefixed).</summary>
        private static int FixedWidth(ushort vt)
        {
            switch (vt)
            {
                case 0x0000: // VT_EMPTY
                case 0x0001: // VT_NULL
                    return 0;
                case 0x0011: // VT_UI1
                    return 1;
                case 0x0002: // VT_I2
                case 0x000B: // VT_BOOL
                case 0x0012: // VT_UI2
                    return 2;
                case 0x0003: // VT_I4
                case 0x0004: // VT_R4
                case 0x000A: // VT_ERROR
                case 0x0013: // VT_UI4
                case 0x0016: // VT_INT
                    return 4;
                case 0x0005: // VT_R8
                case 0x0006: // VT_CY
                case 0x0007: // VT_DATE
                case 0x0014: // VT_I8
                case 0x0015: // VT_UI8
                    return 8;
                case 0x0008: // VT_BSTR
                    return -1;
                default:
                    return -2;
            }
        }

        public static Variant Read(ArchiveReader reader, string label)
        {
            ushort vt = reader.U16(label + ".vt");
            int width = FixedWidth(vt);
            if (width == -2)
                throw reader.Fail(label + ".vt", "unsupported VARIANT type 0x" + vt.ToString("X4"));

            if (width < 0)
            {
                uint byteLength = reader.U32(label + ".len");
                if (byteLength > 1u << 20)
                    throw reader.Fail(label + ".len", "implausible BSTR length " + byteLength);
                var data = new byte[4 + (int)byteLength];
                data[0] = (byte)byteLength;
                data[1] = (byte)(byteLength >> 8);
                data[2] = (byte)(byteLength >> 16);
                data[3] = (byte)(byteLength >> 24);
                Buffer.BlockCopy(reader.Raw((int)byteLength, label), 0, data, 4, (int)byteLength);
                return new Variant { Vt = vt, Data = data };
            }

            return new Variant { Vt = vt, Data = width == 0 ? new byte[0] : reader.Raw(width, label) };
        }

        public void Write(ArchiveWriter writer)
        {
            writer.U16(Vt);
            if (Vt == 0x0008)
            {
                uint byteLength = Data.Length >= 4
                    ? (uint)(Data[0] | (Data[1] << 8) | (Data[2] << 16) | (Data[3] << 24))
                    : 0;
                writer.U32(byteLength);
                byte[] body = new byte[byteLength];
                Buffer.BlockCopy(Data, 4, body, 0, Math.Min((int)byteLength, Math.Max(0, Data.Length - 4)));
                writer.Raw(body);
                return;
            }
            writer.Raw(Data);
        }

        /// <summary>Decodes the payload to the closest .NET value (null for EMPTY/NULL).</summary>
        public object Value
        {
            get
            {
                switch (Vt)
                {
                    case 0x0000:
                    case 0x0001:
                        return null;
                    case 0x0011:
                        return Data.Length >= 1 ? (object)Data[0] : 0;
                    case 0x0002:
                        return BitConverter.ToInt16(Data, 0);
                    case 0x000B:
                        return BitConverter.ToInt16(Data, 0) != 0;
                    case 0x0012:
                        return BitConverter.ToUInt16(Data, 0);
                    case 0x0003:
                    case 0x0016:
                        return BitConverter.ToInt32(Data, 0);
                    case 0x0004:
                        return BitConverter.ToSingle(Data, 0);
                    case 0x000A:
                        return BitConverter.ToInt32(Data, 0);
                    case 0x0013:
                        return BitConverter.ToUInt32(Data, 0);
                    case 0x0005:
                        return BitConverter.ToDouble(Data, 0);
                    case 0x0006:
                    case 0x0014:
                        return BitConverter.ToInt64(Data, 0);
                    case 0x0007:
                        return DateTime.FromOADate(BitConverter.ToDouble(Data, 0));
                    case 0x0015:
                        return BitConverter.ToUInt64(Data, 0);
                    case 0x0008:
                        return Data.Length >= 4
                            ? Encoding.Unicode.GetString(Data, 4, Math.Max(0, Data.Length - 4))
                            : string.Empty;
                    default:
                        return null;
                }
            }
        }

        /// <summary>Builds a variant of <paramref name="vt"/> around the serialized form of a value.</summary>
        public static Variant FromValue(ushort vt, object value)
        {
            byte[] data;
            switch (vt)
            {
                case 0x0000:
                case 0x0001:
                    data = new byte[0];
                    break;
                case 0x0011:
                    data = new[] { Convert.ToByte(value) };
                    break;
                case 0x0002:
                    data = BitConverter.GetBytes(Convert.ToInt16(value));
                    break;
                case 0x000B:
                    data = BitConverter.GetBytes((short)(Convert.ToBoolean(value) ? -1 : 0));
                    break;
                case 0x0012:
                    data = BitConverter.GetBytes(Convert.ToUInt16(value));
                    break;
                case 0x0003:
                case 0x0016:
                case 0x000A:
                    data = BitConverter.GetBytes(Convert.ToInt32(value));
                    break;
                case 0x0004:
                    data = BitConverter.GetBytes(Convert.ToSingle(value));
                    break;
                case 0x0013:
                    data = BitConverter.GetBytes(Convert.ToUInt32(value));
                    break;
                case 0x0005:
                    data = BitConverter.GetBytes(Convert.ToDouble(value));
                    break;
                case 0x0006:
                case 0x0014:
                    data = BitConverter.GetBytes(Convert.ToInt64(value));
                    break;
                case 0x0007:
                    data = BitConverter.GetBytes(Convert.ToDateTime(value).ToOADate());
                    break;
                case 0x0015:
                    data = BitConverter.GetBytes(Convert.ToUInt64(value));
                    break;
                case 0x0008:
                {
                    string text = Convert.ToString(value) ?? string.Empty;
                    data = new byte[4 + text.Length * 2];
                    int length = text.Length * 2;
                    data[0] = (byte)length;
                    data[1] = (byte)(length >> 8);
                    data[2] = (byte)(length >> 16);
                    data[3] = (byte)(length >> 24);
                    Encoding.Unicode.GetBytes(text, 0, text.Length, data, 4);
                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(vt),
                        "unsupported VARIANT type 0x" + vt.ToString("X4"));
            }
            return new Variant { Vt = vt, Data = data };
        }

        public override string ToString() => "VT_" + Vt.ToString("X4") + " " + Value;
    }
}
