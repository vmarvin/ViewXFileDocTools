# Документы графиков CGraphDoc (CGraph)

[Русский](GRAPH.ru.md) | [English](GRAPH.md)

`CGraph` — объект БД Geo SCADA Expert (ClearSCADA) с диаграммой/трендом. Его содержимое
(`IObjectConfiguration::GetDocumentContent`) — это поток `CArchive` документа `CGraphDoc`,
который ViewX сохраняет как есть. Этот документ и есть предмет `ScxStorage/Graph`: он разбирается
в объектную модель и собирается обратно **байт в байт**.

Критерий корректности тот же, что у мимиков: последовательный разбор без поиска якорей и
побайтовое совпадение после `parse → serialize`.

## Структура библиотеки

| часть | файлы |
|---|---|
| типизированная модель | `ScxStorage/Graph/GraphModel.cs` (свойства вместо полей — ради JSON) |
| reader и writer | `ScxStorage/Graph/GraphReader.cs`, `GraphWriter.cs` |
| примитивы потока | `ScxStorage/Mimic/Wire` — `ArchiveReader`/`ArchiveWriter`, включая примитив `Tag` |
| контейнер | `ScxStorage/Storage/GraphContentStream.cs`, `GraphFile.cs` |
| определение вида | `ScxStorage/Storage/ScxDocument.cs` (мимик **или** график) |
| командная строка | `ViewXFileDocTools graph-*`; `info`/`tree`/`json`/`roundtrip`/`verify` понимают оба вида |
| JSON | `ViewXFileDocTools json` — полное представление модели (`"format": "GeoSCADA.Graph"`), цикл JSON→модель→байты проверен |


## Результат

```
ViewXFileDocTools verify samples\graphs
files=9 ok=9 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 graph-fail=0 viewx-fail=0
mimics=0 layers=0 objects=0 viewx-objects=0
graphs=9 y-axes=18 traces=21
```

Все **9** документов `CGraph`, существующие в живой базе, разбираются полностью и
восстанавливаются байт в байт (тело + контейнер + трейлер).

| файл | байт | y-осей | трендов |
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

## Команды

```powershell
dotnet build ViewXFileDocTools.slnx

ViewXFileDocTools verify "samples\graphs"  # 9/9: body + container + JSON
ViewXFileDocTools info    "samples\graphs\CGraph.Presentation.Operate.Full trend.doc"
ViewXFileDocTools tree    <file>             # полное дерево
ViewXFileDocTools json    <file> [out.json]  # lossless представление модели
ViewXFileDocTools roundtrip <file>
ViewXFileDocTools graph-body <file> <out.bin>         # только тело документа
ViewXFileDocTools graph-pack <template> <body> <out>  # тело в контейнер шаблона
ViewXFileDocTools graph-set-title <in> <out> <текст>
ViewXFileDocTools graph-set-axis-label <in> <out> <индекс> <текст>
ViewXFileDocTools graph-set-trace-colour <in> <out> <индекс> <RRGGBB>
ViewXFileDocTools graph-set-font-size <in> <out> <индекс> <pt>
```

`info`, `tree`, `json` и `roundtrip` определяют вид документа сами, поэтому те же команды
работают и для мимиков; `graph-*` адресуют график явно. Формат мимиков описан в
[MIMIC.ru.md](MIMIC.ru.md).

## Контейнер `CFileObject`

Содержимое `CGraph` — ровно тот же контейнер `CFileObject`, что и у мимиков, но **без**
второй обёртки (`CMimic`) и без `ZLIB`: у графиков `method = 5` (без сжатия), тело лежит
сразу после заголовка.

```
WORD     2                         версия контейнера
WORD     n, UTF-16 "CFileObject"   имя объекта
WORD     0
DWORD    size1                     всегда size2 + 14
WORD     method                    5 = без сжатия (у мимиков 5 + "ZLIB" + zlib)
DWORD    size2                     длина тела документа
BYTE[]   тело
BYTE[]   трейлер                   метаданные БД, 496 байт, уникальны для документа
```

Трейлер содержит идентичность/CRC конкретного документа и **не восстанавливается**:
`GraphContentStream` сохраняет его из исходного файла. Для нового документа трейлер нужно
взять у шаблона (`graph-pack <template> <body> <out>`) или задать явно. `size1 = size2 + 14` проверяется
при разборе.

