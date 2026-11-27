# The remaining Geo SCADA file objects (CDBArchive, tables, logic, Python, XY plot)

[Русский](FILES.ru.md) | English

`ScxStorage/Docs` and `ScxStorage/Storage/DocFile.cs` parse and rebuild the content of the other
documents ViewX stores for database objects (mimics and graphs are covered by
[MIMIC.md](MIMIC.md) and [GRAPH.md](GRAPH.md)).

The criterion is the same: sequential parsing by declared lengths and counts, and a
**byte-exact round trip** of the whole file (container + body + tail).

## Layout of the library

| part | files |
|---|---|
| stream primitives | `ScxStorage/Mimic/Wire` - `ArchiveReader`/`ArchiveWriter`, with the `CStr` string form |
| file objects | `ScxStorage/Storage/DocFile.cs` (`DocFile` plus `CdbArchiveDoc`, `FileObjectDoc`, `PythonDoc`, `DataTableDoc`, `DocJson`) |
| document bodies | `ScxStorage/Docs/DocBodies.cs` (`CLogicST`, `CLogicFBD`, `CSchedule`, `CXYZPlot`) |
| tables and grids | `ScxStorage/Docs/DataGrid.cs`, `ScxStorage/Storage/DocFile.cs` |
| kind detection | `ScxDocument` (`DocumentKind.Other`): the kind is detected from the bytes, so `info`/`tree`/`json`/`roundtrip`/`verify`/`fetch` handle these files too |
| command line | `ViewXFileDocTools` (`doc-text`, `doc-set-text`; everything else uses the shared commands) |
| specification | `docs/FILES.md` |

## Result

```
ViewXFileDocTools verify samples\other_docs
files=16 ok=16 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 graph-fail=0 doc-fail=0 viewx-fail=0
mimics=0 layers=0 objects=0 viewx-objects=0
graphs=0 y-axes=0 traces=0
docs=16 CDBArchive:CDataGrid=2, CDBArchive:CLogicFBD=2, CDBArchive:CLogicST=2, CDBArchive:CSchedule=1, CDataTable=1, CFileObject=1, Python=7
```

| class | documents | what is parsed |
|---|---:|---|
| `CPythonProgram`, `CPythonLibrary` | 7 | the whole source text |
| `CDataTable` | 1 | version, base, all fields |
| `CDataGrid` | 2 | name, title, 38 fields, 50 groups × 38 cells |
| `CLogicSTProgram` | 2 | the whole ST text including embedded tag references |
| `CLogicFBDDiagram` | 2 | the FBD class table; the graph is opaque bytes |
| `CSchedule` | 1 | version, mode, 7 groups, 5 elements, 0 actions |
| `CXYPlot` | 1 | `CDataTarget` (title and axis captions); the rest is opaque bytes |

All 16 files are rebuilt byte for byte.

## Containers

### CDBArchive (logic, schedule, data grids)

```
WORD   2
CStr   class name            (WORD length + UTF-16; no FF FE FF)
WORD   0
DWORD  body length
BYTE[] body
BYTE[] tail                  (CDBObject / CLogicCore / CLogicDebug sections)
```

`CStr` is `CDBArchive`: a `WORD` length, UTF-16, then a `WORD 0` terminator. The tail
is server-side metadata of the object and its children; it is kept verbatim. The tail starts with
a section:

```
WORD 0xFFFF, CStr name, WORD 0, DWORD size1, WORD method, DWORD size2, data…
```

`size1` is measured from the `method` field to the end of the section (checked against
`CLogicDebug` / `CLogicCore`: `method + size1` coincides with the start of the next section).
Sections are not rebuilt: they come from the server and are refreshed by it when the object is
saved.

### CFileObject (XY plot)

The same container graphs use: `WORD 2`, `"CFileObject"`, `WORD 0`, `size1 = size2 + 14`,
`WORD 5`, `size2`, body, trailer (496 bytes).

