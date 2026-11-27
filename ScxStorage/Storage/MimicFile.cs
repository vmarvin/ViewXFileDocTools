// The three storage forms of a mimic document, behind one small API:
//
//   * the content stream Geo SCADA serves to ClearScada.Client (MemoryStream in, MemoryStream out)
//   * an .sde export file on disk
//   * a JSON representation of the same object graph
//
// A document always travels as a MimicContentStream, because that object also carries the ViewX
// cache descriptor that follows the compressed payload; keeping it means an untouched document
// can be written back byte for byte.
using System;
using System.IO;
using ScxStorage.Json;
using ScxStorage.Mimic;

namespace ScxStorage.Storage
{
    /// <summary>On-disk representation of a mimic.</summary>
    public enum MimicFileFormat
    {
        /// <summary>Raw content stream, as served by GetDocumentContent (".doc").</summary>
        ContentStream,

        /// <summary>Geo SCADA export file (".sde").</summary>
        Sde,

        /// <summary>JSON document model (".json").</summary>
        Json,
    }

    /// <summary>A mimic document loaded from one of the supported storage forms.</summary>
    public sealed class MimicFile
    {
        public MimicFileFormat Format { get; private set; }

        /// <summary>The document (always present).</summary>
        public MimicContentStream Content { get; private set; }

        /// <summary>The export tree, when the file was an .sde.</summary>
        public SdeExport Export { get; private set; }

        public MimicDocument Document => Content.Document;

        /// <summary>Detects the storage form from the file name and its first bytes.</summary>
        public static MimicFileFormat DetectFormat(string path)
        {
            string extension = Path.GetExtension(path);
            if (string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase)) return MimicFileFormat.Json;
            if (string.Equals(extension, ".sde", StringComparison.OrdinalIgnoreCase)) return MimicFileFormat.Sde;

            using (var stream = File.OpenRead(path))
            {
                var head = new byte[8];
                int read = stream.Read(head, 0, head.Length);
                if (read >= 4 && head[0] == 0xEF && head[1] == 0xBE && head[2] == 0x0D && head[3] == 0x90)
                    return MimicFileFormat.Sde;
                if (read >= 2 && head[0] == 0x02 && head[1] == 0x00)
                    return MimicFileFormat.ContentStream;
            }
            return MimicFileFormat.ContentStream;
        }

        public static MimicFile Open(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            MimicFileFormat format = DetectFormat(path);
            var file = new MimicFile { Format = format, SavedPath = path };

            switch (format)
            {
                case MimicFileFormat.Json:
                {
                    MimicDocument document = MimicJson.Deserialize(File.ReadAllText(path));
                    file.Content = MimicContentStream.FromDocument(document, null);
                    return file;
                }
                case MimicFileFormat.Sde:
                {
                    file.Export = SdeExport.Open(path);
                    int documents = file.Export.DocumentCount;
                    if (documents == 0)
                        throw new SdeFormatException(0, "the export does not contain a CMimic document");
                    if (documents > 1)
                        throw new SdeFormatException(0,
                            "this export holds " + documents + " documents; open it with SdeExport.Open and " +
                            "pick one, or extract them all (a MimicFile carries a single document)");
                    file.Content = file.Export.Document;
                    return file;
                }
                default:
                    file.Content = MimicContentStream.FromFile(path);
                    return file;
            }
        }

        /// <summary>Wraps an already loaded content stream, e.g. one built from a MemoryStream.</summary>
        public static MimicFile FromContent(MimicContentStream content)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            return new MimicFile { Format = MimicFileFormat.ContentStream, Content = content };
        }

        /// <summary>Wraps a document that has no cache descriptor yet.</summary>
        public static MimicFile FromDocument(MimicDocument document)
        {
            return FromContent(MimicContentStream.FromDocument(document, null));
        }

        /// <summary>Serializes in the format of the file it was loaded from.</summary>
        public byte[] ToBytes()
        {
            switch (Format)
            {
                case MimicFileFormat.Json:
                    return System.Text.Encoding.UTF8.GetBytes(MimicJson.Serialize(Document));
                case MimicFileFormat.Sde:
                    if (Export != null) return Export.ToArray();
                    break;
            }
            return Content.ToArray();
        }

        public void Save(string path = null)
        {
            if (path == null) path = SavedPath;
            if (path == null) throw new ArgumentNullException(nameof(path));
            File.WriteAllBytes(path, ToBytes());
            SavedPath = path;
        }

        /// <summary>Path this file was opened from or last saved to.</summary>
        public string SavedPath { get; private set; }


        /// <summary>Reads the content stream ClearScada.Client returned (a MemoryStream).</summary>
        public static MimicFile FromServerStream(Stream stream)
        {
            return FromContent(MimicContentStream.FromStream(stream));
        }
    }

    /// <summary>The JSON representation of a mimic document.</summary>
    public static class MimicJson
    {
        /// <summary>Value of the "format" member of every JSON document written here.</summary>
        public const string FormatId = "GeoSCADA.Mimic";

        /// <summary>Version of the JSON schema itself (not of the mimic document).</summary>
        public const int SchemaVersion = 1;

        public static string Serialize(MimicDocument document, bool indented = true)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            JsonValue root = JsonValue.Object();
            root.Add("format", JsonValue.String(FormatId));
            root.Add("schemaVersion", JsonValue.Number((long)SchemaVersion));
            root.Add("document", JsonMapper.ToJson(document));
            return root.ToJson(indented);
        }

        public static MimicDocument Deserialize(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            JsonValue root = JsonValue.Parse(json);

            JsonValue format = root["format"];
            if (format == null || format.Kind != JsonKind.String || format.StringValue != FormatId)
                throw new FormatException("not a " + FormatId + " JSON document");

            JsonValue document = root["document"];
            if (document == null) throw new FormatException("the JSON document has no 'document' member");

            return JsonMapper.FromJson<MimicDocument>(document);
        }
    }
}