## Примитивы потока

| примитив | байты |
|---|---|
| `U8/U16/U32/U64` | little endian |
| `F64` | IEEE-754, порядок байт не меняется |
| `CStringW` | `FF FE FF` + длина (`BYTE`; при `0xFF` — `WORD`) + UTF-16 |
| `Tag` | `DWORD 0xDEADBEEF` + `DWORD длина в байтах` + `DWORD 0` + UTF-16 + `DWORD 0xCABBA6E5` |

`Tag` — это `SerializeTag`. Он применяется для относительных
ссылок: если имя системы тренда равно `"."`, ссылка источника пишется тегом, иначе —
обычным `CStringW`.

Цвета (`backColour`, `gridColour`, цвет оси и тренда) лежат в потоке как `0x00RRGGBB`;
ViewX при загрузке переводит их в `COLORREF` (`0xFFBBGGRR`). В модели хранится значение
как в потоке.

## Документ, версия 0x10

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

Разбор строго последовательный: конец последнего поля обязан совпасть с концом тела,
иначе `GraphFormatException` с позицией.

### `CGraphTitle`

```
WORD   1
CStringW текст заголовка
CDataTarget
```

### `CGraphXAxis`, версия 8

```
WORD   8
DWORD  c4
DWORD  mode            0 = фиксированный интервал, иначе именованный период
если mode == 0:  QWORD startBits; QWORD endBits
иначе:           CStringW period ("Hour"); CStringW periodText ("1 Hour")
BYTE   flag34
BYTE   flag35          только при версии > 7
DWORD  цвет
BYTE   c8
BYTE   c9
BYTE   field24
```

У `CGraphXAxis` нет блока `CDataTarget` — он пишет только эти поля.

### `CGraphYAxis`, версия 0x0E

```
WORD   0x0E
CStringW label
BYTE   flag68
BYTE   hasRef
если hasRef:  CStringW ref
              если ref == "." -> Tag, иначе -> CStringW refText
DWORD  c8
BYTE   e0
если c8 == 0:     QWORD d0; QWORD d8
BYTE   e1
BYTE   x128
если x128 == 0:   DWORD d12c; DWORD d130
CStringW caption
DWORD  f178
DWORD  f17c
CStringW format          ("#.##")
BYTE   flag198
DWORD  цвет
BYTE   flag6c
CDataTarget
```

