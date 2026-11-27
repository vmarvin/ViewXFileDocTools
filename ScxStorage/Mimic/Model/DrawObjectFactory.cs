// Creates the right drawing object for a DrwType tag,
// and reads the layer form of a group (no DrwType tag, extended header).
using System;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Mimic
{
    /// <summary>DrwType to class mapping of CDrwGroup.</summary>
    public static class DrawObjectFactory
    {
        /// <summary>Creates an empty instance of the class that <paramref name="type"/> selects.</summary>
        public static DrawObject Create(DrwType type)
        {
            switch (type)
            {
                case DrwType.DrwGroup: return new DrawGroup();
                case DrwType.DrwPolyline: return new DrawPolyline();
                case DrwType.DrwText: return new DrawText();
                case DrwType.DrwEmbeddedMimic: return new DrawEmbeddedMimic();
                case DrwType.DrwOLE: return new DrawOle();
                case DrwType.DrwDeleted: return new DrawDeleted();
                case DrwType.DrwImage: return new DrawLocalBitmap();
                case DrwType.DrwRemoteImage: return new DrawRemoteBitmap();
                case DrwType.DrwEmbeddedGraph: return new DrawGraph();
                case DrwType.DrwEmbeddedList: return new DrawList();
                case DrwType.DrwButton: return new DrawButton();
                case DrwType.DrwEmbeddedAlarmList: return new DrawAlarmList();
                case DrwType.DrwPieChart: return new DrawPieChart();
                case DrwType.DrwPipe: return new DrawPipe();
                case DrwType.DrwEmbeddedXYPlot: return new DrawXYPlot();
                case DrwType.DrwEmbeddedDynagraph: return new DrawDynagraph();
                case DrwType.DrwEmbeddedXYZPlot: return new DrawXYZPlot();
                case DrwType.DrwMap: return new DrawMap();
                case DrwType.DrwHLink:
                    throw new MimicFormatException(0, "object type",
                        "DrwType 7 (DrwHLink) selects no drawing object");
                default:
                    throw new MimicFormatException(0, "object type",
                        "DrwType " + (int)type + " selects no drawing object");
            }
        }

        /// <summary>Reads one record whose DrwType tag has already been consumed.</summary>
        public static DrawObject Read(ArchiveReader reader, DrwType type, DrawGroup parent)
        {
            DrawObject o = Create(type);
            o.Type = type;
            o.Parent = parent;
            o.ReadRecord(reader);
            return o;
        }

        /// <summary>
        /// Reads a layer: CDrwImage calls the group's virtual Serialize directly, without a
        /// DrwType tag, and a layer has no parent group, so it always carries the extended header.
        /// </summary>
        public static DrawGroup ReadLayer(ArchiveReader reader)
        {
            var layer = new DrawGroup { Type = DrwType.DrwGroup, Header = new LayerHeader() };
            layer.ReadRecord(reader);
            return layer;
        }
    }
}