### Flat documents

* Python: `WORD 1`, `DWORD character count`, UTF-16, `WORD 0`.
* `CDataTable`: the field block directly, see below.

## Document bodies

### Python (`CPythonProgram`, `CPythonLibrary`)

```
WORD  1
DWORD character count
UTF-16 text
WORD  0
```

Verified on 7 documents (including a library): the text length, the terminator and the whole file
match.

### `CDataTable` - data tables

`CDataTable` holds a base id and a list of fields; one record is written for each field:

```
WORD  3
DWORD base                     (+0x30c)
DWORD fieldCount
fieldCount × {
    DWORD  id
    CStr   name
    DWORD  type                (SCXFIELDTYPE)
    BYTE   indexed
    DWORD  size                (always 4 bytes)
    DWORD  flags               (+0x34)
    type == 6 ? DWORD extra : nothing
}
```

A size is always written as 4 bytes; the reader accepts only that form and
reports an error when a value does not fit.

### `CDataGrid` - data grids

`CDataGrid` holds a name, a title, fields and a group matrix:

```
WORD  2 | 3                    (3 with the newer archive version)
CStr  name
CStr  title
DWORD fieldCount
fieldCount × {
    CStr  name
    DWORD type
    DWORD width
    type == 6 ? DWORD extra
  : type == 5 ? CStr extraText
  : nothing
}
DWORD groupCount
groupCount × {
    [version > 2] DWORD id
    fieldCount × CStr cell
}
[version > 2] DWORD tail
```

Verified on both grids: 38 fields, 50 groups of 38 cells, and the end of the body coincides with
the declared length (798,384 and 716,484 bytes).

### `CLogicST` - structured text

`CLogicST` (version 3, mode 2) starts with a `WORD 1` header, then:

```
WORD  1
DWORD character count            (long string form)
UTF-16 text                      (2 × character count bytes)
WORD  0
```

Relative references are embedded in the text: `SerializeTag` - `DWORD 0xDEADBEEF`,
`DWORD byte length`, `DWORD 0`, UTF-16, `DWORD 0xCABBA6E5`. The reader splits the text into a
sequence of "text / tag" runs and the writer joins them again; `ViewXFileDocTools doc-text` prints the
original ST source and `ViewXFileDocTools doc-set-text` replaces the whole text (the tags are dropped when
it does).

### `CLogicFBD` - function block diagram

`CLogicFBD` (version 6, mode 2) starts with a `WORD 1` header, then:

```
WORD  1
DWORD graph length in bytes
BYTE[] graph
```

The graph starts with the class table:

```
WORD count, count × { WORD id; WORD name length; UTF-16 name; WORD 0 }
```

It is decoded (`CLogicInternalVariable`, `CLogicInputVariable`, …, `CLogicFBDConversion`). The
remaining bytes are the variables, function blocks and connections; they are kept as they are
(see "Limitations").

### `CSchedule` - schedules

`CSchedule` (version 3, mode 2) is laid out as follows:

```
WORD  3
BYTE  flag2b8
DWORD mode                     (2)
BYTE  flag2c0
CDBTempRef: DWORD 1; DWORD refId; WORD len; (len + 1) × 2 bytes of text
DWORD field318
DWORD groupCount
groupCount × { DWORD n; n × DWORD }
DWORD actionCount
actionCount × CScheduleAction
```

In the corpus: 7 groups (5 with the value 1020, 2 empty) and no actions. Actions are kept as
opaque bytes; modes/versions other than 3/2 are kept as they are too and are marked `unparsed`
in `Describe`.

### `CXYPlot` - XY plots

The body starts with a `CDataTarget` (3 animations: `Title`, `XAxis.Label`, `YAxis.Label`),
followed by fonts, colours, axes and curves. Only the `CDataTarget` is decoded; everything else
is kept as opaque bytes. The plot title is available as `XYPlotDocBody.Title`.