### `CGraphTrace`, версия 0x16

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
BYTE   flag100         только при версии > 0x12
BYTE   flag104         только при версии > 0x14
BYTE[8] f108           только при версии > 0x15
DWORD  цвет
BYTE   flag110
DWORD  f118
BYTE   flag11C
BYTE   flag120
BYTE   flag124         только при версии > 0x13
BYTE   flag128         только при версии > 0x13
CStringW systemName    "." = относительные ссылки (теги)
DWORD  nSources, n × GraphTraceSource
BYTE   flag299
BYTE   flag298
BYTE   flag29A
DWORD  nBits
BYTE[nBits] флаги      по одному байту на бит, не упаковано
CDataTarget
```

`nBits` — это количество **байтов** массива флагов (writer пишет `bool` на каждый бит
bitset, а reader читает ровно столько байт; проверено на значениях 0, 2, 3, 6).

### `CGraphTraceSource`, версия 3

```
WORD   3
ссылка: Tag, если systemName == ".", иначе CStringW
DWORD  f18
CStringW text
QWORD  f28
QWORD  f30
BYTE[8] f38
BYTE   flag1A4         только при версии > 1
DWORD  f1A8           только при версии > 2
```

### `CDataTarget`

```
WORD   0x11
DWORD  n
n ×    DWORD blobLen; BYTE[blobLen]; CStringW name; WORD; DWORD; DWORD
```

Тот же блок, что у мимиков (`ExactObjects.ReadTargets`), поэтому модель и раскладка
совпадают. `blob` непрозрачен: у заголовка это текст в кавычках (`'Custom Trend Page'`),
а у анимации `Label` тренда — структура со ссылкой (`22 00 EF BE AD DE …`), поэтому
байты сохраняются как есть.

## Что осталось непроверенным

Живая база содержит только документы версии `0x10` с осями `8`, Y-осями `0x0E`, трендами
`0x16` и источниками `3`. Эти комбинации и только они принимаются reader'ом; более старые
раскладки (документ `0x35..0x0F`, ось `< 8`, тренд `< 0x16`) **не моделируются** — reader сообщает
явную ошибку вместо догадок.

Перечисленные ниже ветки в корпусе не встречаются, поэтому подтвердить, что продукт пишет именно
так, нечем; reader и writer принимают их и переносят байты без изменений:

* `XAxis.mode == 0` — фиксированный интервал (два `QWORD`) вместо именованного периода;
* Y-ось с относительной ссылкой (`ref == "."`, `Tag`) и ветки `c8 == 0`, `x128 == 0`;
* абсолютное имя системы у тренда (источники — обычные `CStringW`) и несколько источников;
* анимации `CDataTarget` с пустым и непустым blob.

На живом сервере проверено, что записанный через `SetDocumentContent` документ читается
обратно и разбирается; ветки, которых нет в корпусе, поведением ViewX не подтверждены —
для этого нужен граф с абсолютными ссылками или фиксированным интервалом.

Прочие ограничения:

* принимается только `method = 5` (тело без сжатия); сжатое тело `CFileObject` не
  поддерживается — у всех графиков базы его нет;
* маркеры тега (`0xDEADBEEF` / `0xCABBA6E5`) зафиксированы: слой базы данных пишет ровно эти два
  значения, других вариантов не встречалось;
* трейлер не генерируется: он либо сохраняется из прочитанного файла, либо задаётся
  шаблоном. Сервер при `SetDocumentContent` пересобирает его сам.

Также не восстановлены точные смыслы полей, названных `c4`, `f28`, `d8`, `f118` и т. п.: это
скаляры, которые переносятся без изменений, и для формата файла их смысл не нужен.

## Как получены образцы

Все 9 документов выгружены из живой базы обходом дерева `$Root` и вызовом
`IObjectConfiguration.GetDocumentContent` для каждого объекта, у которого есть документ (тем же
способом, что и корпус мимиков). Файлы называются `<класс>.<полный путь>.doc` и лежат в
`samples/graphs`; любой из них можно получить заново:

```
ViewXFileDocTools fetch localhost "Presentation.Maintain.NTMon.Graph" my-graph.doc
```

## Проверка на живой базе

Цикл «правка → запись в БД → чтение обратно» выполнен на объекте
`Presentation.Maintain.NTMon.Graph`:

```
ViewXFileDocTools fetch          localhost "Presentation.Maintain.NTMon.Graph" orig.doc  # 1321
ViewXFileDocTools graph-set-title orig.doc mod.doc "Roundtrip Probe"
ViewXFileDocTools push           localhost "Presentation.Maintain.NTMon.Graph" mod.doc
    stored      : class=CGraph version=4 crc=1262840070  warnings=0
ViewXFileDocTools fetch          localhost "Presentation.Maintain.NTMon.Graph" back.doc
ViewXFileDocTools graph-info     back.doc -> title 'Roundtrip Probe'
ViewXFileDocTools roundtrip      back.doc -> body/container/json identical (1321, body 789)
ViewXFileDocTools push           localhost "Presentation.Maintain.NTMon.Graph" orig.doc  # восстановление
ViewXFileDocTools fetch          localhost "Presentation.Maintain.NTMon.Graph" final.doc
ViewXFileDocTools graph-info     final.doc -> title 'My PC Processor'
ViewXFileDocTools roundtrip      final.doc -> identical (1321)
```

Сервер принял поток (`warnings=0`), вернул документ с новым заголовком, и повторный
разбор/сборка совпали байт в байт. Важная деталь: при `SetDocumentContent` сервер
**пересобирает трейлер** (здесь 496 → 494 байта, меняются CRC и служебные поля), тело
документа при этом сохраняется без изменений. Поэтому `GraphContentStream` хранит трейлер
как непрозрачные байты и не пытается его вычислить; документ, полученный из БД заново,
разбирается и собирается с тем трейлером, который вернул сервер.

Исходное содержимое объекта восстановлено (заголовок `My PC Processor`).
