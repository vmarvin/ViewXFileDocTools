# Mimic documents CMimicDoc (CMimic)

[Русский](MIMIC.ru.md) | English

`CMimic` is a Geo SCADA Expert (ClearSCADA) database object holding a graphical page. Its content
(`IObjectConfiguration::GetDocumentContent`) is a `CFileObject` container wrapping the `CArchive`
stream of a `CMimicDoc` document (ViewX writes it through `CMimicDoc`). That
document is what `ScxStorage/Mimic` handles: it is parsed into an object model and rebuilt **byte
for byte**.

The correctness criterion is the same as for graphs: sequential parsing without anchor searches
and a byte-identical result after `parse → serialize`. Fields are read in the order the format
places them, and any misunderstanding of it shows up as a byte difference rather than as an
"almost right" parse.

## Layout of the library

`ScxStorage/Mimic` is organised around one criterion: the model has to be a faithful stand-in for
the bytes rather than a parsed approximation of them.

| part | files |
|---|---|
| stream primitives | `ScxStorage/Mimic/Wire` - `ArchiveReader`/`ArchiveWriter`: `CStringW`, `Moniker`, `Tag`, `Point` |
| typed model | `ScxStorage/Mimic/Model/Document.cs`, `DrawObject.cs`, `DrawObjects.cs` |
| one class per object kind | `Attributes.cs`, `Geometry.cs`, `Pick.cs`, `DrawObjects.cs` |
| container, JSON and file forms | `ScxStorage/Storage/MimicContentStream.cs`, `MimicFile.cs`, `ScxDocument.cs`, `SdeExport.cs` |
| command line | `ViewXFileDocTools` |
| this specification | `docs/MIMIC.md` |

The model is a set of classes with named properties rather than a flat list of fields, and the
property order is exactly the order of the stream, so the byte-exact round trip remained the
criterion while JSON became readable.

## Result

```
ViewXFileDocTools verify <directory with *.doc | file with a list>
files=1190 ok=1190 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 graph-fail=0 viewx-fail=0
mimics=1190 layers=1346 objects=51434 viewx-objects=9927
graphs=0 y-axes=0 traces=0
```

All **1190** documents of the live database are parsed completely and rebuilt byte for byte. `ok`
means that all four checks passed for the document:

1. **payload** - `MimicDocument.Parse(payload).ToArray()` equals the decompressed body;
2. **container** - the rebuilt content stream (prefix, zlib, cache descriptor) equals the source
   file;
3. **json** - `MimicJson.Deserialize(MimicJson.Serialize(doc)).ToArray()` equals the payload;
4. **viewx** - the document opens through `ViewXApplication.Open(...)` and the object count from
   `IMimicDoc.Layers[i].Count` (`9927`) matches the model.

Smaller reference documents:

| file | bytes (container) | body | layers | objects (with layers) |
|---|---:|---:|---:|---:|
| `Symbol Library.Static Symbols.Common.Pipes.Pipe Horizontal` | 1067 | 745 | 1 | 2 |
| `Presentation.Product Life Cycle` | 2716 | 15896 | 4 | 42 |
| `Presentation.Operate.Navigation` | 4098 | 8490 | 3 | 22 |
| `Opening Page` | 3313621 | 3360953 | 3 | 34 |

## Commands

```powershell
dotnet build ViewXFileDocTools.slnx

ViewXFileDocTools verify "<directory with the corpus>"  # 1190/1190
ViewXFileDocTools info   "<corpus>\Presentation.Product Life Cycle.doc"
ViewXFileDocTools tree   <file>                            # layers and objects
ViewXFileDocTools json   <file> [out.json]                 # lossless model representation
ViewXFileDocTools fromjson <in.json> <out>                 # JSON -> content stream
ViewXFileDocTools roundtrip <file>                         # payload + container + JSON
ViewXFileDocTools viewx  <file>                            # walk through the object model
ViewXFileDocTools sde    <file>                            # .sde export tree and documents
ViewXFileDocTools sde-extract <file> <out>                 # content stream out of a single-object .sde
ViewXFileDocTools sde-extract-all <file> <dir>             # every document of an export
ViewXFileDocTools sde-replace <file> <object> <doc> <out>  # put a document into an export
ViewXFileDocTools sde-check <file>                         # export and each document, round trip
ViewXFileDocTools fetch  localhost "<path>" orig.doc       # read from the live database
ViewXFileDocTools push   localhost "<path>" mod.doc        # write to the live database
```

