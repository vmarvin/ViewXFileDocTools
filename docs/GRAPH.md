# Graph documents CGraphDoc (CGraph)

[Русский](GRAPH.ru.md) | English

`CGraph` is a Geo SCADA Expert (ClearSCADA) database object holding a chart/trend. Its content
(`IObjectConfiguration::GetDocumentContent`) is the `CArchive` stream of a `CGraphDoc` document,
which ViewX stores as it stands. That document is what `ScxStorage/Graph` handles: it is parsed into
an object model and rebuilt **byte for byte**.

The correctness criterion is the same as for mimics: sequential parsing without anchor searches
and a byte-identical result after `parse → serialize`.

## Layout of the library

| part | files |
|---|---|
| typed model | `ScxStorage/Graph/GraphModel.cs` (properties instead of fields, for JSON) |
| reader and writer | `ScxStorage/Graph/GraphReader.cs`, `GraphWriter.cs` |
| stream primitives | `ScxStorage/Mimic/Wire` - `ArchiveReader`/`ArchiveWriter`, including the `Tag` primitive |
| container | `ScxStorage/Storage/GraphContentStream.cs`, `GraphFile.cs` |
| kind detection | `ScxStorage/Storage/ScxDocument.cs` (mimic **or** graph) |
| command line | `ViewXFileDocTools graph-*`; `info`/`tree`/`json`/`roundtrip`/`verify` understand both kinds |
| JSON | `ViewXFileDocTools json` - the complete model (`"format": "GeoSCADA.Graph"`); the JSON → model → bytes cycle is verified |


## Result

```
ViewXFileDocTools verify samples\graphs
files=9 ok=9 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 graph-fail=0 viewx-fail=0
mimics=0 layers=0 objects=0 viewx-objects=0
graphs=9 y-axes=18 traces=21
```

All **9** `CGraph` documents that exist in the live database are parsed completely and rebuilt
byte for byte (body + container + trailer).

| file | bytes | y-axes | traces |
|---|---:|---:|---:|
| `Presentation.Maintain.NTMon.Graph` | 1323 | 1 | 1 |
| `Presentation.Operate.Embedded Trend` | 1478 | 2 | 1 |
| `Presentation.Operate.Full trend` | 2076 | 2 | 2 |
| `Presentation.Operate.Histogram` | 1887 | 2 | 2 |
| `Users.Document Stores.Admin Trends.WWTP` | 2500 | 1 | 2 |
| `Users.Document Stores.Engineer Trends.Maple St Circle Overview` | 4241 | 3 | 5 |
| `Users.Document Stores.Engineer Trends.Oak St Overview` | 4097 | 3 | 5 |
| `Users.Document Stores.Engineer Trends.WWTP Flow` | 1494 | 2 | 1 |
| `Users.Document Stores.Operator Trends.WWTP` | 2500 | 1 | 2 |

## Commands

```powershell
dotnet build ViewXFileDocTools.slnx

ViewXFileDocTools verify "samples\graphs"  # 9/9: body + container + JSON
ViewXFileDocTools info    "samples\graphs\CGraph.Presentation.Operate.Full trend.doc"
ViewXFileDocTools tree    <file>             # full tree
ViewXFileDocTools json    <file> [out.json]  # lossless model representation
ViewXFileDocTools roundtrip <file>
ViewXFileDocTools graph-body <file> <out.bin>         # document body only
ViewXFileDocTools graph-pack <template> <body> <out>  # body into the template's container
ViewXFileDocTools graph-set-title <in> <out> <text>
ViewXFileDocTools graph-set-axis-label <in> <out> <index> <text>
ViewXFileDocTools graph-set-trace-colour <in> <out> <index> <RRGGBB>
ViewXFileDocTools graph-set-font-size <in> <out> <index> <pt>
```

`info`, `tree`, `json` and `roundtrip` detect the document kind themselves, so the same commands
work for mimics; `graph-*` address a graph explicitly. The mimic format is described in
[MIMIC.md](MIMIC.md).

## The `CFileObject` container

The content of `CGraph` is exactly the `CFileObject` container mimics use, but **without** the
second wrapper (`CMimic`) and without `ZLIB`: graphs have `method = 5` (stored, no compression)
and the body follows the header immediately.

