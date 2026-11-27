# ViewX FileDoc Tools — Geo SCADA Expert file objects in C#

[Русский](README.ru.md) | English

Managed (net48) implementation of the documents Geo SCADA Expert / ClearSCADA stores for its DB
objects - mimics, graphs and the remaining file objects (logic, schedules, data tables and grids,
Python programs, XY plots) - without the COM automation server:

| project | what it does |
|---|---|
| **ScxStorage** | formats `CMimic`, `CGraphDoc` and the remaining file objects: exact deserialization/serialization, JSON, `.sde` files, the content stream from `ClearScada.Client.dll` |
| **ViewXApp** | a managed copy of the `Serck.ViewXApplication` object model (`Serck` namespace, interfaces, `DispId`s, enumerations) on top of ScxStorage |
| **ViewXFileDocTools** | command line tool: inspect, verify, convert, exchange with a live system |
| **tools/ViewXGen** | generator of `ViewXApp/Generated/*.g.cs` from the ViewX type library |

Every layout in these documents is checked against documents the product itself produced:
**1190 mimics, 9 graphs and 16 other documents parse exactly and rebuild byte for byte** -
container, payload, JSON and the object model walk included.

## Documentation

* [docs/MIMIC.md](docs/MIMIC.md) - the `CMimicDoc` format: content stream container,
  primitives, document, parameters, layers, the object base block, every object class, JSON and
  the ViewXApp object model.
* [docs/GRAPH.md](docs/GRAPH.md) - the `CGraphDoc` format: `CFileObject` container, axes,
  traces, sources.
* [docs/FILES.md](docs/FILES.md) - the remaining file objects: `CDBArchive`, `CFileObject`,
  flat documents; bodies of ST/FBD logic, schedules, tables and grids, Python and XY plots.
* [ViewXApp/README.md](ViewXApp/README.md) - what the object model implements and how to
  port code from the COM interop.

Russian originals: [README.ru.md](README.ru.md), [docs/MIMIC.ru.md](docs/MIMIC.ru.md),
[docs/GRAPH.ru.md](docs/GRAPH.ru.md), [docs/FILES.ru.md](docs/FILES.ru.md),
[ViewXApp/README.ru.md](ViewXApp/README.ru.md).

## Building

```
dotnet build ViewXFileDocTools.slnx
```

