// One entry point for both document kinds Geo SCADA stores as "file objects": a mimic
// (CMimic / CMimicDoc) and a graph (CGraph / CGraphDoc). The kind is detected from the bytes, so
// callers do not have to know which one they have.
using System;
using System.IO;
using ScxStorage.Graph;
using ScxStorage.Json;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Storage
{
    /// <summary>Which kind of drawing document a file holds.</summary>
    public enum DocumentKind
    {
        /// <summary>A mimic: CMimicDoc with layers and drawing objects.</summary>
        Mimic,

        /// <summary>A graph: CGraphDoc with axes and traces.</summary>
        Graph,

        /// <summary>
        /// One of the remaining file objects: CDBArchive documents (data grid, logic, schedule),
        /// Python programs, data tables and XY plots.
        /// </summary>
        Other,
    }

    /// <summary>A mimic or graph document, detected and loaded from a file or from memory.</summary>
    public sealed class ScxDocument
    {
        public DocumentKind Kind { get; private set; }

        /// <summary>The mimic, when <see cref="Kind"/> is <see cref="DocumentKind.Mimic"/>.</summary>
        public MimicFile Mimic { get; private set; }

        /// <summary>The graph, when <see cref="Kind"/> is <see cref="DocumentKind.Graph"/>.</summary>
        public GraphFile Graph { get; private set; }

        /// <summary>The document, when <see cref="Kind"/> is <see cref="DocumentKind.Other"/>.</summary>
        public DocFile Other { get; private set; }

        /// <summary>Path this document was opened from or last saved to.</summary>
        public string SavedPath { get; private set; }

        public static ScxDocument Open(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));

            if (string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                return FromJson(File.ReadAllText(path), path);
            if (string.Equals(Path.GetExtension(path), ".sde", StringComparison.OrdinalIgnoreCase))
                return new ScxDocument { Kind = DocumentKind.Mimic, Mimic = MimicFile.Open(path), SavedPath = path };

            return FromBytes(File.ReadAllBytes(path), path);
        }

        public static ScxDocument FromBytes(byte[] data, string path = null)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            if (GraphContentStream.LooksLikeContainer(data))
            {
                GraphFile graph = GraphFile.FromBytes(data, path);
                return new ScxDocument { Kind = DocumentKind.Graph, Graph = graph, SavedPath = path };
            }

            if (MimicContentStream.LooksLikeContentStream(data))
            {
                MimicFile mimic = MimicFile.FromContent(MimicContentStream.FromBytes(data));
                return new ScxDocument { Kind = DocumentKind.Mimic, Mimic = mimic, SavedPath = path };
            }

            if (data.Length >= 2 && BitConverter.ToUInt16(data, 0) == GraphDocument.CurrentVersion)
            {
                GraphFile graph = GraphFile.FromBytes(data, path);
                return new ScxDocument { Kind = DocumentKind.Graph, Graph = graph, SavedPath = path };
            }

            if (DocFile.LooksLike(data))
            {
                DocFile other = DocFile.FromBytes(data, path);
                return new ScxDocument { Kind = DocumentKind.Other, Other = other, SavedPath = path };
            }

            throw new MimicFormatException(0, "document",
                "not a mimic content stream, a graph document or a known file object");
        }

        /// <summary>Reads a JSON document of either kind and dispatches on its "format" member.</summary>
        public static ScxDocument FromJson(string json, string path = null)
        {
            JsonValue root = JsonValue.Parse(json);
            JsonValue format = root["format"];
            string id = format != null && format.Kind == JsonKind.String ? format.StringValue : null;

            if (id == GraphJson.FormatId)
                return new ScxDocument
                {
                    Kind = DocumentKind.Graph,
                    Graph = GraphFile.FromJson(json, path),
                    SavedPath = path,
                };
            if (id == DocJson.FormatId)
                return new ScxDocument
                {
                    Kind = DocumentKind.Other,
                    Other = DocJson.Deserialize(json),
                    SavedPath = path,
                };
            if (id == MimicJson.FormatId)
                return new ScxDocument
                {
                    Kind = DocumentKind.Mimic,
                    Mimic = MimicFile.FromContent(MimicContentStream.FromDocument(
                        MimicJson.Deserialize(json), null)),
                    SavedPath = path,
                };
            throw new FormatException("unknown document format '" + id + "'");
        }

        /// <summary>Reads the content stream a live server returned (mimic or graph).</summary>
        public static ScxDocument FromServerStream(Stream stream, string fullName = null)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            var memory = stream as MemoryStream;
            byte[] data = memory != null ? memory.ToArray() : ReadAll(stream);
            return FromBytes(data, fullName);
        }

        private static byte[] ReadAll(Stream stream)
        {
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return buffer.ToArray();
            }
        }

        public byte[] ToBytes()
        {
            switch (Kind)
            {
                case DocumentKind.Graph:
                    return Graph.ToBytes();
                case DocumentKind.Other:
                    return Other.ToBytes();
                default:
                    return Mimic.ToBytes();
            }
        }

        public void Save(string path = null)
        {
            path = path ?? SavedPath;
            if (path == null) throw new ArgumentNullException(nameof(path));
            File.WriteAllBytes(path, ToBytes());
            SavedPath = path;
        }

        /// <summary>One line describing the document, for command line output.</summary>
        public string Summary()
        {
            switch (Kind)
            {
                case DocumentKind.Graph: return Graph.ToString();
                case DocumentKind.Other: return Other.ToString();
                default: return Mimic.Document.ToString();
            }
        }

        public override string ToString()
        {
            string prefix = Kind == DocumentKind.Graph ? "graph: " :
                            Kind == DocumentKind.Other ? "file object: " : "mimic: ";
            return prefix + Summary();
        }
    }
}
