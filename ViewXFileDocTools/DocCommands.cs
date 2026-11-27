// Commands for the remaining Geo SCADA file objects (CDBArchive documents, Python programs,
// data tables, XY plots). info/tree/json/roundtrip/verify dispatch here automatically; the two
// explicit commands are the text tools.
using System;
using System.Globalization;
using System.IO;
using System.Text;
using ScxStorage.Docs;
using ScxStorage.Storage;

namespace ViewXFileDocTools
{
    internal static partial class Program
    {
        // ---------------------------------------------------------------- commands

        private static int DocText(string[] args)
        {
            Require(args, 2, "doc-text <file>");
            ScxDocument opened = ScxDocument.Open(args[1]);
            if (opened.Kind != DocumentKind.Other)
            {
                Console.Error.WriteLine(args[1] + " is not a text bearing file object (" + opened.Kind + ")");
                return 2;
            }

            switch (opened.Other)
            {
                case PythonDoc python:
                    Console.Write(python.Text);
                    return 0;
                case CdbArchiveDoc archive when archive.Model is LogicStDocBody st:
                    Console.Write(st.PlainText);
                    return 0;
                default:
                    Console.Error.WriteLine("document has no text body: " + opened.Other.Kind);
                    return 1;
            }
        }

        private static int DocSetText(string[] args)
        {
            Require(args, 4, "doc-set-text <in> <out> <text file>");
            ScxDocument opened = ScxDocument.Open(args[1]);
            if (opened.Kind != DocumentKind.Other)
            {
                Console.Error.WriteLine(args[1] + " is not a text bearing file object (" + opened.Kind + ")");
                return 2;
            }

            string text = File.ReadAllText(args[3], Encoding.UTF8);
            switch (opened.Other)
            {
                case PythonDoc python:
                    python.Text = text;
                    break;
                case CdbArchiveDoc archive when archive.Model is LogicStDocBody st:
                    // A new source replaces every run; tag references are not reconstructed.
                    st.Runs.Clear();
                    st.Runs.Add(new LogicTextRunText { Text = text });
                    break;
                default:
                    Console.Error.WriteLine("document has no editable text body: " + opened.Other.Kind);
                    return 1;
            }

            byte[] written = opened.Other.ToBytes();
            File.WriteAllBytes(args[2], written);

            // Self-check: the edited document must parse and serialize back to the same bytes.
            DocFile again = DocFile.FromBytes(written);
            if (!Same(written, again.ToBytes()))
            {
                Console.Error.WriteLine("self-check FAILED");
                return 1;
            }
            Console.WriteLine("written " + args[2] + " (" + written.Length + " bytes), self-check OK");
            return 0;
        }

        // ---------------------------------------------------------------- info / tree

        /// <summary>Container and body summary, mirroring the mimic and graph `info`.</summary>
        internal static int DocInfo(string path, DocFile document)
        {
            byte[] bytes = File.ReadAllBytes(path);
            Console.WriteLine("file        : " + path + " (" + bytes.Length + " bytes, " + document.Kind + ")");

            switch (document)
            {
                case CdbArchiveDoc archive:
                    Console.WriteLine("container   : CDBArchive v" + archive.Version + " class='" +
                                      archive.ClassName + "' body=" +
                                      (archive.Model == null ? 0 : archive.Model.ToBytes().Length) +
                                      " tail=" + archive.Tail.Length + " byte(s)");
                    break;
                case FileObjectDoc file:
                    Console.WriteLine("container   : CFileObject v" + file.Version + " name='" + file.Name +
                                      "' method=" + file.Method + " body=" +
                                      (file.Model == null ? 0 : file.Model.ToBytes().Length) +
                                      " trailer=" + file.Trailer.Length + " byte(s)");
                    break;
                default:
                    Console.WriteLine("container   : none (plain document)");
                    break;
            }

            Console.WriteLine("body        : " + document.Describe);
            DocDetails(document, false);
            return 0;
        }

        /// <summary>Full document tree, mirroring the mimic and graph `tree`.</summary>
        internal static int DocTree(string path, DocFile document)
        {
            Console.WriteLine(document.Kind + ": " + document.Describe);
            DocDetails(document, true);
            return 0;
        }

        private static void DocDetails(DocFile document, bool full)
        {
            switch (document)
            {
                case PythonDoc python:
                    Console.WriteLine("text        : " + python.Text.Length + " character(s)");
                    return;

                case DataTableDoc table:
                    Console.WriteLine("base        : " + table.Base);
                    foreach (DataTableField field in table.Fields)
                        Console.WriteLine("  field " + field);
                    return;

                case CdbArchiveDoc archive:
                    DocBodyDetails(archive.Model, full);
                    return;

                case FileObjectDoc file:
                    DocBodyDetails(file.Model, full);
                    return;
            }
        }