## Commands

```powershell
dotnet build ViewXFileDocTools.slnx

ViewXFileDocTools verify "samples\other_docs"         # 16/16: container + JSON
ViewXFileDocTools info   <file>                       # container and document body
ViewXFileDocTools tree   <file>                       # fields, groups, classes, animations
ViewXFileDocTools json   <file> [out.json]            # lossless model representation
ViewXFileDocTools roundtrip <file>                    # container + JSON
ViewXFileDocTools doc-text <file>                     # Python or ST source text
ViewXFileDocTools doc-set-text <in> <out> <txt file>  # replace that text (self-checked)
```

`info`, `tree`, `json`, `roundtrip` and `verify` detect the document kind themselves, so the same
commands work for mimics, graphs and these files.

## Live server check

Writing these classes to a live database (`setcontent`) has not been attempted: the documents
belong to a demonstration database, and the server rebuilds the `CDBObject` tail on write (already
shown on graphs: 496 → 494 bytes). Verification is limited to a full byte-exact round trip over all
16 documents of the database.

## How the samples were obtained

The samples were exported from the live database by walking `$Root` and calling
`GetDocumentContent` for every object (the same way the mimic corpus was obtained); files are
named `<class>.<path>.doc`. The 16 non-mimic documents live in `samples/other_docs`. Two unique
`CMimic` documents from the same dump are not part of the set - they are handled as mimics.

Any document can be fetched again:

```
ViewXFileDocTools fetch localhost "Symbol Library.Example Symbols.Clock Analogue.CalcTime" calc.doc
```

## Limitations

* `CLogicFBD`: the class table is decoded, the graph (variables, blocks, connections) is not; the
  graph bytes are preserved, so the file is rebuilt exactly, but the graph structure cannot be
  edited.
* `CXYPlot`: only `CDataTarget` is decoded; axes and curves are opaque bytes.
* `CSchedule`: version 3 and mode 2 are fully decoded (the only combination in the corpus); other
  variants are kept as they are.
* `CDataTable`: a size is read as a 4-byte value (that is how the archive layer writes
  every value in the corpus).
* `CDataGrid`: versions 2 and 3; field types 5 and 6 carry an extra value, the other types have
  no extra fields.
* `CMimic` is handled by `MimicFile`; `DocFile.FromBytes` refuses it explicitly so the models are
  never mixed.
* Graphs (`CGraphDoc`) are handled by `GraphFile`; the `CFileObject` container is the same for a
  graph and for an XY plot, so the kind is told apart by the first word of the body (a graph
  starts with `0x10`).
* The `CDBObject` tail (and `CLogicCore`/`CLogicDebug`) is neither parsed nor generated: it is
  carried over from the source file, like the cache descriptor of mimics and graphs.

## JSON

```json
{
  "format": "GeoSCADA.FileObject",
  "schemaVersion": 1,
  "document": {
    "$type": "CdbArchiveDoc",
    "Version": 2,
    "ClassName": "CDataGrid",
    "Reserved": 0,
    "Tail": "AAAA…",
    "Model": { "$type": "DataGridDocBody", "Version": 3, "Name": "…", "Title": "…",
               "Fields": [ … ], "Groups": [ … ], "Tail": 0 }
  }
}
```

The rules are the same as for mimics and graphs: `byte[]` is base64, abstract base classes
(`DocFile`, `IDocBody`, `LogicTextRun`) carry `$type`, numbers keep their precision. The
JSON → model → bytes cycle is checked by `verify` (`doc-fail`) and matches the source file.

## What is verified, and what is not

Every statement in this file was checked against the 16 documents of the corpus: each is parsed,
rebuilt and compared byte for byte, and a layout that does not fit shows up as a difference rather
than as a plausible parse. The limitations above list what is deliberately left as opaque bytes, so
"kept as they are" always means "the bytes go back unchanged", never "the meaning is guessed".
