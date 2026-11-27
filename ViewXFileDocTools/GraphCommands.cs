// Graph (CGraphDoc) commands of ViewXFileDocTools: the same operations the mimic commands offer, plus the
// editing helpers and the container/body tools.
//
// Everything goes through ScxStorage: the container (CFileObject, method 5), the strict reader and
// writer, and the JSON representation of the same object graph.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ScxStorage.Graph;
using ScxStorage.Storage;

namespace ViewXFileDocTools
{
    internal static partial class Program
    {
        // ---------------------------------------------------------------- commands

        private static int GraphInfoCommand(string[] args)
        {
            Require(args, 2, "graph-info <file>");
            ScxDocument opened = ScxDocument.Open(args[1]);
            if (opened.Kind != DocumentKind.Graph)
            {
                Console.Error.WriteLine(args[1] + " is a mimic, not a graph");
                return 2;
            }
            return GraphInfo(args[1], opened.Graph);
        }

        private static int GraphTreeCommand(string[] args)
        {
            Require(args, 2, "graph-tree <file>");
            ScxDocument opened = ScxDocument.Open(args[1]);
            if (opened.Kind != DocumentKind.Graph)
            {
                Console.Error.WriteLine(args[1] + " is a mimic, not a graph");
                return 2;
            }
            return GraphTree(args[1], opened.Graph);
        }

        /// <summary>Container and document summary, mirroring the mimic `info`.</summary>
        internal static int GraphInfo(string path, GraphFile graph)
        {
            GraphDocument document = graph.Document;
            int bodyLength = GraphDocumentWriter.Write(document).Length;

            Console.WriteLine("file        : " + path + " (" + new FileInfo(path).Length + " bytes, " + graph.Format + ")");
            if (graph.Content != null)
                Console.WriteLine("container   : version " + graph.Content.Version + " name='" + graph.Content.Name +
                                  "' method=" + graph.Content.Method + " body=" + bodyLength +
                                  " trailer=" + graph.Content.Trailer.Length + " byte(s)");
            else
                Console.WriteLine("body        : version 0x" + document.Version.ToString("X2") +
                                  " (" + bodyLength + " bytes, no container)");

            Console.WriteLine("document    : v0x" + document.Version.ToString("X2") + ": " +
                              document.YAxes.Count + " y-axis(es), " + document.Traces.Count + " trace(s), " +
                              document.Strings.Count + " string(s), " + document.Columns.Count + " column(s)");
            Console.WriteLine("colours     : back=#" + (document.Rgb & 0xFFFFFF).ToString("X6") +
                              " grid=#" + (document.GridRgb & 0xFFFFFF).ToString("X6"));
            Console.WriteLine("title       : '" + document.Title.Text + "'  (" +
                              document.Title.Targets.Animations.Count + " animation(s))");

            var fonts = new List<string>();
            for (int i = 0; i < document.Fonts.Count; i++)
                fonts.Add("[" + i + "] " + document.Fonts[i]);
            Console.WriteLine("fonts       : " + string.Join(", ", fonts));

            Console.WriteLine("x-axis      : " + document.XAxis);

            for (int i = 0; i < document.YAxes.Count; i++)
            {
                GraphYAxis axis = document.YAxes[i];
                Console.WriteLine("y-axis[" + i + "]  : '" + axis.Label + "' rgb=#" +
                                  (axis.Rgb & 0xFFFFFF).ToString("X6") + " format='" + axis.S180 + "' " +
                                  "reference='" + axis.S70 + "' (" + axis.Targets.Animations.Count + " animation(s))");
            }

            for (int i = 0; i < document.Traces.Count; i++)
            {
                GraphTrace trace = document.Traces[i];
                Console.WriteLine("trace[" + i + "]   : '" + trace.C8 + "' on '" + trace.AxisName + "' sys='" +
                                  trace.SystemName + "' rgb=#" + (trace.Rgb & 0xFFFFFF).ToString("X6") +
                                  " sources=" + trace.Sources.Count + " bits=" + trace.BitCount);
                foreach (GraphTraceSource source in trace.Sources)
                    Console.WriteLine("              " + source);
            }

            if (document.Strings.Count > 0)
                Console.WriteLine("strings     : " + string.Join(" | ", document.Strings.Select(s => "'" + s + "'")));
            if (document.Columns.Count > 0)
                Console.WriteLine("columns     : " + string.Join(", ", document.Columns.Select(c => c.ToString())));
            return 0;
        }