```
WORD     2                         container version
WORD     n, UTF-16 "CFileObject"   object name
WORD     0
DWORD    size1                     always size2 + 14
WORD     method                    5 = stored (mimics: 5 + "ZLIB" + zlib)
DWORD    size2                     document body length
BYTE[]   body
BYTE[]   trailer                   DB metadata, 496 bytes, unique per document
```

The trailer carries the identity/CRC of one specific document and is **not regenerated**:
`GraphContentStream` keeps it from the source file. For a new document the trailer has to come
from a template (`graph-pack <template> <body> <out>`) or be assigned explicitly.
`size1 = size2 + 14` is checked while parsing.

## Stream primitives

| primitive | bytes |
|---|---|
| `U8/U16/U32/U64` | little endian |
| `F64` | IEEE-754, byte order unchanged |
| `CStringW` | `FF FE FF` + length (`BYTE`; `0xFF` then `WORD`) + UTF-16 |
| `Tag` | `DWORD 0xDEADBEEF` + `DWORD` byte length + `DWORD 0` + UTF-16 + `DWORD 0xCABBA6E5` |

`Tag` is `SerializeTag`. It is used for relative references: when the
trend's system name is `"."`, a trace source reference is written as a tag, otherwise as a plain
`CStringW`.

Colours (`backColour`, `gridColour`, axis and trace colours) are stored as `0x00RRGGBB`; on load
ViewX converts them to `COLORREF` (`0xFFBBGGRR`). The model keeps the value exactly as stored.

## Document, version 0x10

```
WORD   0x10
4 ×    GraphFont    { CStringW name; F64 size; DWORD flags }
DWORD  backColour
DWORD  gridColour
Title
XAxis
DWORD  nYAxes,   n × GraphYAxis
DWORD  nTraces,  n × GraphTrace
DWORD  nStrings, n × CStringW
DWORD  nColumns, n × (DWORD id, DWORD value)
BYTE   flag483
BYTE   flag481
BYTE   flag482
DWORD  field410
```

Parsing is strictly sequential: the end of the last field must coincide with the end of the
body, otherwise `GraphFormatException` with the position is thrown.

### `CGraphTitle`

```
WORD   1
CStringW title text
CDataTarget
```

### `CGraphXAxis`, version 8

```
WORD   8
DWORD  c4
DWORD  mode            0 = fixed interval, otherwise a named period
if mode == 0:    QWORD startBits; QWORD endBits
else:            CStringW period ("Hour"); CStringW periodText ("1 Hour")
BYTE   flag34
BYTE   flag35          only when version > 7
DWORD  colour
BYTE   c8
BYTE   c9
BYTE   field24
```

`CGraphXAxis` has no `CDataTarget` block - it writes only these fields.

### `CGraphYAxis`, version 0x0E

```
WORD   0x0E
CStringW label
BYTE   flag68
BYTE   hasRef
if hasRef:    CStringW ref
              if ref == "." -> Tag, else -> CStringW refText
DWORD  c8
BYTE   e0
if c8 == 0:       QWORD d0; QWORD d8
BYTE   e1
BYTE   x128
if x128 == 0:     DWORD d12c; DWORD d130
CStringW caption
DWORD  f178
DWORD  f17c
CStringW format          ("#.##")
BYTE   flag198
DWORD  colour
BYTE   flag6c
CDataTarget
```

### `CGraphTrace`, version 0x16

```
WORD   0x16
CStringW text
CStringW axisName
BYTE   flagD8
BYTE   flagDC
BYTE[8] e0
BYTE[8] e8
BYTE   flagF0
DWORD  f4
BYTE[8] f8
BYTE   flag100         only when version > 0x12
BYTE   flag104         only when version > 0x14
BYTE[8] f108           only when version > 0x15
DWORD  colour
BYTE   flag110
DWORD  f118
BYTE   flag11C
BYTE   flag120
BYTE   flag124         only when version > 0x13
BYTE   flag128         only when version > 0x13
CStringW systemName    "." = relative references (tags)
DWORD  nSources, n × GraphTraceSource
BYTE   flag299
BYTE   flag298
BYTE   flag29A
DWORD  nBits
BYTE[nBits] flags      one byte per bit, not packed
CDataTarget
```

`nBits` is the **byte** count of the flag array (the writer emits a `bool` per bitset bit and the
reader consumes exactly that many bytes; verified for the values 0, 2, 3 and 6).

### `CGraphTraceSource`, version 3

