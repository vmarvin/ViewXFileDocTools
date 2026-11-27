// CDrwObject - the abstract base of every drawing object of a mimic, its `Serialize` tail and the
// layer attribute header.
//
// CDrwObject, store branch:
//   BYTE 9,
//   CStringW name,
//   BYTE visible,
//   CDrwPickMenu (WORD 3, WORD 1, DWORD n, n x (BYTE, item), CStringW, BYTE),
//   CStringW second string,
//   BYTE kind,
//   CDrwPath (WORD 1, DWORD n, n x (LONG x, LONG y)),
//   [path not empty] QWORD, QWORD, QWORD, BYTE.
using System;
using System.Collections.Generic;
using ScxStorage.Json;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Mimic
{
    /// <summary>DrwType values, identical to the COM enumeration of the ViewX object library.</summary>
    public enum DrwType
    {
        DrwGroup = 0,
        DrwPolyline = 1,
        DrwText = 2,
        DrwEmbeddedMimic = 3,
        DrwOLE = 4,
        DrwDeleted = 5,
        DrwImage = 6,
        DrwHLink = 7,
        DrwRemoteImage = 8,
        DrwEmbeddedGraph = 9,
        DrwEmbeddedList = 10,
        DrwButton = 11,
        DrwEmbeddedAlarmList = 12,
        DrwPieChart = 13,
        DrwPipe = 14,
        DrwEmbeddedXYPlot = 15,
        DrwEmbeddedDynagraph = 16,
        DrwEmbeddedXYZPlot = 17,
        DrwMap = 18,
        DrwMax = 19,
    }

    /// <summary>The three QWORDs and the flag CDrwObject writes after a non-empty path.</summary>
    public sealed class ExtentData
    {
        public ulong A { get; set; }

        public ulong B { get; set; }

        public ulong C { get; set; }

        public byte Flag { get; set; }
    }

    /// <summary>One entry of the layer attribute map (key plus the attribute object).</summary>
    public sealed class LayerAttribute
    {
        /// <summary>Map key; it also selects the attribute class (see <see cref="LayerHeader"/>).</summary>
        public uint Key { get; set; }

        public GdiAttribute Value { get; set; }
    }

    /// <summary>
    /// The extended group header a *layer* carries (CDrwGroup with this+0xd0 == 0):
    ///   BYTE nsub, nsub x (DWORD key, attribute),
    ///   DWORD +0x1d8, CStringW +0x1e0, QWORD +0x1e8, DWORD +0x1f0, DWORD +0x1f4,
    ///   BYTE +0x1f8, BYTE +0x1f9,
    ///   BYTE paletteCount, paletteCount x DWORD.
    /// The string at +0x1e0 is the layer name shown by ViewX ("Background", "Header", ...).
    /// </summary>
    public sealed class LayerHeader
    {
        public const uint KeyBrush0 = 0x8001011D;
        public const uint KeyBrush1 = 0x8001011E;
        public const uint KeyBrush2 = 0x80010140;
        public const uint KeyBrush3 = 0x80010141;
        public const uint KeyBrush4 = 0x80010142;
        public const uint KeyPen0 = 0x8001011F;
        public const uint KeyPen1 = 0x8001015D;
        public const uint KeyFont0 = 0x80010120;
        public const uint KeyFont1 = 0x80010143;
        public const uint KeyPipeBrush = 0x8001014D;

        public List<LayerAttribute> Attributes { get; } = new List<LayerAttribute>();

        public uint D1 { get; set; }

        public string Name { get; set; } = string.Empty;

        public ulong Q1 { get; set; }

        public uint D2 { get; set; }

        public uint D3 { get; set; }

        public byte B1 { get; set; }

        public byte B2 { get; set; }

        public List<uint> Palette { get; } = new List<uint>();

        public static LayerHeader Read(ArchiveReader reader)
        {
            var header = new LayerHeader();

            byte count = reader.U8("layer.subCount");
            for (int i = 0; i < count; i++)
            {
                uint key = reader.U32("layer.subKey");
                header.Attributes.Add(new LayerAttribute { Key = key, Value = ReadAttribute(reader, key) });
            }

            header.D1 = reader.U32("layer.d1");
            header.Name = reader.WStr("layer name");
            header.Q1 = reader.U64("layer.q1");
            header.D2 = reader.U32("layer.d2");
            header.D3 = reader.U32("layer.d3");
            header.B1 = reader.U8("layer.b1");
            header.B2 = reader.U8("layer.b2");

            byte paletteCount = reader.U8("layer.paletteCount");
            for (int i = 0; i < paletteCount; i++) header.Palette.Add(reader.U32("layer.palette"));
            return header;
        }

        private static GdiAttribute ReadAttribute(ArchiveReader reader, uint key)
        {
            switch (key)
            {
                case KeyBrush0:
                case KeyBrush1:
                case KeyBrush2:
                case KeyBrush3:
                case KeyBrush4:
                    return BrushInfo.Read(reader);
                case KeyPen0:
                case KeyPen1:
                    return PenInfo.Read(reader);
                case KeyFont0:
                case KeyFont1:
                    return FontInfo.Read(reader);
                case KeyPipeBrush:
                    return PipeBrushInfo.Read(reader);
                default:
                    throw reader.Fail("layer attribute",
                        "key 0x" + key.ToString("X8") + " has no known drawing object");
            }
        }

        public void Write(ArchiveWriter writer)
        {
            writer.U8((byte)Attributes.Count);
            foreach (LayerAttribute attribute in Attributes)
            {
                writer.U32(attribute.Key);
                attribute.Value.Write(writer);
            }
            writer.U32(D1);
            writer.WStr(Name);
            writer.U64(Q1);
            writer.U32(D2);
            writer.U32(D3);
            writer.U8(B1);
            writer.U8(B2);
            writer.U8((byte)Palette.Count);
            foreach (uint colour in Palette) writer.U32(colour);
        }
    }

    /// <summary>
    /// One drawing object. The concrete record is read and written by the derived class in exactly
    /// the order its `Serialize` produces; the shared tail (CDataTarget and this base block) is
    /// written by the helpers here, at the position each class puts it.
    /// </summary>
    public abstract class DrawObject
    {
        /// <summary>The DrwType tag the parent wrote in front of the record.</summary>
        public DrwType Type { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>The visibility byte, kept verbatim (ViewX exposes it as a boolean).</summary>
        public byte VisibleFlags { get; set; } = 1;

        public PickMenu PickMenu { get; set; } = new PickMenu();

        /// <summary>The second CStringW of the base block (the tooltip text in ViewX).</summary>
        public string ExtraText { get; set; } = string.Empty;

        public byte Kind { get; set; }

        /// <summary>CDrwPath content: raw LONG pairs, no per-point version byte.</summary>
        public List<PathPoint> Path { get; } = new List<PathPoint>();

        /// <summary>Present only when <see cref="Path"/> is not empty.</summary>
        public ExtentData Extents { get; set; }

        /// <summary>CDataTarget animation block; null when the class writes none.</summary>
        public AnimationList Animations { get; set; }

        /// <summary>Owning group (or null for a top-level layer). Not serialized.</summary>
        [JsonIgnore]
        public DrawGroup Parent { get; set; }

        /// <summary>Name of the reconstructed CDrw class, for diagnostics and the JSON discriminator.</summary>
        [JsonIgnore]
        public virtual string ClassName
        {
            get
            {
                string name = GetType().Name;
                return name.StartsWith("Draw", StringComparison.Ordinal) ? "CDrw" + name.Substring(4) : name;
            }
        }

        [JsonIgnore]
        public bool Visible
        {
            get => VisibleFlags != 0;
            set => VisibleFlags = value ? (byte)1 : (byte)0;
        }

        // ---------------------------------------------------------------- record io

        /// <summary>Reads the class specific part plus the tail blocks in this class' order.</summary>
        internal abstract void ReadRecord(ArchiveReader reader);

        /// <summary>Writes the record body (the DrwType tag is written by the parent).</summary>
        internal abstract void WriteRecord(ArchiveWriter writer);

        /// <summary>Writes the record including its DrwType tag, as a parent group does.</summary>
        public void Write(ArchiveWriter writer)
        {
            writer.U32((uint)Type);
            WriteRecord(writer);
        }

        public byte[] ToArray()
        {
            var writer = new ArchiveWriter();
            Write(writer);
            return writer.ToArray();
        }

        // ---------------------------------------------------------------- shared blocks

        protected void ReadTargets(ArchiveReader reader)
        {
            Animations = AnimationList.Read(reader);
        }

        protected void WriteTargets(ArchiveWriter writer)
        {
            (Animations ?? new AnimationList()).Write(writer);
        }

        protected void ReadBaseBlock(ArchiveReader reader)
        {
            reader.Expect(9, "CDrwObject version");
            Name = reader.WStr("object name");
            VisibleFlags = reader.U8("object visible");
            PickMenu = PickMenu.Read(reader);
            ExtraText = reader.WStr("object text2");
            Kind = reader.U8("object kind");

            reader.Expect((ushort)1, "path version");
            uint count = reader.U32("path count");
            if (count > 1000000) throw reader.Fail("path", "implausible point count " + count);
            for (uint i = 0; i < count; i++)
            {
                int x = reader.I32("path x");
                int y = reader.I32("path y");
                Path.Add(new PathPoint { X = x, Y = y });
            }

            if (count > 0)
            {
                Extents = new ExtentData
                {
                    A = reader.U64("object extents.a"),
                    B = reader.U64("object extents.b"),
                    C = reader.U64("object extents.c"),
                    Flag = reader.U8("object extents.flag"),
                };
            }
        }

        protected void WriteBaseBlock(ArchiveWriter writer)
        {
            writer.U8(9);
            writer.WStr(Name);
            writer.U8(VisibleFlags);
            (PickMenu ?? new PickMenu()).Write(writer);
            writer.WStr(ExtraText);
            writer.U8(Kind);

            writer.U16(1);
            writer.U32((uint)Path.Count);
            foreach (PathPoint point in Path)
            {
                writer.I32(point.X);
                writer.I32(point.Y);
            }

            if (Path.Count > 0)
            {
                ExtentData extents = Extents ?? new ExtentData();
                writer.U64(extents.A);
                writer.U64(extents.B);
                writer.U64(extents.C);
                writer.U8(extents.Flag);
            }
        }

        // ---------------------------------------------------------------- geometry

        /// <summary>Points that define the object's bounding box, in drawing coordinates.</summary>
        protected virtual IEnumerable<PathPoint> GeometryPoints()
        {
            foreach (PathPoint point in Path) yield return point;
        }

        /// <summary>
        /// The rectangle ViewX reports as X1/Y1/X2/Y2. Derived from the object's own geometry,
        /// because that is what the object model derives it from as well.
        /// </summary>
        public virtual void GetBounds(out int x1, out int y1, out int x2, out int y2)
        {
            x1 = y1 = x2 = y2 = 0;
            bool any = false;
            foreach (PathPoint point in GeometryPoints())
            {
                if (!any)
                {
                    x1 = x2 = point.X;
                    y1 = y2 = point.Y;
                    any = true;
                    continue;
                }
                if (point.X < x1) x1 = point.X;
                if (point.X > x2) x2 = point.X;
                if (point.Y < y1) y1 = point.Y;
                if (point.Y > y2) y2 = point.Y;
            }
        }

        /// <summary>Adds a point to the bounding box computation.</summary>
        protected static void Include(ref int x1, ref int y1, ref int x2, ref int y2, ref bool any, int x, int y)
        {
            if (!any)
            {
                x1 = x2 = x;
                y1 = y2 = y;
                any = true;
                return;
            }
            if (x < x1) x1 = x;
            if (x > x2) x2 = x;
            if (y < y1) y1 = y;
            if (y > y2) y2 = y;
        }

        /// <summary>Depth first enumeration of this object and, for groups, every child.</summary>
        public virtual IEnumerable<DrawObject> SelfAndDescendants()
        {
            yield return this;
        }

        public override string ToString() => ClassName + " '" + Name + "'";
    }
}


