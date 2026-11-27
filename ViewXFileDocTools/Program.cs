// ViewXFileDocTools - command line front end for ScxStorage and ViewXApp.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ScxStorage.Graph;
using ScxStorage.Mimic;
using ScxStorage.Mimic.Wire;
using ScxStorage.Storage;

namespace ViewXFileDocTools
{
    internal static partial class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Help();
                return 2;
            }

            string command = args[0].ToLowerInvariant();
            try
            {
                switch (command)
                {
                    case "info": return Info(args);
                    case "tree": return Tree(args);
                    case "roundtrip": return RoundTrip(args);
                    case "json": return Json(args);
                    case "fromjson": return FromJson(args);
                    case "verify": return Verify(args);
                    case "sde": return SdeInfo(args);
                    case "sde-extract": return SdeExtract(args);
                    case "sde-extract-all": return SdeExtractAll(args);
                    case "sde-replace": return SdeReplace(args);
                    case "sde-check": return SdeCheckCommand(args);
                    case "fetch": return Fetch(args);
                    case "push": return Push(args);
                    case "client": return ClientInfo(args);
                    case "jsontrip": return JsonTrip(args);
                    case "graph-info": return GraphInfoCommand(args);
                    case "graph-tree": return GraphTreeCommand(args);
                    case "graph-body": return GraphBody(args);
                    case "graph-pack": return GraphPack(args);
                    case "graph-set-title": return GraphSetTitle(args);
                    case "graph-set-axis-label": return GraphSetAxisLabel(args);
                    case "graph-set-trace-colour": return GraphSetTraceColour(args);
                    case "graph-set-font-size": return GraphSetFontSize(args);
                    case "doc-text": return DocText(args);
                    case "doc-set-text": return DocSetText(args);
                    case "viewx": return ViewX(args);
                    default:
                        Console.WriteLine("unknown command '" + command + "'");
                        Help();
                        return 2;
                }
            }
            catch (MimicFormatException e)
            {
                Console.Error.WriteLine("mimic format error: " + e.Message);
                return 1;
            }
            catch (ContentStreamException e)
            {
                Console.Error.WriteLine("content stream error: " + e.Message);
                return 1;
            }
            catch (SdeFormatException e)
            {
                Console.Error.WriteLine("sde error: " + e.Message);
                return 1;
            }
            catch (ClearScadaUnavailableException e)
            {
                Console.Error.WriteLine("Geo SCADA client: " + e.Message);
                return 3;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.ToString());
                return 1;
            }
        }

        private static void Help()
        {
            Console.WriteLine("ViewXFileDocTools <command> [arguments]");
            Console.WriteLine();
            Console.WriteLine("  info <file>                container and document summary (mimic or graph)");
            Console.WriteLine("  tree <file>                mimic layers/objects or graph axes/traces");
            Console.WriteLine("  roundtrip <file>           parse, serialize and compare byte for byte");
            Console.WriteLine("  json <file> [out.json]     write the JSON representation");
            Console.WriteLine("  fromjson <in.json> <out>   build a document (mimic payload or graph body)");
            Console.WriteLine("  verify <dir|list.txt>      run every check over a corpus of mimics and graphs");
            Console.WriteLine("  sde <file>                 show the object tree of an .sde export");
            Console.WriteLine("  sde-extract <file> <out>   write the one document of an .sde export");
            Console.WriteLine("  sde-extract-all <file> <dir>  write every document of an .sde export");
            Console.WriteLine("  sde-replace <file> <object> <doc> <out>  put a document into an export");
            Console.WriteLine("  sde-check <file>           parse, serialize and compare an export byte for byte");
            Console.WriteLine("  fetch <server> <path> <out>  read a mimic through the Geo SCADA client");
            Console.WriteLine("  push <server> <path> <file>  write a mimic through the Geo SCADA client");
            Console.WriteLine("  client                     report the late-bound Geo SCADA client assembly");
            Console.WriteLine();
            Console.WriteLine("  graph-info <file>          graph container and document summary");
            Console.WriteLine("  graph-tree <file>          graph axes, traces and sources");
            Console.WriteLine("  graph-body <file> <out>    extract the uncompressed CGraphDoc body");
            Console.WriteLine("  graph-pack <template> <body> <out>  wrap a body in the template container/trailer");
            Console.WriteLine("  graph-set-title <in> <out> <text>");
            Console.WriteLine("  graph-set-axis-label <in> <out> <index> <label>");
            Console.WriteLine("  graph-set-trace-colour <in> <out> <index> <RRGGBB>");
            Console.WriteLine("  graph-set-font-size <in> <out> <index> <points>");
            Console.WriteLine();
            Console.WriteLine("  doc-text <file>            print the source text of a Python or ST document");
            Console.WriteLine("  doc-set-text <in> <out> <text file>  replace that text (self-checked)");
            Console.WriteLine("  viewx <file>               open the document through the ViewXApp object model");
            Console.WriteLine();
            Console.WriteLine("Files: .doc/.bin = content stream, .sde = export, .json = document model.");
        }

        // ---------------------------------------------------------------- commands

        private static int Info(string[] args)
        {
            Require(args, 2, "info <file>");
            ScxDocument opened = ScxDocument.Open(args[1]);
            if (opened.Kind == DocumentKind.Graph) return GraphInfo(args[1], opened.Graph);
            if (opened.Kind == DocumentKind.Other) return DocInfo(args[1], opened.Other);

            MimicFile file = opened.Mimic;
            MimicDocument document = file.Document;

            Console.WriteLine("file        : " + args[1] + " (" + new FileInfo(args[1]).Length + " bytes, " + file.Format + ")");
            if (file.Content != null)
                Console.WriteLine("content     : compressed " + file.Content.CompressedLength +
                                  ", payload " + file.Content.Payload.Length +
                                  ", cache descriptor " + file.Content.Trailer.Length + " bytes");
            Console.WriteLine("document     : version 0x" + document.Version.ToString("X2") +
                              ", flags 0x" + document.Flags.ToString("X8") +
                              ", flags2 " + document.Flags2);
            Console.WriteLine("ids          : " + string.Join(", ", document.Ids.Select(g => g.ToString("D"))));
            Console.WriteLine("parameters   : version " + document.Parameters.Version + ", " + document.Parameters.Items.Count + " item(s)");
            foreach (Parameter parameter in document.Parameters.Items.Take(20))
                Console.WriteLine("    " + parameter.Id.ToString(CultureInfo.InvariantCulture).PadLeft(6) + "  " +
                                  parameter.Name.PadRight(28) + " = " + Describe(parameter.Value.Value));
            if (document.Parameters.Items.Count > 20)
                Console.WriteLine("    ... " + (document.Parameters.Items.Count - 20) + " more");

            Console.WriteLine("image        : version " + document.Image.Version + ", " + document.Image.Layers.Count + " layer(s)");
            foreach (DrawGroup layer in document.Image.Layers)
            {
                Console.WriteLine("    layer '" + LayerName(layer) + "' objects=" + layer.Children.Count +
                                  " active=" + layer.ImageActive);
            }
            Console.WriteLine("objects      : " + document.ObjectCount + " including nested groups");
            Console.WriteLine("script       : " + (document.Script == null
                ? "none"
                : "version " + document.Script.Version + ", " + document.Script.Text.Length + " char(s), " +
                  document.Script.Tags.Count + " tag(s)"));
            return 0;
        }

        private static int Tree(string[] args)
        {
            Require(args, 2, "tree <file>");
            ScxDocument opened = ScxDocument.Open(args[1]);
            if (opened.Kind == DocumentKind.Graph) return GraphTree(args[1], opened.Graph);
            if (opened.Kind == DocumentKind.Other) return DocTree(args[1], opened.Other);
            MimicDocument document = opened.Mimic.Document;
            foreach (DrawGroup layer in document.Image.Layers)
            {
                Console.WriteLine("layer '" + LayerName(layer) + "'  active=" + layer.ImageActive);
                foreach (DrawObject child in layer.Children) PrintObject(child, 1);
            }
            return 0;
        }

        /// <summary>
        /// The name ViewX shows for a layer is the group name of the base block; the string in the
        /// extended header is empty in every document of the live corpus.
        /// </summary>
        private static string LayerName(DrawGroup layer)
        {
            if (!string.IsNullOrEmpty(layer.Name)) return layer.Name;
            return layer.Header != null ? layer.Header.Name : string.Empty;
        }

        private static void PrintObject(DrawObject o, int depth)
        {
            o.GetBounds(out int x1, out int y1, out int x2, out int y2);
            Console.WriteLine(new string(' ', depth * 2) + o.ClassName + " type=" + (int)o.Type +
                              " name='" + o.Name + "' rect=(" + x1 + "," + y1 + "," + x2 + "," + y2 + ")" +
                              DescribeExtra(o));
            var group = o as DrawGroup;
            if (group == null) return;
            foreach (DrawObject child in group.Children) PrintObject(child, depth + 1);
        }

        private static string DescribeExtra(DrawObject o)
        {
            if (o is DrawText text) return " text='" + Trim(text.Text) + "' font=" + text.Font.Family + " " + text.Font.Size;
            if (o is DrawPolyline polyline) return " segments=" + polyline.AllSegments().Count() + " groups=" + polyline.Groups.Count;
            if (o is DrawPipe pipe) return " width=" + pipe.Width + " segments=" + pipe.Segments.Count;
            if (o is DrawEmbeddedMimic mimic) return " mimic=" + mimic.Moniker;
            if (o is DrawLocalBitmap bitmap) return " bitmap=" + (bitmap.Data == null ? 0 : bitmap.Data.Length) + " bytes";
            if (o is DrawRemoteBitmap remote) return " url=" + remote.Url;
            if (o is DrawPieChart pie) return " slices=" + pie.Slices.Count;
            if (o is DrawButton button) return " text='" + Trim(button.Text) + "'";
            return string.Empty;
        }

        private static int RoundTrip(string[] args)
        {
            Require(args, 2, "roundtrip <file>");
            ScxDocument opened = ScxDocument.Open(args[1]);
            if (opened.Kind == DocumentKind.Graph) return GraphRoundTrip(args[1], opened.Graph) ? 0 : 1;
            if (opened.Kind == DocumentKind.Other) return DocRoundTrip(args[1], opened.Other) ? 0 : 1;

            byte[] original = File.ReadAllBytes(args[1]);
            MimicFile file = opened.Mimic;
            byte[] document = file.Document.ToArray();
            byte[] rebuilt = file.ToBytes();

            Console.WriteLine("payload     : " + file.Content.Payload.Length + " -> " + document.Length +
                              (Same(file.Content.Payload, document) ? "  identical" : "  DIFFERENT"));
            Console.WriteLine("container   : " + original.Length + " -> " + rebuilt.Length +
                              (Same(original, rebuilt) ? "  identical" : "  DIFFERENT"));
            string json = MimicJson.Serialize(file.Document);
            MimicDocument fromJson = MimicJson.Deserialize(json);
            Console.WriteLine("json        : " + json.Length + " chars, rebuild " +
                              (Same(document, fromJson.ToArray()) ? "identical" : "DIFFERENT"));
            if (!Same(original, rebuilt)) PrintFirstDifference(original, rebuilt);
            return Same(original, rebuilt) ? 0 : 1;
        }

        private static int Json(string[] args)
        {
            Require(args, 2, "json <file> [out.json]");
            ScxDocument opened = ScxDocument.Open(args[1]);
            string json = opened.Kind == DocumentKind.Graph
                ? GraphJson.Serialize(opened.Graph.Document)
                : opened.Kind == DocumentKind.Other
                    ? DocJson.Serialize(opened.Other)
                    : MimicJson.Serialize(opened.Mimic.Document);
            if (args.Length > 2) File.WriteAllText(args[2], json, new UTF8Encoding(false));
            else Console.WriteLine(json);
            return 0;
        }

        private static int FromJson(string[] args)
        {
            Require(args, 3, "fromjson <in.json> <out>");
            ScxDocument document = ScxDocument.FromJson(File.ReadAllText(args[1]), args[1]);
            byte[] bytes;
            string what;
            switch (document.Kind)
            {
                case DocumentKind.Graph:
                    bytes = GraphDocumentWriter.Write(document.Graph.Document);
                    what = "graph body";
                    break;
                case DocumentKind.Other:
                    bytes = document.Other.ToBytes();
                    what = document.Other.Kind;
                    break;
                default:
                    bytes = MimicFile.FromContent(
                        MimicContentStream.FromDocument(document.Mimic.Document, null)).ToBytes();
                    what = "mimic content stream";
                    break;
            }
            File.WriteAllBytes(args[2], bytes);
            Console.WriteLine("written " + args[2] + " (" + bytes.Length + " bytes, " + what + ")");
            return 0;
        }

        /// <summary>Runs every check over a directory or a file list.</summary>
        private static int Verify(string[] args)
        {
            Require(args, 2, "verify <dir|list.txt>");
            List<string> files = CollectFiles(args[1]);
            if (files.Count == 0)
            {
                Console.WriteLine("no documents found in " + args[1]);
                return 2;
            }

            int ok = 0, payloadFail = 0, containerFail = 0, jsonFail = 0, parseFail = 0, viewxFail = 0, viewxObjectsTotal = 0;
            int graphFail = 0, graphs = 0, yAxes = 0, traces = 0;
            int docFail = 0, docs = 0, mimics = 0, layers = 0, objects = 0;
            int sdeFail = 0, exports = 0, exportedObjects = 0, exportedDocuments = 0;
            var docKinds = new Dictionary<string, int>();
            var failures = new List<string>();
            var clock = Stopwatch.StartNew();

            foreach (string path in files)
            {
                try
                {
                    byte[] original = File.ReadAllBytes(path);

                    // An .sde export carries a whole tree of objects; it gets its own check that
                    // walks every document it holds.
                    if (string.Equals(Path.GetExtension(path), ".sde", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!SdeCheck(path, out string sdeFailure, out SdeCheckSummary summary))
                        {
                            sdeFail++;
                            failures.Add(path + ": " + sdeFailure);
                            continue;
                        }
                        exports++;
                        exportedObjects += summary.Objects;
                        exportedDocuments += summary.Documents;
                        ok++;
                        continue;
                    }

                    ScxDocument documentFile = ScxDocument.Open(path);
                    if (documentFile.Kind == DocumentKind.Graph)
                    {
                        graphs++;
                        yAxes += documentFile.Graph.Document.YAxes.Count;
                        traces += documentFile.Graph.Document.Traces.Count;
                        if (!GraphCheck(path, documentFile.Graph, out string graphFailure))
                        {
                            graphFail++;
                            failures.Add(path + ": " + graphFailure);
                            continue;
                        }
                        ok++;
                        continue;
                    }

                    if (documentFile.Kind == DocumentKind.Other)
                    {
                        docs++;
                        string label = DocKindLabel(documentFile.Other);
                        docKinds.TryGetValue(label, out int seen);
                        docKinds[label] = seen + 1;
                        if (!DocCheck(path, documentFile.Other, out string docFailure))
                        {
                            docFail++;
                            failures.Add(path + ": " + docFailure);
                            continue;
                        }
                        ok++;
                        continue;
                    }

                    MimicFile opened = documentFile.Mimic;
                    MimicContentStream content = opened.Content;
                    MimicDocument document = content.Document;
                    mimics++;
                    layers += document.Image.Layers.Count;
                    objects += document.ObjectCount;

                    byte[] payload = document.ToArray();
                    if (!Same(payload, content.Payload))
                    {
                        payloadFail++;
                        failures.Add(path + ": payload round-trip");
                        continue;
                    }

                    byte[] rebuilt = opened.ToBytes();
                    if (opened.Format != MimicFileFormat.Json && !Same(rebuilt, original))
                    {
                        containerFail++;
                        failures.Add(path + ": container round-trip");
                        continue;
                    }

                    // The same document through the ViewX object model: every layer and object
                    // adapter must be reachable and agree on the object count.
                    Serck.ApplicationClass application = Serck.ViewXApplication.Open(content, null);
                    var viewXDocument = (Serck.IMimicDoc)((Serck.IViewXDocs)application.Mimics)[0];
                    int viewXObjects = 0;
                    for (int l = 0; l < viewXDocument.Layers.Count; l++) viewXObjects += viewXDocument.Layers[l].Count;
                    int modelObjects = 0;
                    foreach (var layer in document.Image.Layers) modelObjects += layer.Children.Count;
                    if (viewXObjects != modelObjects)
                    {
                        viewxFail++;
                        failures.Add(path + ": viewx object count " + viewXObjects + " vs " + modelObjects);
                        continue;
                    }
                    viewxObjectsTotal += viewXObjects;

                    string json = MimicJson.Serialize(document, false);
                    byte[] fromJson = MimicJson.Deserialize(json).ToArray();
                    if (!Same(fromJson, payload))
                    {
                        jsonFail++;
                        failures.Add(path + ": json round-trip, first difference " + FirstDifference(payload, fromJson));
                        continue;
                    }
                    ok++;
                }
                catch (Exception e)
                {
                    parseFail++;
                    failures.Add(path + ": " + e.GetType().Name + ": " + e.Message);
                }
            }

            clock.Stop();
            Console.WriteLine("files=" + files.Count + " ok=" + ok +
                              " parse-fail=" + parseFail +
                              " payload-fail=" + payloadFail +
                              " container-fail=" + containerFail +
                              " json-fail=" + jsonFail +
                              " graph-fail=" + graphFail +
                              " doc-fail=" + docFail +
                              " sde-fail=" + sdeFail +
                              " viewx-fail=" + viewxFail);
            Console.WriteLine("mimics=" + mimics + " layers=" + layers + " objects=" + objects +
                              " viewx-objects=" + viewxObjectsTotal);
            Console.WriteLine("graphs=" + graphs + " y-axes=" + yAxes + " traces=" + traces);
            if (exports > 0)
                Console.WriteLine("exports=" + exports + " export-objects=" + exportedObjects +
                                  " export-documents=" + exportedDocuments);
            if (docs > 0 || docKinds.Count > 0)
            {
                var kinds = new List<string>();
                foreach (KeyValuePair<string, int> pair in docKinds) kinds.Add(pair.Key + "=" + pair.Value);
                kinds.Sort(StringComparer.Ordinal);
                Console.WriteLine("docs=" + docs + " " + string.Join(", ", kinds));
            }
            Console.WriteLine("elapsed=" + clock.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture) + "s");
            foreach (string failure in failures.Take(20)) Console.WriteLine("  " + failure);
            if (failures.Count > 20) Console.WriteLine("  ... " + (failures.Count - 20) + " more");
            return failures.Count == 0 ? 0 : 1;
        }

        private static int JsonTrip(string[] args)
        {
            Require(args, 2, "jsontrip <file>");
            MimicContentStream content = MimicFile.Open(args[1]).Content;
            byte[] expected = content.Payload;
            byte[] actual = MimicJson.Deserialize(MimicJson.Serialize(content.Document, false)).ToArray();

            Console.WriteLine("payload " + expected.Length + " vs " + actual.Length);
            int limit = Math.Min(expected.Length, actual.Length);
            for (int i = 0; i < limit; i++)
            {
                if (expected[i] == actual[i]) continue;
                int from = Math.Max(0, i - 16);
                Console.WriteLine("first difference at 0x" + i.ToString("X"));
                Console.WriteLine("  expected: " + Hex(expected, from, 48));
                Console.WriteLine("  actual  : " + Hex(actual, from, 48));
                return 1;
            }
            Console.WriteLine("identical");
            return 0;
        }

        private static string Hex(byte[] data, int offset, int count)
        {
            var text = new StringBuilder();
            for (int i = offset; i < Math.Min(data.Length, offset + count); i++)
            {
                text.Append(data[i].ToString("X2")).Append(' ');
            }
            return text.ToString();
        }

        private static int ViewX(string[] args)
        {
            Require(args, 2, "viewx <file>");
            Serck.ApplicationClass application = Serck.ViewXApplication.Open(MimicFile.Open(args[1]));
            var docs = (Serck.IViewXDocs)application.Mimics;
            Console.WriteLine("application : " + application.GetType().Name + "  documents=" + docs.Count);

            var document = (Serck.IMimicDoc)docs[0];
            Console.WriteLine("document    : " + document.Name + "  moniker=" + document.Moniker);
            Console.WriteLine("full name   : " + document.FullName + "  (" + document.Path + ")");
            Console.WriteLine("size        : " + document.Width + " x " + document.Height);
            Console.WriteLine("script      : " + document.Script.Length + " char(s), language " + document.ScriptLanguage);

            Serck.DrwLayers layers = document.Layers;
            Console.WriteLine("layers      : " + layers.Count);
            for (int i = 0; i < layers.Count; i++)
            {
                Serck.DrwGroup layer = layers[i];
                Console.WriteLine("  layer[" + i + "] '" + layer.Name + "' objects=" + layer.Count +
                                  " rect=(" + layer.X1 + "," + layer.Y1 + "," + layer.X2 + "," + layer.Y2 + ")");
                for (int j = 0; j < layer.Count; j++)
                {
                    Serck.DrwObject o = layer[j];
                    Console.WriteLine("    " + j.ToString().PadLeft(2) + " " + o.Type + " '" + o.Name + "' (" +
                                      o.X1 + "," + o.Y1 + ")-(" + o.X2 + "," + o.Y2 + ")" + DescribeViewX(o));
                }
            }

            Serck.DrwParameters parameters = document.EditParameters;
            Console.WriteLine("parameters  : " + parameters.Count);
            for (int i = 0; i < parameters.Count && i < 10; i++)
                Console.WriteLine("    " + parameters[i].Name + " = " + parameters[i].Default);
            return 0;
        }

        private static string DescribeViewX(Serck.DrwObject o)
        {
            if (o is Serck.DrwText text) return "  text='" + Trim(text.Text) + "' font=" + text.Font.Family + " " + text.Font.Height;
            if (o is Serck.DrwPolyline polyline) return "  figures=" + polyline.Figures.Count;
            if (o is Serck.DrwPipe pipe) return "  width=" + pipe.Width;
            if (o is Serck.DrwEmbeddedMimic embedded) return "  definition=" + embedded.Definition;
            if (o is Serck.DrwImage image) return "  " + image.MimeType;
            return string.Empty;
        }

        private static int SdeInfo(string[] args)
        {
            Require(args, 2, "sde <file>");
            SdeExport export = SdeExport.Open(args[1]);
            Console.WriteLine("sde  : version " + export.Version + ", " + new FileInfo(args[1]).Length + " bytes, " +
                              "written by " + export.BuildMajor + "." + export.BuildMinor + "." + export.BuildBuild);
            if (export.AreaOfInterest.Length > 0)
                Console.WriteLine("area : " + export.AreaOfInterest);
            Console.WriteLine("tree : " + export.Objects.Count + " object(s), " + export.DocumentCount +
                              " document(s), " + export.Options.Length + " byte(s) of template table");
            if (export.UnlistedContainerClasses.Count > 0)
                Console.WriteLine("note : CGroup-derived class(es) not in the built-in table: " +
                                  string.Join(", ", export.UnlistedContainerClasses));
            Console.WriteLine();
            PrintSdeObject(export.Root, 0);
            return 0;
        }

        private static void PrintSdeObject(SdeObject o, int depth)
        {
            string detail;
            if (o.IsDocument)
                detail = "  document: payload " + o.Document.Payload.Length + " bytes";
            else if (o.DocumentError != null)
                detail = "  document unreadable: " + o.DocumentError;
            else
                detail = "  children=" + o.Children.Count;
            Console.WriteLine(new string(' ', depth * 2) + o.ClassName + " '" + o.Name + "'" + detail);
            foreach (SdeObject child in o.Children) PrintSdeObject(child, depth + 1);
        }

        private static int SdeExtract(string[] args)
        {
            Require(args, 3, "sde-extract <file> <out>");
            MimicFile file = MimicFile.Open(args[1]);
            File.WriteAllBytes(args[2], file.Content.ToArray());
            Console.WriteLine("written " + args[2] + " (" + new FileInfo(args[2]).Length + " bytes)");
            return 0;
        }

        private static int SdeExtractAll(string[] args)
        {
            Require(args, 3, "sde-extract-all <file> <dir>");
            SdeExport export = SdeExport.Open(args[1]);
            if (export.DocumentCount == 0)
            {
                Console.WriteLine("the export contains no document");
                return 2;
            }

            Directory.CreateDirectory(args[2]);
            int written = 0;
            foreach (SdeObject o in export.Documents)
            {
                string name = SdeFileName(o);
                string path = Path.Combine(args[2], name);
                File.WriteAllBytes(path, o.Document.ToArray());
                Console.WriteLine("  " + o.FullName + " -> " + name);
                written++;
            }
            Console.WriteLine("written " + written + " document(s) to " + args[2]);
            return 0;
        }

        private static string SdeFileName(SdeObject o)
        {
            string name = o.FullName.Length == 0 ? o.Name : o.FullName;
            var text = new System.Text.StringBuilder(name.Length + 4);
            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (char c in name)
                text.Append(Array.IndexOf(invalid, c) >= 0 || c == '\\' || c == '/' ? '_' : c);
            if (text.Length == 0) text.Append("document");
            text.Append(".doc");
            return text.ToString();
        }

        /// <summary>
        /// Puts a document from a file into an export, in place of the document of one object. The
        /// record is re-framed from the content stream, so its byte counts follow the new document
        /// even when its length changes.
        /// </summary>
        private static int SdeReplace(string[] args)
        {
            Require(args, 5, "sde-replace <file> <object> <doc> <out>");
            SdeExport export = SdeExport.Open(args[1]);
            SdeObject target = export.Find(args[2]);
            if (target == null)
            {
                Console.Error.WriteLine("no such object in the export: " + args[2]);
                return 2;
            }
            if (!target.IsDocument)
            {
                Console.Error.WriteLine("the object carries no document: " + target.FullName + " (" + target.ClassName + ")");
                return 2;
            }

            MimicContentStream previous = target.Document;
            MimicContentStream replacement = MimicContentStream.FromBytes(File.ReadAllBytes(args[3]));
            target.SetDocument(replacement);
            export.Save(args[4]);

            Console.WriteLine("replaced '" + target.FullName + "': " + previous.ToArray().Length + " -> " +
                              replacement.ToArray().Length + " bytes");
            Console.WriteLine("written " + args[4] + " (" + new FileInfo(args[4]).Length + " bytes)");
            return 0;
        }

        private static int SdeCheckCommand(string[] args)
        {
            Require(args, 2, "sde-check <file>");
            if (SdeCheck(args[1], out string failure, out SdeCheckSummary summary))
            {
                Console.WriteLine("ok   : " + args[1] + " - " + summary.Objects + " object(s), " +
                                  summary.Documents + " document(s), " + summary.Layers + " layer(s), " +
                                  summary.ObjectsInDocuments + " object(s) in documents, " +
                                  summary.ViewXObjects + " through ViewX");
                return 0;
            }
            Console.Error.WriteLine("FAIL : " + args[1] + ": " + failure);
            return 1;
        }

        private struct SdeCheckSummary
        {
            public int Objects;
            public int Documents;
            public int Layers;
            public int ObjectsInDocuments;
            public int ViewXObjects;
        }

        /// <summary>
        /// Reads an export, writes it back and compares, then runs every document it holds through
        /// the payload, container, JSON and ViewX checks a standalone mimic gets.
        /// </summary>
        private static bool SdeCheck(string path, out string failure, out SdeCheckSummary summary)
        {
            failure = null;
            summary = default;
            byte[] original = File.ReadAllBytes(path);
            SdeExport export = SdeExport.FromBytes(original);

            byte[] rebuilt = export.ToArray();
            if (!Same(rebuilt, original))
            {
                failure = "export round-trip, first difference " + FirstDifference(original, rebuilt);
                return false;
            }

            summary.Objects = export.Objects.Count;
            SdeObject firstDocument = null;
            foreach (SdeObject o in export.Objects)
            {
                if (!o.IsDocument)
                {
                    if (o.DocumentError != null)
                    {
                        failure = o.FullName + ": " + o.DocumentError;
                        return false;
                    }
                    continue;
                }

                summary.Documents++;
                if (firstDocument == null) firstDocument = o;
                MimicContentStream content = o.Document;
                MimicDocument document = content.Document;
                summary.Layers += document.Image.Layers.Count;
                summary.ObjectsInDocuments += document.ObjectCount;

                byte[] payload = document.ToArray();
                if (!Same(payload, content.Payload))
                {
                    failure = o.FullName + ": payload round-trip";
                    return false;
                }
                if (!Same(content.ToArray(), o.Raw))
                {
                    failure = o.FullName + ": nested container round-trip";
                    return false;
                }

                Serck.ApplicationClass application = Serck.ViewXApplication.Open(content, null);
                var viewXDocument = (Serck.IMimicDoc)((Serck.IViewXDocs)application.Mimics)[0];
                int viewXObjects = 0;
                for (int l = 0; l < viewXDocument.Layers.Count; l++) viewXObjects += viewXDocument.Layers[l].Count;
                int modelObjects = 0;
                foreach (var layer in document.Image.Layers) modelObjects += layer.Children.Count;
                if (viewXObjects != modelObjects)
                {
                    failure = o.FullName + ": viewx object count " + viewXObjects + " vs " + modelObjects;
                    return false;
                }
                summary.ViewXObjects += viewXObjects;

                string json = MimicJson.Serialize(document, false);
                byte[] fromJson = MimicJson.Deserialize(json).ToArray();
                if (!Same(fromJson, payload))
                {
                    failure = o.FullName + ": json round-trip, first difference " + FirstDifference(payload, fromJson);
                    return false;
                }
            }

            // The record writer: putting a document back where it came from has to reproduce the
            // export exactly, which is what proves the record framing and the byte counts are right.
            if (firstDocument != null)
            {
                byte[] documentBytes = firstDocument.Document.ToArray();
                SdeExport again = SdeExport.FromBytes(original);
                SdeObject target = again.Find(firstDocument.FullName);
                if (target == null || !target.IsDocument)
                {
                    failure = firstDocument.FullName + ": not found after re-reading the export";
                    return false;
                }
                target.SetDocument(MimicContentStream.FromBytes(documentBytes));
                byte[] rewritten = again.ToArray();
                if (!Same(rewritten, original))
                {
                    failure = firstDocument.FullName + ": document rewrite round-trip, first difference " +
                              FirstDifference(original, rewritten);
                    return false;
                }
                byte[] reread = SdeExport.FromBytes(rewritten).Find(firstDocument.FullName).Document.Payload;
                if (!Same(reread, firstDocument.Document.Payload))
                {
                    failure = firstDocument.FullName + ": payload after rewrite";
                    return false;
                }
            }
            return true;
        }

        private static int ClientInfo(string[] args)
        {
            string directory = ClearScadaClient.ResolveDirectory();
            if (directory == null)
            {
                Console.WriteLine("ClearScada.Client.dll: not found");
                Console.WriteLine("  install the Geo SCADA Expert client, or set VIEWXFILEDOC_CLIENT_DIR to the");
                Console.WriteLine("  directory that contains it (default: " + ClearScadaClient.DefaultDirectory + ")");
                return 3;
            }

            ClearScadaClient client = ClearScadaClient.Load();
            Console.WriteLine("directory : " + directory);
            Console.WriteLine("assembly  : " + client.AssemblyPath);
            Console.WriteLine("version   : " + client.Version);
            return 0;
        }

        private static int Fetch(string[] args)
        {
            Require(args, 4, "fetch <server> <path> <out>");
            using (var scada = new ScadaConnection(args[1]))
            {
                byte[] document = scada.GetDocumentContent(args[2]);
                File.WriteAllBytes(args[3], document);
                ScxDocument fetched = ScxDocument.FromServerStream(new MemoryStream(document));
                Console.WriteLine("fetched '" + args[2] + "' -> " + args[3] + " (" + document.Length + " bytes, " +
                                  fetched.Kind + ")");
                switch (fetched.Kind)
                {
                    case DocumentKind.Graph:
                        Console.WriteLine("  " + fetched.Graph.Document);
                        break;
                    case DocumentKind.Other:
                        Console.WriteLine("  " + fetched.Other.Describe);
                        break;
                    default:
                        Console.WriteLine("  " + fetched.Mimic.Document.Image.Layers.Count + " layer(s), " +
                                          fetched.Mimic.Document.ObjectCount + " object(s)");
                        break;
                }
            }
            return 0;
        }

        private static int Push(string[] args)
        {
            Require(args, 4, "push <server> <path> <file>");
            using (var scada = new ScadaConnection(args[1]))
            {
                byte[] payload = File.ReadAllBytes(args[3]);
                scada.SetDocumentContent(args[2], payload);
                Console.WriteLine("pushed " + args[3] + " -> '" + args[2] + "'");
            }
            return 0;
        }

        // ---------------------------------------------------------------- helpers

        private static List<string> CollectFiles(string target)
        {
            var files = new List<string>();
            if (Directory.Exists(target))
            {
                const SearchOption All = SearchOption.AllDirectories;
                files.AddRange(Directory.GetFiles(target, "*.doc", All));
                files.AddRange(Directory.GetFiles(target, "*.sde", All));
                files.AddRange(Directory.GetFiles(target, "*.json", All));
                files.Sort(StringComparer.OrdinalIgnoreCase);
                return files;
            }

            string extension = Path.GetExtension(target);
            if (File.Exists(target) &&
                (string.Equals(extension, ".doc", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(extension, ".sde", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(extension, ".bin", StringComparison.OrdinalIgnoreCase)))
            {
                files.Add(target);
                return files;
            }

            foreach (string line in File.ReadAllLines(target))
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal)) continue;
                files.Add(trimmed);
            }
            return files;
        }

        private static void Require(string[] args, int count, string usage)
        {
            if (args.Length < count) throw new ArgumentException("usage: ViewXFileDocTools " + usage);
        }

        private static bool Same(byte[] left, byte[] right)
        {
            if (left == null || right == null) return left == right;
            if (left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i]) return false;
            return true;
        }

        private static string FirstDifference(byte[] left, byte[] right)
        {
            int limit = Math.Min(left.Length, right.Length);
            for (int i = 0; i < limit; i++)
                if (left[i] != right[i])
                    return "0x" + i.ToString("X") + " (0x" + left[i].ToString("X2") + " vs 0x" + right[i].ToString("X2") + ")";
            return "length " + left.Length + " vs " + right.Length;
        }

        private static void PrintFirstDifference(byte[] left, byte[] right)
        {
            int limit = Math.Min(left.Length, right.Length);
            for (int i = 0; i < limit; i++)
            {
                if (left[i] == right[i]) continue;
                Console.WriteLine("first difference at 0x" + i.ToString("X") + ": " +
                                  "expected 0x" + left[i].ToString("X2") + ", got 0x" + right[i].ToString("X2"));
                return;
            }
            Console.WriteLine("lengths differ: " + left.Length + " vs " + right.Length);
        }

        private static string Describe(object value)
        {
            if (value == null) return "null";
            if (value is string text) return "\"" + Trim(text) + "\"";
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static string Trim(string text)
        {
            if (text == null) return string.Empty;
            string single = text.Replace("\r", " ").Replace("\n", " ");
            return single.Length <= 60 ? single : single.Substring(0, 57) + "...";
        }
    }
}