```
WORD   3
reference: Tag when systemName == ".", otherwise CStringW
DWORD  f18
CStringW text
QWORD  f28
QWORD  f30
BYTE[8] f38
BYTE   flag1A4         only when version > 1
DWORD  f1A8           only when version > 2
```

### `CDataTarget`

```
WORD   0x11
DWORD  n
n ×    DWORD blobLen; BYTE[blobLen]; CStringW name; WORD; DWORD; DWORD
```

The same block mimics use, so model and layout are shared. `blob` is opaque: for the title it is
the quoted text (`'Custom Trend Page'`), for a trend's `Label` animation it is a structure with a
reference (`22 00 EF BE AD DE …`), so the bytes are kept as they are.

## What remains unverified

The live database contains only documents of version `0x10` with axes `8`, Y axes `0x0E`, traces
`0x16` and sources `3`. Those combinations - and only those - are accepted by the reader; older
layouts (document `0x35..0x0F`, axis `< 8`, trace `< 0x16`) are **not modelled** - the reader
reports an explicit error instead of guessing.

The branches listed below do not occur in the corpus, so nothing confirms what the product writes
there; the reader and writer accept them and carry the bytes through unchanged:

* `XAxis.mode == 0` - a fixed interval (two `QWORD`s) instead of a named period;
* a Y axis with a relative reference (`ref == "."`, `Tag`) and the `c8 == 0`, `x128 == 0` branches;
* an absolute system name on a trace (sources are plain `CStringW`) and several sources;
* `CDataTarget` animations with empty and non-empty blobs.

On the live server it was verified that a document written through `SetDocumentContent` reads
back and parses; branches absent from the corpus are not confirmed by ViewX itself - that would
need a graph with absolute references or a fixed interval.

Other limitations:

* only `method = 5` (stored body) is accepted; a compressed `CFileObject` body is not supported
  and none of the database's graphs has one;
* the tag markers (`0xDEADBEEF` / `0xCABBA6E5`) are fixed; the database layer writes exactly these
  two values and no other variant was seen;
* the trailer is not generated: it is either kept from the file that was read or taken from a
  template. The server rebuilds it on `SetDocumentContent`.

The exact meaning of the fields named `c4`, `f28`, `d8`, `f118` and so on is also not recovered:
they are scalars carried unchanged, and the format does not need to know what they mean.

## How the samples were obtained

All 9 documents were exported from the live database by walking `$Root` and calling
`IObjectConfiguration.GetDocumentContent` for every object that has a document (the same way the
mimic corpus was obtained). Files are named `<class>.<full path>.doc` and live in
`samples/graphs`; any of them can be fetched again:

```
ViewXFileDocTools fetch localhost "Presentation.Maintain.NTMon.Graph" my-graph.doc
```

## Live server check

The "edit → write to the database → read back" cycle was run on
`Presentation.Maintain.NTMon.Graph`:

```
ViewXFileDocTools fetch          localhost "Presentation.Maintain.NTMon.Graph" orig.doc  # 1321
ViewXFileDocTools graph-set-title orig.doc mod.doc "Roundtrip Probe"
ViewXFileDocTools push           localhost "Presentation.Maintain.NTMon.Graph" mod.doc
    stored      : class=CGraph version=4 crc=1262840070  warnings=0
ViewXFileDocTools fetch          localhost "Presentation.Maintain.NTMon.Graph" back.doc
ViewXFileDocTools graph-info     back.doc -> title 'Roundtrip Probe'
ViewXFileDocTools roundtrip      back.doc -> body/container/json identical (1321, body 789)
ViewXFileDocTools push           localhost "Presentation.Maintain.NTMon.Graph" orig.doc  # restore
ViewXFileDocTools fetch          localhost "Presentation.Maintain.NTMon.Graph" final.doc
ViewXFileDocTools graph-info     final.doc -> title 'My PC Processor'
ViewXFileDocTools roundtrip      final.doc -> identical (1321)
```

The server accepted the stream (`warnings=0`), returned the document with the new title, and a
repeated parse/rebuild matched byte for byte. An important detail: on `SetDocumentContent` the
server **rebuilds the trailer** (here 496 → 494 bytes, CRC and service fields change) while the
document body stays unchanged. That is why `GraphContentStream` keeps the trailer as opaque bytes
and never computes it; a document received from the database again is parsed and rebuilt with the
trailer the server returned.

The original content of the object was restored (title `My PC Processor`).