        /// <summary>Full document tree, mirroring the mimic `tree`.</summary>
        internal static int GraphTree(string path, GraphFile graph)
        {
            GraphDocument document = graph.Document;
            Console.WriteLine("CGraphDoc v0x" + document.Version.ToString("X2") +
                              "  back=#" + (document.Rgb & 0xFFFFFF).ToString("X6") +
                              " grid=#" + (document.GridRgb & 0xFFFFFF).ToString("X6"));
            for (int i = 0; i < document.Fonts.Count; i++)
                Console.WriteLine("  font[" + i + "] " + document.Fonts[i]);
            Console.WriteLine("  title '" + document.Title.Text + "'");
            PrintTargets(document.Title.Targets, "    ");
            Console.WriteLine("  x-axis " + document.XAxis);

            for (int i = 0; i < document.YAxes.Count; i++)
            {
                GraphYAxis axis = document.YAxes[i];
                Console.WriteLine("  y-axis[" + i + "] '" + axis.Label + "' rgb=" + axis.Rgb.ToString("X8") +
                                  " ref=" + axis.B6D + " s70='" + axis.S70 + "' s78='" + axis.S78 + "'" +
                                  " tag=" + axis.S78IsTag + " c8=" + axis.C8 + " e0=" + axis.E0 +
                                  " e1=" + axis.E1 + " x128=" + axis.X128 + " format='" + axis.S180 + "'");
                PrintTargets(axis.Targets, "      ");
            }

            for (int i = 0; i < document.Traces.Count; i++)
            {
                GraphTrace trace = document.Traces[i];
                Console.WriteLine("  trace[" + i + "] '" + trace.C8 + "' axis='" + trace.AxisName + "' sys='" +
                                  trace.SystemName + "' rgb=" + trace.Rgb.ToString("X8") +
                                  " flags(d8=" + trace.D8 + ",dc=" + trace.DC + ",f0=" + trace.F0 +
                                  ",110=" + trace.B110 + ",11c=" + trace.B11C + ",120=" + trace.B120 +
                                  ",124=" + trace.B124 + ",128=" + trace.B128 + ") bits=" + trace.BitCount);
                foreach (GraphTraceSource source in trace.Sources)
                    Console.WriteLine("    " + source);
                PrintTargets(trace.Targets, "      ");
            }

            for (int i = 0; i < document.Strings.Count; i++)
                Console.WriteLine("  string[" + i + "] '" + document.Strings[i] + "'");
            for (int i = 0; i < document.Columns.Count; i++)
                Console.WriteLine("  column[" + i + "] " + document.Columns[i]);

            Console.WriteLine("  flags 483=" + document.B483 + " 481=" + document.B481 +
                              " 482=" + document.B482 + " field410=" + document.F410);
            return 0;
        }

        private static void PrintTargets(GraphDataTarget targets, string indent)
        {
            Console.WriteLine(indent + "targets v0x" + targets.Version.ToString("X") +
                              " n=" + targets.Animations.Count);
            foreach (GraphAnimation animation in targets.Animations)
            {
                Console.WriteLine(indent + "  anim '" + animation.Name + "' len=" + animation.Blob.Length +
                                  " " + DescribeBlob(animation.Blob) + " w=" + animation.Word +
                                  " d=" + animation.Dword + " rate=" + animation.Rate);
            }
        }

        /// <summary>Animation payloads are opaque; only print quoted text when it really is text.</summary>
        private static string DescribeBlob(byte[] blob)
        {
            if (blob.Length == 0) return "blob=empty";
            if ((blob.Length & 1) == 0)
            {
                string text = Encoding.Unicode.GetString(blob);
                bool printable = text.All(ch => ch >= 0x20 && ch != '\uFFFD' && ch != '\0');
                if (printable) return "blob='" + text + "'";
            }
            return "blobHex=" + string.Join("", blob.Take(16).Select(b => b.ToString("X2"))) +
                   (blob.Length > 16 ? "..." : "");
        }

        /// <summary>Body / container / JSON round trip; returns true when all three are identical.</summary>
        internal static bool GraphRoundTrip(string path, GraphFile graph)
        {
            byte[] original = File.ReadAllBytes(path);
            byte[] body = GraphDocumentWriter.Write(graph.Document);
            byte[] rebuilt = graph.ToBytes();

            bool bodyOk = graph.Content == null || Same(graph.Content.Body, body);
            bool containerOk = graph.Format == GraphFileFormat.Json || Same(original, rebuilt);

            string json = GraphJson.Serialize(graph.Document);
            byte[] fromJson = GraphDocumentWriter.Write(GraphJson.Deserialize(json));
            bool jsonOk = Same(body, fromJson);

            Console.WriteLine("body        : " + (graph.Content == null ? body.Length : graph.Content.Body.Length) +
                              " -> " + body.Length + (bodyOk ? "  identical" : "  DIFFERENT"));
            Console.WriteLine("container   : " + original.Length + " -> " + rebuilt.Length +
                              (containerOk ? "  identical" : "  DIFFERENT"));
            Console.WriteLine("json        : " + json.Length + " chars, rebuild " + (jsonOk ? "identical" : "DIFFERENT"));
            if (!containerOk) PrintFirstDifference(original, rebuilt);
            return bodyOk && containerOk && jsonOk;
        }

