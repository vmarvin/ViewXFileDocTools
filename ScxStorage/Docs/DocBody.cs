// Body codecs of the remaining Geo SCADA file objects: the CDBArchive documents that carry a
// data grid, a logic document, a schedule or an XY plot, plus the bodies that are not decoded yet.
//
// Everything here is sequential and strict: a body is read by its declared counts and must end
// exactly at its last field, and writing replays the same fields in the same order.
using System;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Docs
{
    /// <summary>Thrown when a document body does not match the reconstructed field list.</summary>
    public sealed class DocFormatException : MimicFormatException
    {
        public DocFormatException(int offset, string what, string detail) : base(offset, what, detail)
        {
        }
    }

    /// <summary>A decoded document body.</summary>
    public interface IDocBody
    {
        /// <summary>One line summary, for the command line and diagnostics.</summary>
        string Describe { get; }

        /// <summary>Rebuilds the body byte for byte.</summary>
        byte[] ToBytes();
    }

    /// <summary>A body that is not decoded: preserved verbatim.</summary>
    public sealed class RawBody : IDocBody
    {
        public byte[] Data { get; set; } = new byte[0];

        public string Describe => "raw body (" + Data.Length + " bytes)";

        public byte[] ToBytes() => Data ?? new byte[0];
    }

    /// <summary>
    /// Body codec registry, keyed by the class name of the CDBArchive / CFileObject wrapper.
    /// An unknown class keeps its bytes (RawBody) instead of failing: the file still round-trips.
    /// </summary>
    public static class DocBodies
    {
        public static readonly string[] KnownClasses =
        {
            "CDataGrid", "CLogicST", "CLogicFBD", "CSchedule", "CFileObject",
        };

        public static IDocBody Parse(string className, byte[] body)
        {
            switch (className)
            {
                case "CDataGrid":
                    return DataGridDocBody.Parse(body);
                case "CLogicST":
                    return LogicStDocBody.Parse(body);
                case "CLogicFBD":
                    return LogicFbdDocBody.Parse(body);
                case "CSchedule":
                    return ScheduleDocBody.Parse(body);
                case "CFileObject":
                    return XYPlotDocBody.Parse(body);
                default:
                    return new RawBody { Data = body };
            }
        }
    }
}
