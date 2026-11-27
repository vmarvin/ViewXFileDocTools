// A graph document as a file: the CFileObject container, a bare body, or JSON - behind one API,
// mirroring MimicFile for mimics.
using System;
using System.IO;
using System.Text;
using ScxStorage.Graph;
using ScxStorage.Json;

namespace ScxStorage.Storage
{
    /// <summary>On-disk representation of a graph document.</summary>
    public enum GraphFileFormat
    {
        /// <summary>CFileObject container, as served by GetDocumentContent (".doc").</summary>
        Container,

        /// <summary>Bare CGraphDoc archive without the container.</summary>
        Body,

        /// <summary>JSON document model (".json").</summary>
        Json,
    }

    /// <summary>A graph document loaded from one of the supported storage forms.</summary>
    public sealed class GraphFile
    {
        public GraphFileFormat Format { get; private set; }

        /// <summary>The container, when the document came from one.</summary>
        public GraphContentStream Content { get; private set; }

        public GraphDocument Document { get; private set; }

        /// <summary>Path this file was opened from or last saved to.</summary>
        public string SavedPath { get; private set; }

        public static GraphFileFormat DetectFormat(string path)
        {
            if (string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                return GraphFileFormat.Json;
            using (var stream = File.OpenRead(path))
            {
                var head = new byte[6];
                int read = stream.Read(head, 0, head.Length);
                if (read >= 4 && GraphContentStream.LooksLikeContainer(head)) return GraphFileFormat.Container;
                if (read >= 2 && head[0] == 0x10 && head[1] == 0x00) return GraphFileFormat.Body;
            }
            return GraphFileFormat.Container;
        }

        public static GraphFile Open(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            GraphFileFormat format = DetectFormat(path);
            switch (format)
            {
                case GraphFileFormat.Json:
                    return FromJson(File.ReadAllText(path), path);
                case GraphFileFormat.Body:
                {
                    byte[] body = File.ReadAllBytes(path);
                    return new GraphFile
                    {
                        Format = GraphFileFormat.Body,
                        Document = GraphDocumentReader.Read(body),
                        SavedPath = path,
                    };
                }
                default:
                {
                    GraphContentStream container = GraphContentStream.FromFile(path);
                    return new GraphFile
                    {
                        Format = GraphFileFormat.Container,
                        Content = container,
                        Document = container.Document,
                        SavedPath = path,
                    };
                }
            }
        }

        /// <summary>Loads a container or a bare body from memory.</summary>
        public static GraphFile FromBytes(byte[] data, string path = null)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (GraphContentStream.LooksLikeContainer(data))
            {
                GraphContentStream container = GraphContentStream.FromBytes(data);
                return new GraphFile
                {
                    Format = GraphFileFormat.Container,
                    Content = container,
                    Document = container.Document,
                    SavedPath = path,
                };
            }

            if (data.Length >= 2 && BitConverter.ToUInt16(data, 0) == GraphDocument.CurrentVersion)
            {
                return new GraphFile
                {
                    Format = GraphFileFormat.Body,
                    Document = GraphDocumentReader.Read(data),
                    SavedPath = path,
                };
            }

            throw new GraphFormatException(0, "input", "not a CGraphDoc container or body");
        }

        public static GraphFile FromJson(string json, string path = null)
        {
            return new GraphFile
            {
                Format = GraphFileFormat.Json,
                Document = GraphJson.Deserialize(json),
                SavedPath = path,
            };
        }

        /// <summary>Wraps a document that has no cache descriptor yet.</summary>
        public static GraphFile FromDocument(GraphDocument document, byte[] trailer = null)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (trailer != null && trailer.Length > 0)
            {
                GraphContentStream container = GraphContentStream.FromDocument(document, trailer);
                return new GraphFile
                {
                    Format = GraphFileFormat.Container,
                    Content = container,
                    Document = document,
                };
            }
            return new GraphFile { Format = GraphFileFormat.Body, Document = document };
        }

        public byte[] ToBytes()
        {
            switch (Format)
            {
                case GraphFileFormat.Json:
                    return Encoding.UTF8.GetBytes(GraphJson.Serialize(Document));
                case GraphFileFormat.Body:
                    return GraphDocumentWriter.Write(Document);
                default:
                    if (Content == null) throw new InvalidOperationException("the container is missing");
                    Content.ReplaceDocument(Document);
                    return Content.ToArray();
            }
        }

        public void Save(string path = null)
        {
            path = path ?? SavedPath;
            if (path == null) throw new ArgumentNullException(nameof(path));
            File.WriteAllBytes(path, ToBytes());
            SavedPath = path;
        }

        public override string ToString() => Document == null ? "graph (empty)" : Document.ToString();
    }

    /// <summary>The JSON representation of a graph document.</summary>
    public static class GraphJson
    {
        /// <summary>Value of the "format" member of every graph JSON document written here.</summary>
        public const string FormatId = "GeoSCADA.Graph";

        /// <summary>Version of the JSON schema itself (not of the graph document).</summary>
        public const int SchemaVersion = 1;

        public static string Serialize(GraphDocument document, bool indented = true)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            JsonValue root = JsonValue.Object();
            root.Add("format", JsonValue.String(FormatId));
            root.Add("schemaVersion", JsonValue.Number((long)SchemaVersion));
            root.Add("document", JsonMapper.ToJson(document));
            return root.ToJson(indented);
        }

        public static GraphDocument Deserialize(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            JsonValue root = JsonValue.Parse(json);
            JsonValue format = root["format"];
            if (format == null || format.Kind != JsonKind.String || format.StringValue != FormatId)
                throw new FormatException("not a " + FormatId + " JSON document");
            JsonValue document = root["document"];
            if (document == null) throw new FormatException("the JSON document has no 'document' member");
            return JsonMapper.FromJson<GraphDocument>(document);
        }
    }
}