        /// <summary>One graph document for `verify`: body, container and JSON round trips.</summary>
        internal static bool GraphCheck(string path, GraphFile graph, out string failure)
        {
            try
            {
                byte[] body = GraphDocumentWriter.Write(graph.Document);
                if (graph.Content != null && !Same(graph.Content.Body, body))
                {
                    failure = "body round-trip, first difference " + FirstDifference(graph.Content.Body, body);
                    return false;
                }

                if (graph.Format != GraphFileFormat.Json)
                {
                    byte[] original = File.ReadAllBytes(path);
                    byte[] rebuilt = graph.ToBytes();
                    if (!Same(original, rebuilt))
                    {
                        failure = "container round-trip, first difference " + FirstDifference(original, rebuilt);
                        return false;
                    }
                }

                string json = GraphJson.Serialize(graph.Document, false);
                byte[] fromJson = GraphDocumentWriter.Write(GraphJson.Deserialize(json));
                if (!Same(body, fromJson))
                {
                    failure = "json round-trip, first difference " + FirstDifference(body, fromJson);
                    return false;
                }

                failure = null;
                return true;
            }
            catch (Exception e)
            {
                failure = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        // ---------------------------------------------------------------- tools

        private static int GraphBody(string[] args)
        {
            Require(args, 3, "graph-body <file> <out>");
            ScxDocument opened = ScxDocument.Open(args[1]);
            if (opened.Kind != DocumentKind.Graph)
            {
                Console.Error.WriteLine(args[1] + " is a mimic, not a graph");
                return 2;
            }
            byte[] body = GraphDocumentWriter.Write(opened.Graph.Document);
            File.WriteAllBytes(args[2], body);
            Console.WriteLine("written " + args[2] + " (" + body.Length + " bytes)");
            return 0;
        }

        /// <summary>Wraps a body into the container of a template document (its trailer is reused).</summary>
        private static int GraphPack(string[] args)
        {
            Require(args, 4, "graph-pack <template> <body> <out>");
            ScxDocument template = ScxDocument.Open(args[1]);
            ScxDocument body = ScxDocument.Open(args[2]);
            if (template.Kind != DocumentKind.Graph || body.Kind != DocumentKind.Graph)
            {
                Console.Error.WriteLine("graph-pack needs a graph template and a graph body");
                return 2;
            }
            if (template.Graph.Content == null)
            {
                Console.Error.WriteLine("the template has no container (and therefore no trailer)");
                return 2;
            }

            GraphContentStream container = GraphContentStream.FromDocument(
                body.Graph.Document, template.Graph.Content.Trailer);
            container.Version = template.Graph.Content.Version;
            container.Name = template.Graph.Content.Name;
            container.Reserved = template.Graph.Content.Reserved;
            byte[] bytes = container.ToArray();
            File.WriteAllBytes(args[3], bytes);
            Console.WriteLine("written " + args[3] + " (" + bytes.Length + " bytes, trailer " +
                              container.Trailer.Length + ")");
            return 0;
        }

        /// <summary>Loads a graph, applies an edit and writes it back in the same representation.</summary>
        private static int GraphEdit(string[] args, int required, string usage, Action<GraphDocument> edit)
        {
            Require(args, required, usage);
            ScxDocument opened = ScxDocument.Open(args[1]);
            if (opened.Kind != DocumentKind.Graph)
            {
                Console.Error.WriteLine(args[1] + " is a mimic, not a graph");
                return 2;
            }
            edit(opened.Graph.Document);
            byte[] bytes = opened.Graph.ToBytes();
            File.WriteAllBytes(args[2], bytes);
            Console.WriteLine("written " + args[2] + " (" + bytes.Length + " bytes)");
            return 0;
        }

        private static int GraphSetTitle(string[] args) =>
            GraphEdit(args, 4, "graph-set-title <in> <out> <text>", d => d.Title.Text = args[3]);

        private static int GraphSetAxisLabel(string[] args) =>
            GraphEdit(args, 5, "graph-set-axis-label <in> <out> <index> <label>",
                d => d.YAxes[ParseIndex(args[3], d.YAxes.Count, "y-axis")].Label = args[4]);

        private static int GraphSetTraceColour(string[] args) =>
            GraphEdit(args, 5, "graph-set-trace-colour <in> <out> <index> <RRGGBB>",
                d => d.Traces[ParseIndex(args[3], d.Traces.Count, "trace")].Rgb = ParseRgb(args[4]));

        private static int GraphSetFontSize(string[] args) =>
            GraphEdit(args, 5, "graph-set-font-size <in> <out> <index> <points>",
                d => d.Fonts[ParseIndex(args[3], d.Fonts.Count, "font")].Size =
                    double.Parse(args[4], CultureInfo.InvariantCulture));

        private static int ParseIndex(string text, int count, string what)
        {
            int index = int.Parse(text, CultureInfo.InvariantCulture);
            if (index < 0 || index >= count)
                throw new ArgumentOutOfRangeException(what, "index " + index + " is out of range (0.." + (count - 1) + ")");
            return index;
        }

        private static uint ParseRgb(string text)
        {
            string value = text.StartsWith("#", StringComparison.Ordinal) ? text.Substring(1) : text;
            return uint.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) & 0xFFFFFF;
        }
    }
}