`info`, `tree`, `json` and `roundtrip` detect the document kind themselves, so the same commands
work for graphs as well (`docs/GRAPH.md`); `viewx`, `sde*`, `fetch` and `push` are for mimics.

## The content stream container

What `GetDocumentContent` returns for `CMimic` is a prefix, a zlib stream and the ViewX cache
descriptor:

```
0x00  WORD   2
0x02  WORD   6, "CMimic", WORD 0              payload class
0x12  DWORD  3
0x16  WORD   1, BYTE 0
0x19  WORD   0xFFFF
0x1B  WORD   11, "CFileObject", WORD 0        payload name
0x35  DWORD  size1 = compressed + 22
0x39  WORD   5
0x3B  DWORD  size2 = compressed + 8
0x3F  "ZLIB"
0x43  DWORD  uncompressed length
0x47  zlib stream (compressed bytes)
      ViewX cache descriptor ("CDBObject" …), variable length
```

The prefix is byte-identical in all 1184 files of the live database (only the sizes differ),
`size1 = size2 + 14` is checked while parsing, and the zlib length is taken as `size2 − 8`.

The cache descriptor (`CDBObject`, user, timestamps, references) is **not regenerated**: it is
carried over from the source file, which is why an unmodified document is written back byte for
byte. A document built from scratch (from JSON, for example) gets an empty descriptor; to write to
a server, use the stream you got from `GetDocumentContent`.

### `.sde`: an export of configuration objects

`.sde` is an export file, not a mimic container: it holds a tree of configuration objects and one
configuration record for each of them. The reader in `ScxStorage/Storage/SdeExport.cs` applies these
rules strictly: the export is meant to travel between databases, so its structure is self-checking.

```
0x00  DWORD magic 0x900DBEEF
0x04  WORD  format version 3..7 (7 for every export of 6.88)
0x06  WORD build major, WORD build minor, WORD build build      6.88.9742
      [version >= 7] CStr area of interest name
      DWORD root count - always 1, nothing else is accepted
      record tree, one record per object, preorder:
          CStr class name, CStr object name
          [DWORD child count, that many child records]      - CGroup-derived classes only
      [version > 5] template instance table:
          { CStr relative name, DWORD, BSTR } ... terminated by an empty CStr
          zero padding up to the objects section
      objects section, one record per object, in the same order:
          WORD 2 (record type), CStr class name,
          { DWORD byte count, that many bytes, WORD links
            [links == 0: { CStr name, CStr class, one nested record } ...] } ...
          repeated until the class name is empty
```

The file carries the magic, the version and the build version of the exporting server, the area of
interest, the constant root count, the record tree, the template instance table (the objects for
which a template instance is recorded, by relative name and reference) and finally one
configuration record per object, in tree order. Whether a record carries a child count follows from
the object's class - only classes derived from `CGroup` do - and nothing in the record marks it.