        private static void DocBodyDetails(IDocBody body, bool full)
        {
            switch (body)
            {
                case DataGridDocBody grid:
                    Console.WriteLine("name        : '" + grid.Name + "'  title='" + grid.Title + "'");
                    Console.WriteLine("fields      : " + grid.Fields.Count);
                    foreach (DataGridField field in grid.Fields) Console.WriteLine("  " + field);
                    Console.WriteLine("groups      : " + grid.Groups.Count + " x " + grid.Fields.Count + " cell(s)");
                    if (!full) return;
                    foreach (DataGridGroup group in grid.Groups)
                    {
                        Console.WriteLine("  group " + group.Id + ": " +
                                          string.Join(" | ", group.Cells));
                    }
                    return;

                case LogicStDocBody st:
                    Console.WriteLine("runs        : " + st.Runs.Count + ", " + st.CharCount + " character(s)");
                    if (!full)
                    {
                        string plain = st.PlainText;
                        Console.WriteLine("text        : " + (plain.Length > 100 ? plain.Substring(0, 100) + "…" : plain));
                        return;
                    }
                    foreach (LogicTextRun run in st.Runs)
                    {
                        if (run is LogicTextRunText text) Console.WriteLine("  text: " + text.Text.Replace("\r", string.Empty));
                        else if (run is LogicTextRunTag tag) Console.WriteLine("  tag : " + tag.Reference);
                    }
                    return;

                case LogicFbdDocBody fbd:
                    Console.WriteLine("classes     : " + fbd.Classes.Count);
                    foreach (LogicClassDef definition in fbd.Classes) Console.WriteLine("  " + definition);
                    Console.WriteLine("graph       : " + (fbd.Graph.Length - fbd.ClassTableBytes) +
                                      " byte(s) after the class table (opaque)");
                    return;

                case ScheduleDocBody schedule:
                    if (schedule.Raw.Length > 0)
                    {
                        Console.WriteLine("body        : unparsed version/mode, " + schedule.Raw.Length + " byte(s)");
                        return;
                    }
                    Console.WriteLine("mode        : " + schedule.Mode + "  version " + schedule.Version);
                    Console.WriteLine("temp ref    : id=" + schedule.TempRefId + " length=" + schedule.TempRefLength);
                    Console.WriteLine("groups      : " + schedule.Groups.Count);
                    for (int i = 0; i < schedule.Groups.Count; i++)
                        Console.WriteLine("  group[" + i + "]: " + string.Join(", ", schedule.Groups[i]));
                    Console.WriteLine("actions     : " + schedule.ActionCount + " (" +
                                      schedule.ActionBytes.Length + " byte(s), opaque)");
                    return;

                case XYPlotDocBody plot:
                    Console.WriteLine("targets     : v0x" + plot.TargetsVersion.ToString("X") + ", " +
                                      plot.Animations.Count + " animation(s)");
                    foreach (ScxStorage.Graph.GraphAnimation animation in plot.Animations)
                        Console.WriteLine("  anim '" + animation.Name + "' len=" + animation.Blob.Length +
                                          " w=" + animation.Word + " d=" + animation.Dword + " rate=" + animation.Rate);
                    Console.WriteLine("remainder   : " + plot.Rest.Length + " byte(s) (opaque)");
                    return;

                case RawBody raw:
                    Console.WriteLine("body        : raw, " + raw.Data.Length + " byte(s)");
                    return;
            }
        }

        // ---------------------------------------------------------------- round trip

        internal static bool DocRoundTrip(string path, DocFile document)
        {
            byte[] rebuilt = document.ToBytes();
            // A JSON file is the model, not the document: there is no container to compare.
            bool jsonInput = string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);
            byte[] original = jsonInput ? rebuilt : File.ReadAllBytes(path);
            bool containerOk = Same(original, rebuilt);

            string json = DocJson.Serialize(document);
            DocFile fromJson = DocJson.Deserialize(json);
            bool jsonOk = Same(rebuilt, fromJson.ToBytes());

            Console.WriteLine("document    : " + original.Length + " -> " + rebuilt.Length +
                              (containerOk ? "  identical" : "  DIFFERENT"));
            Console.WriteLine("json        : " + json.Length + " chars, rebuild " + (jsonOk ? "identical" : "DIFFERENT"));
            if (!containerOk) PrintFirstDifference(original, rebuilt);
            return containerOk && jsonOk;
        }

        /// <summary>One file object for `verify`: container and JSON round trips.</summary>
        internal static bool DocCheck(string path, DocFile document, out string failure)
        {
            try
            {
                byte[] rebuilt = document.ToBytes();
                bool jsonInput = string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);
                if (!jsonInput)
                {
                    byte[] original = File.ReadAllBytes(path);
                    if (!Same(original, rebuilt))
                    {
                        failure = "container round-trip, first difference " + FirstDifference(original, rebuilt);
                        return false;
                    }
                }

                string json = DocJson.Serialize(document, false);
                byte[] fromJson = DocJson.Deserialize(json).ToBytes();
                if (!Same(rebuilt, fromJson))
                {
                    failure = "json round-trip, first difference " + FirstDifference(rebuilt, fromJson);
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

        /// <summary>Kind label used by the verify summary.</summary>
        internal static string DocKindLabel(DocFile document)
        {
            switch (document)
            {
                case PythonDoc _: return "Python";
                case DataTableDoc _: return "CDataTable";
                case FileObjectDoc file: return "CFileObject";
                case CdbArchiveDoc archive: return "CDBArchive:" + archive.ClassName;
                default: return document.Kind;
            }
        }
    }
}