The projects are SDK-style on `net48`. No project references `ClearScada.Client`: the Geo SCADA
client is loaded **dynamically** at run time, so the solution builds on a machine where it is not
installed. How it is located and loaded is described in
[Dynamic loading of the Geo SCADA client](#dynamic-loading-of-the-geo-scada-client).

## Verification against a live database

```
ViewXFileDocTools verify <directory with *.doc | file with a list>
```

```
files=1190 ok=1190 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 viewx-fail=0
viewx objects=9927
layers=1346 objects=51434
```

Four independent assertions are checked for every document:

1. **payload** - `MimicDocument.Parse(payload).ToArray()` equals the decompressed body;
2. **container** - the rebuilt content stream (prefix, zlib, cache descriptor) equals the source
   file byte for byte;
3. **json** - `MimicJson.Deserialize(MimicJson.Serialize(doc)).ToArray()` equals the payload;
4. **viewx** - the document opens through `ViewXApplication.Open(...)` and the object count from
   `IMimicDoc.Layers[i].Count` matches the model (`9927` top level objects, `1346` layers).

Graphs (`CGraphDoc`) are verified by the same command:

```
ViewXFileDocTools verify samples\graphs
files=9 ok=9 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 graph-fail=0 viewx-fail=0
mimics=0 layers=0 objects=0 viewx-objects=0
graphs=9 y-axes=18 traces=21
```

For them the `CGraphDoc` body, the `CFileObject` container and the JSON → model → bytes cycle are
checked; all three match byte for byte (18 Y axes and 21 traces).

The remaining file objects use the same command:

```
ViewXFileDocTools verify samples\other_docs
files=16 ok=16 ... doc-fail=0 ...
docs=16 CDBArchive:CDataGrid=2, CDBArchive:CLogicFBD=2, CDBArchive:CLogicST=2, CDBArchive:CSchedule=1, CDataTable=1, CFileObject=1, Python=7
```

For them the container (or the flat file) and the JSON → model → bytes cycle are checked. `verify`
detects the document kind itself, so one run over a directory can cover all three kinds.

Exports are checked object by object:

```
ViewXFileDocTools verify samples\exports
files=3 ok=3 ... sde-fail=0 ...
exports=3 export-objects=5 export-documents=4
```

```
ViewXFileDocTools sde-check exports\group-of-two.sde
ok   : ... - 3 object(s), 2 document(s), 5 layer(s), 45 object(s) in documents, 40 through ViewX
```

For an export the whole file is parsed and written back byte for byte first, then every document it
holds goes through the four checks above, and finally one document is put back through
`SetDocument` to prove the record framing reproduces the file.

`verify samples` covers everything committed here - `files=28 ok=28`, 9 graphs, 16 file objects and
3 exports.

## Formats

### Content stream (what `GetDocumentContent` returns)

```
0x00  WORD   2
0x02  WORD   6, "CMimic", WORD 0
0x12  DWORD  3
0x16  WORD   1, BYTE 0
0x19  WORD   0xFFFF
0x1B  WORD   11, "CFileObject", WORD 0
0x35  DWORD  size1 = compressed + 22
0x39  WORD   5
0x3B  DWORD  size2 = compressed + 8
0x3F  "ZLIB"
0x43  DWORD  uncompressed length
0x47  zlib stream
      ViewX cache descriptor ("CDBObject" …), kept as is
```

The prefix is byte-identical in all 1184 documents of the live database (only the two length
fields differ). The cache descriptor is never regenerated: it holds ViewX accounting data (user,
timestamps, references), so it is carried over unchanged - which is why an unmodified document is
written back byte for byte while a modified one is recompressed.

### `.sde` (an export of configuration objects)

```
0x00  DWORD 0x900DBEEF
0x04  WORD  format version 3..7 (7 in every export of 6.88)
0x06  WORD build major, WORD build minor, WORD build build     6.88.9742
      CStr area of interest name                     (version 7 and later)
      DWORD root count - always 1
      record tree:  CStr class, CStr name, [DWORD child count, child records ...]
      template instance table: { CStr relative name, DWORD, BSTR } ... empty CStr
      objects:      one record per object, in tree order:
                    WORD 2, CStr class,
                    { DWORD byte count, that many bytes, WORD links
                      [links == 0: { CStr name, CStr class, one nested record } ...] } ...
                    until the class name is empty
```

The configuration record of a `CMimic` **is** the content stream `GetDocumentContent` returns, so a
document inside a group export is read and written by exactly the same code as a single-object
export, and only the tree and the per-object records around it are extra. `SdeExport` exposes the
tree, the record segments of every object and the documents; saving copies untouched records from
the source file, so an export that was only read is written back byte for byte.

A child count is written only for classes derived from `CGroup` - that follows from the database
schema, not from the file - so the reader carries the table in `SdeContainerClasses`, and a class
outside it is promoted when that is the only reading that makes the tree and the records line up.
The record of a class without configuration of its own starts with its base class (`CGraph` is
recorded as `CFileObject`), so `SdeObject.RecordClass` and `SdeObject.ClassName` are kept apart.

Verified on five exports of a live 6.88 system - one mimic, two more mimics, a group of 311 objects
with 216 documents, and a group of users - every one round-trips byte for byte.

### Graph (`CFileObject`, `method = 5`)

The content of `CGraph` is the same `CFileObject` container, but without the second `CMimic`
wrapper and without `ZLIB`: the body follows the header immediately.

```
WORD   2
WORD   n, UTF-16 "CFileObject"
WORD   0
DWORD  size1        always size2 + 14
WORD   method       5 = stored
DWORD  size2        body length
BYTE[] body         CGraphDoc (see docs/GRAPH.md)
BYTE[] trailer      DB metadata, unique per document
```

The trailer is not generated: it is taken from the file that was read, and for a new document
from a template (`ViewXFileDocTools graph-pack <template> <body> <out>`). The body is a `CGraphDoc`
version `0x10` (4 fonts, colours, title, X axis, Y axes, traces, sources, columns); its field
specification is [docs/GRAPH.md](docs/GRAPH.md).

### The remaining file objects

Three shapes (details in [docs/FILES.md](docs/FILES.md)):

```
CDBArchive   WORD 2, CString class, WORD 0, DWORD body length, body, tail
             classes CDataGrid, CLogicST, CLogicFBD, CSchedule
CFileObject  WORD 2, "CFileObject", WORD 0, size1, WORD 5, size2, body, trailer
             CXYPlot - the same container graphs use; the body tells them apart
flat         Python:     WORD 1, DWORD character count, UTF-16, WORD 0
             CDataTable: WORD 3, base, fields
```

The `CDBObject` / `CLogicCore` / `CLogicDebug` tail is server metadata: it is carried over as is,
like the cache descriptor of mimics.

### Document JSON

```json
{
  "format": "GeoSCADA.Mimic",
  "schemaVersion": 1,
  "document": {
    "Version": 59,
    "Ids": ["b69392a5-…", "…"],
    "Flags": 14737632,
    "Flags2": 1,
    "Parameters": { "Version": 6, "Items": [ … ] },
    "Image": {
      "Version": 10,
      "Layers": [
        { "$type": "DrawGroup", "Type": "DrwGroup", "Name": "Background",
          "Header": { "Attributes": [ { "Key": 2147549469,
            "Value": { "$type": "BrushInfo", "B28": 1, "D2C": 4286545791, … } } ] },
          "Children": [ … ] }
      ],
      "ViewCount": 0, "E8": 0, "EC": 0, "D8": 0, "E0": 0, "FC": 0, "F0": 0, "F4": 0, "F8": 0
    },
    "Script": null,
    "TailByte": 0
  }
}
```

A graph is written the same way with `"format": "GeoSCADA.Graph"`; the model fields are those of
[docs/GRAPH.md](docs/GRAPH.md) (`Fonts`, `Title`, `XAxis`, `YAxes`, `Traces`, `Columns`, …).

Mapping rules: `byte[]` is base64, enumerations are written by name, `Guid` as a string, numbers
keep their precision (`ulong` never becomes a `double`); fields absent from the stream (for
example `D44` of a brush or `C8` of a menu action) are written as `null`. Abstract base classes
(`DrawObject`, `GdiAttribute`, `PickItem`) carry a `"$type"` discriminator.

## ViewXFileDocTools

| command | purpose |
|---|---|
| `info <file>` | container and document summary (mimic, graph or file object) |
| `tree <file>` | layers and objects, axes and traces, fields and groups |
| `roundtrip <file>` | parse → build → byte comparison (body, container, JSON) |
| `json <file> [out.json]` | JSON representation |
| `fromjson <in.json> <out>` | document from JSON |
| `verify <dir\|list>` | every check over a corpus (all document kinds) |
| `jsontrip <file>` | diagnose a JSON cycle difference |
| `sde <file>` | object tree of an export, with its documents |
| `sde-extract <file> <out>` | content stream of a single-document export |
| `sde-extract-all <file> <dir>` | every document of an export, one file per object |
| `sde-replace <file> <object> <doc> <out>` | put a document into an export (the record is re-framed) |
| `sde-check <file>` | export round trip and every check on every document it holds |
| `viewx <file>` | walk the document through the ViewXApp object model |
| `graph-info <file>` | container and document of a graph |
| `graph-tree <file>` | axes, traces and sources of a graph |
| `graph-body <file> <out>` | extract the `CGraphDoc` body |
| `graph-pack <template> <body> <out>` | put a body into the template's container (with its trailer) |
| `graph-set-title`, `graph-set-axis-label`, `graph-set-trace-colour`, `graph-set-font-size` | edit a graph and write it back in the same format |
| `doc-text <file>` | source text of a Python program or an ST document |
| `doc-set-text <in> <out> <txt>` | replace that text (self-checked) |
| `fetch <server> <path> <out>` | read a document through the Geo SCADA client (dynamically) |
| `push <server> <path> <file>` | write a document back to the server |
| `client` | report which `ClearScada.Client.dll` was found and loaded |

`fetch`/`push` work with a live system: a `ClearScada.Client.Simple.Connection`, a "provisional
logon" with the current Windows account when needed, and the content read and written through
`IObjectConfiguration.GetDocumentContent` / `SetDocumentContent`.

### Dynamic loading of the Geo SCADA client

`ClearScada.Client.dll` is a separately installed, closed component, so the project has neither a
`<Reference>` nor a `HintPath`: `ViewXFileDocTools` builds on a machine without Geo SCADA. Everything it
needs (`Connection`, `IObjectConfiguration`, `ObjectDetails`, `Warning`) is called through
reflection in [ViewXFileDocTools/ClearScadaClient.cs](ViewXFileDocTools/ClearScadaClient.cs). The assembly is
searched for in this order:

1. the directory named by the `VIEWXFILEDOC_CLIENT_DIR` environment variable;
2. `C:\Program Files\Schneider Electric\ClearSCADA Client`;
3. the directory of the application itself (a local copy).

The directory that was found is also set as the native DLL search path (`SetDllDirectory`),
because the client works through `DBClient.dll` and other native libraries next to it, while its
own managed dependencies (`NLog.dll`) are resolved from the same directory by an
`AssemblyResolve` handler. If the client is missing, the command exits with code 3 and says what
to install; `ViewXFileDocTools client` shows the path and version that were found.

## Using the libraries

```csharp
using ScxStorage.Mimic;
using ScxStorage.Storage;

// a file: .sde, .doc (content stream) or .json - the format is detected from the name and bytes
MimicFile file = MimicFile.Open(@"C:\mimics\Product.sde");
MimicDocument document = file.Document;

foreach (DrawGroup layer in document.Image.Layers)
{
    Console.WriteLine(layer.Name + ": " + layer.Children.Count);
    foreach (DrawObject o in layer.SelfAndDescendants())
        Console.WriteLine("  " + o.ClassName + " '" + o.Name + "'");
}

file.Save(@"C:\mimics\Product-copy.sde");       // the format of the source file

// a stream from ClearScada.Client (a MemoryStream from GetDocumentContent)
MimicContentStream content = MimicContentStream.FromStream(serverStream);
MimicDocument fromServer = content.Document;
content.Document.Layers[0].Name = "Renamed";
MemoryStream back = content.ToMemoryStream();   // for SetDocumentContent

// JSON
string json = MimicJson.Serialize(document);
MimicDocument restored = MimicJson.Deserialize(json);

// a graph: same entry point, different document kind
ScxDocument graphFile = ScxDocument.Open(@"C:\mimics\Full trend.doc");
if (graphFile.Kind == DocumentKind.Graph)
{
    GraphDocument graph = graphFile.Graph.Document;
    Console.WriteLine(graph.Title.Text + ": " + graph.YAxes.Count + " axes, " +
                      graph.Traces.Count + " traces");
    graph.Title.Text = "Renamed";                     // the model is editable
    graphFile.Save(@"C:\mimics\Full trend copy.doc"); // container, trailer preserved
}
```

```csharp
// the ViewX Automation style object model
Serck.ApplicationClass application = Serck.ViewXApplication.Open(file);
var docs = (Serck.IViewXDocs)application.Mimics;
var mimic = (Serck.IMimicDoc)docs[0];

Serck.DrwLayers layers = mimic.Layers;
for (int i = 0; i < layers.Count; i++)
{
    Serck.DrwGroup layer = layers[i];
    for (int j = 0; j < layer.Count; j++)
    {
        Serck.DrwObject o = layer[j];
        Console.WriteLine(o.Type + " " + o.Name + " (" + o.X1 + "," + o.Y1 + ")");
    }
}
```

Porting details for COM code: [ViewXApp/README.md](ViewXApp/README.md).

## Boundaries

* `CDrwImage.view` (the list of named views inside a document) is not reconstructed: the corpus
  has `viewCount = 0` everywhere, and a non-zero value makes the parser fail with an explicit
  error.
* Older schema versions (polyline < 17, text < 0x0E, group 6-14, document 0x35-0x38) are not
  modelled - the current writer does not produce them.
* `.sde` exports are read for the version 6 and 7 layout 6.88 writes; the area-of-interest block of
  format version 5 is not decoded and a file with it is rejected. The template instance table is
  validated but kept as bytes rather than interpreted. Whether a record owns children follows the
  class, and `SdeContainerClasses` lists the CGroup-derived classes of a 6.88 database; a class
  outside the table is promoted automatically when that is the only reading that makes the file
  line up, and reported through `UnlistedContainerClasses`.
* The ViewX cache descriptor is carried over unchanged; its fields are not interpreted. A document
  built from scratch out of JSON (`MimicJson.Deserialize` → `ToArray`) therefore has an empty
  descriptor: the `CDBObject` record layout is not reconstructed. To write to a server, use the
  stream you got from `GetDocumentContent` - then the descriptor is preserved.
* Graphs: only the current combination of versions is accepted (document `0x10`, axis `8`, Y axis
  `0x0E`, trace `0x16`, source `3`) and only `method = 5` (stored). The trailer, as for mimics, is
  carried over rather than computed; older branches of the format are not modelled.
* Graphs are not exposed through the ViewXApp object model: the `IGraphDoc`, `IGraphXAxis`,
  `IGraphTrace` and other interfaces are declared (code written against COM compiles), but only
  reading and writing the document itself is implemented, at the ScxStorage level.
* The remaining file objects: for `CLogicFBD` the class table is decoded while the graph itself is
  opaque bytes; for `CXYZPlot` the `CDataTarget` (title, axis captions) is decoded while axes and
  curves are bytes; `CSchedule` is fully decoded for version 3 and mode 2, other variants are kept
  as they are. An unknown body class is kept as `RawBody`, so the file still rebuilds byte for
  byte.
* In the ViewXApp object model the document structure is readable, but changing geometry, palettes
  and most pen/brush/font properties is not implemented (those members throw
  `ViewXNotSupportedException` with the member name). The full list is in ViewXApp/README.md.

## Standing of this specification

The formats are not documented by Schneider Electric. What is written here is an independent
description of the bytes the product reads and writes, together with an implementation that
reproduces them: every document in the corpus is parsed, rebuilt and compared byte for byte, and
where a branch of a format does not occur in the corpus the text says so instead of guessing at its
meaning.

This is an independent project. It is not affiliated with, endorsed by or supported by Schneider
Electric; Geo SCADA Expert and ClearSCADA are trademarks of their respective owners. No Schneider
Electric source code, binaries or type libraries are redistributed here.

Field specifications: mimics - [docs/MIMIC.md](docs/MIMIC.md), graphs - [docs/GRAPH.md](docs/GRAPH.md),
the remaining file objects - [docs/FILES.md](docs/FILES.md). Samples: `samples/graphs` (9 documents
from a live database), `samples/other_docs` (16 documents) and `samples/exports` (3 exports); the
full mimic corpus is not committed because of its size.