Because the record of a `CMimic` is byte for byte the content stream of the section above, a
document inside a group export is read and written by `MimicContentStream` exactly like a
single-object export; only the tree, the template table and the records of the other objects are
extra. `SdeExport` keeps the source bytes and copies untouched records verbatim, so reading and
saving an export reproduces the file byte for byte, while a record whose document was replaced is
re-serialized from that document (its byte counts come from the content stream's own `size1`/`size2`).

Two facts are not in the stream and have to be supplied:

* **child counts** - whether a class derives from `CGroup` is schema knowledge, not stream content;
  a 6.88 database answers `CGroup`, `CTemplate`, `CTemplateInstance` and `COperatorDocStore`. The
  reader carries that table (`SdeContainerClasses`) and, when a file does not line up, promotes an
  unlisted class if that is the only reading that reconciles the tree with the object records; the
  class is reported through `SdeExport.UnlistedContainerClasses`.
* **the class a record starts with** - a class without configuration of its own is recorded under
  its base class: a `CGraph` starts its record with `CFileObject`, a `COperatorDocStore` with
  `CGroup`. `SdeObject.RecordClass` holds the record's class, `SdeObject.ClassName` the class the
  tree names.

Verified on five exports of a live 6.88 system: `product.sde` and `pipe.sde` (one mimic each),
`opening.sde` (one mimic, 3.3 MB), a group of 311 objects holding 216 documents (20.8 MB) and a
group of 19 objects holding a document and a 6.9 MB password blocklist. Every export round-trips
byte for byte, and every document passes the payload, nested-container, JSON and ViewX checks.

## Stream primitives

| primitive | bytes |
|---|---|
| `U8/U16/U32/U64` | little endian |
| `F32/F64` | IEEE-754, byte order unchanged |
| `CStringW` | `FF FE FF` + length (`BYTE`; `0xFF` then `WORD`) + UTF-16 |
| `Moniker` | `DWORD 0x0BADF00D` + `DWORD` byte length + UTF-16 + `DWORD 0xC001D00D`; an empty moniker is allowed |
| `Tag` | `DWORD 0xDEADBEEF` + `DWORD` byte length + `DWORD 0` + UTF-16 + `DWORD 0xCABBA6E5` |
| `CDrwPoint` | `BYTE` version (2; version 1 carries one extra byte) + `LONG x` + `LONG y` |
| `CDrwPath` | `WORD 1` + `DWORD n` + `n × (LONG x, LONG y)` - **no** version byte per point |
| `SerializeGUID` | `DWORD` + `WORD` + `WORD` + 8 bytes (identical to `Guid.ToByteArray`) |

`Moniker` is the object path (`SCX:////CMimic/…`), used by embedded mimics and graphs. `Tag` is
used for script tags and relative references.

## Document, versions 0x35…0x3B

`CMimicDoc`:

```
WORD   version        0x35..0x3B (0x3B in the live database)
5 ×    GUID           document identifiers
DWORD  flags          this+0x388
[> 0x39] BYTE flags2  this+0x38c
CDataGroupParam       parameters
CDrwImage             layers
BYTE   scriptFlag     0 = no script, 1 = CScriptConfiguration follows
[if 1] CScriptConfiguration
[> 0x3A] BYTE tail    this+0x6c0
```

The end of the last field must coincide with the end of the stream - that is the check of
nesting and counts: every block is read by its declared count, and the remainder after the last
field must be zero.

### Parameters: `CDataGroupParam` / `CDataItemParam`

`CDataGroupParam`:

```
WORD  version     5 or 6 (the writer always emits 6)
DWORD count
count × CDataItemParam
```

`CDataItemParam`:

```
DWORD    id
CStringW name          "LinkName", "Page.Title", …
GUID     guid
[version < 6] WORD + CStringW   (legacy pair, read and discarded)
VARIANT  value         COleVariant
[version > 5] BYTE hasChildren
              DWORD parentId      0xFFFFFFFF = no parent
              [hasChildren ≠ 0] GUID, GUID
```

A `VARIANT` in the stream is a `WORD` vartype plus a payload per type: `EMPTY/NULL` - 0 bytes,
`UI1` - 1, `I2/BOOL/UI2` - 2, `I4/R4/ERROR/UI4/INT` - 4, `R8/CY/DATE/I8/UI8` - 8, `BSTR` - a
`DWORD` byte length + UTF-16. The payload is kept as is: it is a union, and only its width and
bytes are provably portable.

### `CDrwImage` - layers

`CDrwImage`:

```
WORD  10                      version
WORD  layerCount
layerCount × (CDrwGroup layer, BYTE active)   the byte is written by CDrwImage after the layer
WORD  viewCount
viewCount × CDrwView
DWORD +0xE8
DWORD +0xEC
QWORD +0xD8                   written as raw 8 bytes
QWORD +0xE0
DWORD +0xFC
BYTE  +0xF0
DWORD +0xF4
DWORD +0xF8
```

A layer is `CDrwGroup` called **without** the `DrwType` tag (a layer has no parent
group), so it always carries the extended header. The layer name ViewX shows (`Background`,
`Header`, …) is the group name of the base block; the string in the extended header (+0x1e0) is
empty in the corpus.

### `CDrwGroup` - group and layer

`CDrwGroup`:

```
BYTE  0x10                     group schema version
[layer only] extended header:
    BYTE  nsub
    nsub × (DWORD key, attribute)
    DWORD  +0x1d8
    CStringW +0x1e0
    QWORD  +0x1e8
    DWORD  +0x1f0
    DWORD  +0x1f4
    BYTE   +0x1f8
    BYTE   +0x1f9
    BYTE  paletteCount
    paletteCount × DWORD  (+0x20c …)
WORD  3                        contents block version
DWORD count
count × (DWORD DrwType, object)
CDataTarget
CDrwObject
```

The layer attribute map keys and their classes:

| key | class |
|---|---|
| `0x8001011D`, `0x8001011E`, `0x80010140`, `0x80010141`, `0x80010142` | `CDrwBrushInfo` |
| `0x8001011F`, `0x8001015D` | `CDrwPenInfo` |
| `0x80010120`, `0x80010143` | `CDrwFontInfo` |
| `0x8001014D` | `CDrwPipeBrush` |

Two of the keys (`0x8001011D`/`1E`, brush, and `0x8001011F`, pen) name their class in the block
that follows. For the remaining keys the block carries no class name, so the class is identified by
the schema version byte of the block itself (brush 3, pen 3/4, font 5, pipe brush 1) and confirmed
by an exact fit of the whole contents block on all 1346 layers.

## The object

### `CDrwObject` - the base block

`CDrwObject`, written last for every object:

```
BYTE     9
CStringW name
BYTE     visible
CDrwPickMenu
CStringW text2                 tooltip
BYTE     kind
CDrwPath
[path n > 0] QWORD, QWORD, QWORD, BYTE
```

The three `QWORD`s and the byte after a non-empty path are separate object fields (not part of the
path); the model keeps them as `ExtentData` (A, B, C, Flag).

### `CDrwPath`, `CDrwPoint`, `CDrwSegment`

`CDrwPath`: `WORD 1`, `DWORD n`, `n × (LONG x, LONG y)` - path points
have **no** version byte, unlike `CDrwPoint`.

`CDrwPoint`: a `BYTE` version (`2`; version `1` has one extra byte),
`LONG x`, `LONG y`.

`CDrwSegment`: `BYTE 3`, `BYTE (style << 4 | count)`,
`count × CDrwPoint`.

### `CDrwPickMenu` - the context menu

`CDrwPickMenu`: `WORD 3`, `CDrwPickMenuBase`, `CStringW`, `BYTE`.

`CDrwPickMenuBase`: `WORD 1`, `DWORD n`,
`n × (BYTE isSubMenu, item)`; `isSubMenu = 0` means `CDrwPickAction`, anything else means
`CDrwPickSubMenu`.

`CDrwPickAction`:

```
WORD   version      7..10
DWORD  kind         +0x20 (see DrwPickType)
CStringW caption    +0x18
Moniker             +0x88
Moniker             +0x90
DWORD  +0xb8, +0xbc, +0xc0, +0xc4
[version > 9] BYTE +0xc8
DWORD  +0xcc
BYTE flag + CDrwPickActionArgs   (+0xa0)
BYTE flag + CDrwPickActionArgs   (+0xa8)
[version > 7] CDataTarget
```

`CDrwPickSubMenu`: `WORD 1`, `CStringW` (caption), `CDrwPickMenuBase`. The block carries no class
name of its own; it is the only pick-menu variant whose payload starts with `WORD 1` followed by a
caption and a base menu, which is how the reader tells it apart.

`CDrwPickActionArgs`: `WORD 1`, `CPropertyData`, `CDataTarget`.
`CPropertyData`: `WORD 2`, `DWORD n`, `n × (CStringW, DWORD, WORD)`.

### `CDataTarget` - animations

`CDataTarget`: a `WORD` version (`0x0F`/`0x10`/`0x11`),
`DWORD n`, `n × SerializeAnimation`:

```
DWORD    blob length
BYTE[]   blob               inner animation, its class is not reconstructed
CStringW name
WORD
DWORD
DWORD    rate
```

The blob is carried as is: its content is the serialization of another class and only its length
is provably known.

## Object classes

Dispatch is by the `DrwType` the parent group writes:

| DrwType | class |
|---:|---|
| 0 | `CDrwGroup` |
| 1 | `CDrwPolyline` |
| 2 | `CDrwText` |
| 3 | `CDrwMimic` |
| 4 | `CDrwOLE` |
| 5 | `CDrwDeleted` (no body, only the base block) |
| 6 | `CDrwLocalBitmap` |
| 7 | — no class (`DrwHLink`), parsing rejects it |
| 8 | `CDrwRemoteBitmap` |
| 9 | `CDrwGraph` |
| 10 | `CDrwList` |
| 11 | `CDrwButton` |
| 12 | `CDrwAlarmList` |
| 13 | `CDrwPieChart` |
| 14 | `CDrwPipe` |
| 15 | `CDrwXYPlot` |
| 16 | `CDrwDynagraph` |
| 17 | `CDrwXYZPlot` |
| 18 | `CDrwMap` |

### `CDrwPolyline`, `CDrwPenInfo`, `CDrwBrushInfo`

`CDrwPolyline`:

```
BYTE   version        17 / 18 / 19
CDrwPenInfo           this+0x1c8
CDrwBrushInfo         this+0x250
[19]   BYTE  +0x2d8
QWORD  +0x2e0
BYTE   +0x300         mode
[mode ≠ 0] QWORD +0x2e8, QWORD +0x2f0, QWORD +0x2f8
BYTE   +0x188
[17/18] DWORD n, n × CDrwSegment
[19]    DWORD groups, groups × (DWORD n, n × CDrwSegment)
CDataTarget
CDrwObject
```

`CDrwPenInfo`:

```
BYTE  version       3 (4 when archiveVersion[2] > 0x40)
BYTE  +0x28
BYTE  +0x19
BYTE  (char)+0x1c << 4 | (byte)+0x20     style / kind
DWORD +0x2c
[style 4/5/6] DWORD +0x44
FLOAT +0x50
BYTE  +0x58, +0x5c, +0x60, +0x64
[version 4] DWORD +0x68
BYTE  +0x6c
[≠ 0] DWORD +0x74
BYTE  +0x70
[≠ 0] DWORD +0x78
```

The fixed part is 18 bytes plus 4 for each of the four conditions: 18…34.

`CDrwBrushInfo`:

```
BYTE  version       3
BYTE  +0x28
BYTE  +0x19
BYTE  (char)+0x1c << 4 | (byte)+0x20
DWORD +0x2c
DWORD +0x4c
[style 4/5/6] DWORD +0x44, DWORD +0x64
BYTE  +0x6c
[+0x28 ∈ 4/5/6] DWORD +0x70, +0x74, +0x78
```

13 bytes, 13/21/25/33.

### `CDrwText`, `CDrwFontInfo`

`CDrwText`:

```
WORD   version        0x0E / 0x0F
CDrwPoint +0x188
CDrwPoint +0x190
CDrwBrushInfo +0x218
CDrwBrushInfo +0x2A0
CStringW +0x1C0       text
VARIANT  +0x198       COleVariant
DWORD  +0x1BC         variant source
[0x0F] CDrwPenInfo +0x328
CDataTarget
CDrwObject
CDrwFontInfo +0x1C8   ← the font block comes AFTER the base block
```

`CDrwFontInfo`:

```
BYTE     5
CStringW +0x28        family name ("Arial")
FLOAT    +0x30        size
DWORD    +0x38
BYTE     (char)+0x40 << 4 | (byte)+0x3C
BYTE     +0x44
```

### `CDrwLocalBitmap`, `CDrwRemoteBitmap`

`CDrwLocalBitmap`: `WORD 4`, `CDrwPoint +0x1b0`, `CDrwPoint +0x1b8`,
`DWORD +0x1c0`, `[version < 4] 8 bytes` (the loader discards them), `DWORD` blob length + blob
(a length of 0 means no data), `CDataTarget`, `CDrwObject`.

`CDrwRemoteBitmap`: `WORD 1`, `CDrwPoint +0x1b0`, `CDrwPoint +0x1b8`,
`DWORD +0x1c0`, `CStringW +0x1d8` (URL), `DWORD +0x1f0`, `CDataTarget`, `CDrwObject`.

### `CDrwMimic` - an embedded mimic

`CDrwMimic`: `WORD 7`, `Moniker`, `CDrwPoint`, `CDrwPoint`, `BYTE`,
`DWORD`, `CDataTarget`, `CDrwObject`. The moniker is the path of the embedded mimic
(`SCX:////CMimic/.~Config.Pages.Header`).

### `CDrwPipe`, `CDrwPipeBrush`

`CDrwPipe`: `BYTE 1`, `F64` (width), `CDrwPipeBrush`, `DWORD n`,
`n × CDrwSegment`, `CDataTarget`, `CDrwObject`.

`CDrwPipeBrush`: `BYTE 1`, `BYTE +0x19`, `BYTE (+0x1c << 4 | +0x20)`, `DWORD +0x28`,
`DWORD +0x48`, `[style 4/5/6] DWORD +0x40, DWORD +0x60` - 11 or 19 bytes.

### Embedded panels

These classes share one detail: sub-objects written through a **virtual** `Serialize` are
identified by the first byte of the block - `5` font, `3` brush, `4` pen (the "polymorphic GDI
attribute").

```
CDrwOLE: WORD 2, Point 198, Point 1a0, Font 190, Targets, Base
CDrwGraph: WORD 6..9, Moniker, DWORD 1a8, Font 198, attr 1e8, attr 270,
                              [≥8] Font 2a0, [≥7] BYTE 2f0..2f3, [≥9] BYTE 2f4,
                              Point 2f8, Point 300, Targets, Base
CDrwList: WORD 3|4, CStringW 190, CStringW 198, Point 1a0, Point 1a8,
                              Font 1b0, DWORD 250, 254, Font 200, DWORD 258..270 (7),
                              [>3] BYTE 274, Targets, Base
CDrwButton: WORD 1|2, Point 188, Point 190, Font 198, attr 1e8, attr 270,
                              BYTE style, CStringW 300, [≥2] DWORD 308, Targets, Base
CDrwAlarmList: WORD 1|3|4|5, CStringW 190, [>1] CStringW 198,
                              [>2] DWORD n + n×(DWORD +8, CStringW +0, DWORD +0xc),
                              Point 1b8, Point 1c0, Font 1c8, DWORD 268, 26c, Font 218,
                              DWORD 270..288 (7), [>3] BYTE 28c, [>4] DWORD 290, Targets, Base
CDrwPieChart: WORD 1|2, Point 188, Point 190, Font 198, BYTE 1e8, BYTE 1ec,
                              [>1] DWORD 1f0, BYTE slices + slices×CDrwPieChartSlice
                              (WORD 1, QWORD 10, DWORD 18, CStringW), Targets, Base
CDrwXYPlot: WORD 1, Moniker, DWORD 1a8, Font 198, attr 1e8, attr 270,
                              Point 2a0, Point 2a8, Targets, Base
CDrwDynagraph: WORD 2, Moniker, DWORD 1a8, Font 198, attr 1e8, attr 270,
                              Font 2a0, BYTE 2f0, Point 2f8, Point 300, Targets, Base
CDrwXYZPlot: WORD 1, Moniker, DWORD 1a8, Font 1b0, Point 200, Point 208,
                              Targets, Base
CDrwMap: WORD 1, CStringW 298, CStringW 2a0, DWORD 2a8,
                              then the CDrwList body (with its Targets and Base)
CDrwDeleted    (type 5):      Base only
```

`Point` = `CDrwPoint`, `Font` = `CDrwFontInfo`, `attr` = the polymorphic GDI attribute,
`Targets` = `CDataTarget`, `Base` = `CDrwObject`. The offsets (`198`, `1e8`, …) are the names the
blocks have in the product's own object layout; they are kept in the model's field names so that a
field of a file can be matched to the same field of the object.

## Script `CScriptConfiguration`

`CScriptConfiguration`:

```
WORD     version      1..3 (the writer always emits 3)
GUID     engine       CLSID of the engine
CStringW text         script text
[version > 1] DWORD tagCount, tagCount × SerializeTag
[version > 2] DWORD itemCount, itemCount × (DWORD, DWORD, DWORD, BYTE)
```

`SerializeTag`: `DWORD 0xDEADBEEF`, `DWORD` byte length, `DWORD 0`, UTF-16 bytes,
`DWORD 0xCABBA6E5`. The corpus has 47 documents with a script and 72 tags; the item list
(`+0x68`) is always empty.

`CScript` is a standalone script stream and is not part of a mimic
document.

## JSON (`GeoSCADA.Mimic`)

```json
{
  "format": "GeoSCADA.Mimic",
  "schemaVersion": 1,
  "document": {
    "Version": 59,
    "Ids": ["b69392a5-…", "…"],
    "Flags": 14737632,
    "Flags2": 1,
    "Parameters": { "Version": 6, "Items": [ { "Id": 1, "Name": "Page.Title", "Value": { … } } ] },
    "Image": {
      "Version": 10,
      "Layers": [
        {
          "$type": "DrawGroup", "Type": "DrwGroup", "Name": "Background",
          "Header": { "Attributes": [ { "Key": 2147549469,
                      "Value": { "$type": "BrushInfo", "B28": 1, "D2C": 4286545791, … } } ],
                      "Name": "", "Palette": [ … ] },
          "Children": [ { "$type": "DrawPolyline", "Name": "P_1", "Pen": { … }, "Groups": [ … ] } ]
        }
      ],
      "ViewCount": 0, "E8": 0, "EC": 0, "D8": 0, "E0": 0, "FC": 0, "F0": 0, "F4": 0, "F8": 0
    },
    "Script": null,
    "TailByte": 0
  }
}
```

Rules: `byte[]` is base64, enumerations are written by name, `Guid` as a string, numbers keep
their precision (`ulong` never becomes a `double`); fields absent from the stream (`D44` of a
brush, `C8` of a menu action, `B35` of an axis) are written as `null`. Abstract base classes
(`DrawObject`, `GdiAttribute`, `PickItem`) carry a `"$type"` discriminator. The
JSON → model → bytes cycle is checked by `verify` and matches the source body.

## The ViewXApp object model

`ViewXApp` mirrors the `Serck.ViewXApplication` COM model
([ViewXApp/README.md](../ViewXApp/README.md)):

| ScxStorage model | ViewXApp interfaces |
|---|---|
| `MimicDocument` | `IMimicDoc`, `IFileDoc`, `IServerDoc`, `IViewXDoc` |
| `DrawGroup` (layer) | `IDrwLayers` → `IDrwGroup` |
| `DrawGroup` (group) | `IDrwGroup`, `IDrwObject` |
| `DrawPolyline` | `IDrwPolyline`, `IDrwObject` |
| `DrawText` | `IDrwText`, `IDrwObject` |
| `DrawLocalBitmap` / `DrawRemoteBitmap` | `IDrwImage` / `IDrwRemoteImage` |
| `DrawEmbeddedMimic` | `IDrwEmbeddedMimic` |
| `DrawPipe` | `IDrwPipe` |
| `PenInfo` / `BrushInfo` / `FontInfo` / `PipeBrushInfo` | `IDrwPen` / `IDrwBrush` / `IDrwFont` / `IDrwPipeBrush` |
| `DrawObject.Path` | `IDrwPath`, `IDrwPoint` |
| `MimicSegment` (and groups) | `IDrwSegment(s)`, `IDrwFigures`, `IDrwFigure` |
| `AnimationList` | `IDrwAnimations`, `IDrwAnimation` |
| `PickMenu` and its items | `IDrwPickMenu`, `IDrwPickAction/SubMenu/Arguments` |
| `ParameterCollection` | `IDrwParameters`, `IDrwParameter` |

`X1/Y1/X2/Y2` are computed from the object's geometry (the stream has no such fields and ViewX
also derives them from the geometry). Members the model does not have (changing geometry, `Add*`,
`Cut/Paste`, style palettes) are declared but throw `ViewXNotSupportedException` with the member
name.

## What remains unverified

* `CDrwImage.view` - the list of named views inside a document. The corpus has `viewCount = 0` in
  all 1190 documents, so the reader fails with an explicit error if a view is ever encountered.
* Older schema versions are not modelled: polyline `< 17`, text `< 0x0E`, group 6…14, document
  `0x35…0x38`, pen 1…2, brush 1…2. The current writer does not produce them; the reader reports
  this explicitly instead of guessing.
* The layer key classes `0x80010140…43`, `0x80010120`, `0x8001014D`, `0x8001015D` carry no class
  name; the mapping was verified by an exact round trip over all 1346 layers rather than block by
  block.
* The ViewX cache descriptor (`CDBObject`) is neither parsed nor generated: it is carried over
  from the source stream. A document built from scratch (from JSON) gets an empty descriptor.
* `.sde` exports: the version 6 and 7 layout 6.88 writes is read and written exactly; the
  area-of-interest block of format version 5 is not decoded and such a file is rejected. The
  template instance table is validated but carried as bytes. The child-count table in
  `SdeContainerClasses` is schema knowledge, not stream content, and an unlisted CGroup-derived
  class is promoted only when the file cannot be parsed otherwise.
* The meaning of fields named by offset (`+0x2e0`, `+0x188`, `F118`) is not recovered: they are
  scalars carried unchanged, and their role is not part of the file format.

## How the samples were obtained

The corpus is 1190 documents of a live Geo SCADA Expert 2025 R2 (6.88.9742.1) database: 1184
files exported by walking `$Root` and calling `IObjectConfiguration.GetDocumentContent` (class
`CMimic`), plus 6 documents contributed separately. Files are named `<full path>.doc`; any of them
can be fetched again:

```
ViewXFileDocTools fetch localhost "Presentation.Product Life Cycle" my-mimic.doc
```

The full corpus is not committed, because mimics take hundreds of megabytes; in this repository the
only large binary samples are the graphs (`samples/graphs`).

`samples/exports` holds three small exports from the same database: `product.sde` (one mimic, 2.8 kB)
and `pipe.sde` (one mimic, 1 kB) as ViewX wrote them, and `group-of-two.sde` (4.3 kB), assembled from
those two `CMimic` records and one real `CGroup` record so that the multi-object path has a fixture
small enough to commit. The five exports the reader was verified against are the two single-object
ones, `opening.sde` (one mimic, 3.3 MB), a group of 311 objects with 216 documents (20.8 MB) and a
group of 19 objects holding a 6.9 MB password blocklist; those three are not committed because of
their size, and any of them can be produced again with *Export objects…* in ViewX.

## Live server check

The "read → write → read back" cycle was run on `Presentation.Product Life Cycle`:

```
ViewXFileDocTools fetch localhost "Presentation.Product Life Cycle" orig.doc  # 2716 bytes, 4 layers, 42 objects
ViewXFileDocTools push  localhost "Presentation.Product Life Cycle" orig.doc
    stored      : class=CMimic version=7 crc=-1550564357  warnings=0
ViewXFileDocTools fetch localhost "Presentation.Product Life Cycle" back.doc
    payload     : 15896 -> 15896  identical
    container   : 2716 -> 2716  identical
    json        : 107606 chars, rebuild identical
```

The server accepted the stream, returned it without warnings, and a repeated parse/rebuild
matched byte for byte. An important detail: on `SetDocumentContent` the server **rebuilds the
cache descriptor** - for a mimic its length does not change (494 bytes), but the configuration
version (`0xCA`: 6 → 7) and the CRC (6 bytes out of 494) do, while the document body stays
unchanged. That is why `MimicContentStream` keeps the descriptor as opaque bytes and never
computes it; a document received from the database again is parsed and rebuilt with the descriptor
the server returned.

Changing the content was verified the same way: edit a layer's style table in the model, write it to
the database (`warnings=0`), read it back - the change was in place and the original content was
restored. `ViewXFileDocTools` has no editing commands for mimics; the model is edited from code
(`MimicDocument` → `MimicContentStream.ToArray()` → `push`).
