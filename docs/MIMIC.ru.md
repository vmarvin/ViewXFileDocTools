# Документы мимиков CMimicDoc (CMimic)

[Русский](MIMIC.ru.md) | [English](MIMIC.md)

`CMimic` — объект БД Geo SCADA Expert (ClearSCADA) с графической схемой. Его содержимое
(`IObjectConfiguration::GetDocumentContent`) — это контейнер `CFileObject`, внутри которого
лежит поток `CArchive` документа `CMimicDoc` (ViewX пишет его через
`CMimicDoc`). Этот документ и есть предмет `ScxStorage/Mimic`: он
разбирается в объектную модель и собирается обратно **байт в байт**.

Критерий корректности тот же, что у графиков: последовательный разбор без поиска якорей и
побайтовое совпадение после `parse → serialize`. Поля читаются в том порядке, в котором их
размещает сам формат, и любое недопонимание проявляется как расхождение байтов, а не как «почти
правильный» разбор.

## Структура библиотеки

`ScxStorage/Mimic` построена вокруг одного критерия: модель должна быть точным отражением байтов,
а не разобранным приближением к ним.

| часть | файлы |
|---|---|
| примитивы потока | `ScxStorage/Mimic/Wire` — `ArchiveReader`/`ArchiveWriter`: `CStringW`, `Moniker`, `Tag`, `Point` |
| типизированная модель | `ScxStorage/Mimic/Model/Document.cs`, `DrawObject.cs`, `DrawObjects.cs` |
| по классу на вид объекта | `Attributes.cs`, `Geometry.cs`, `Pick.cs`, `DrawObjects.cs` |
| контейнер, JSON и файловые формы | `ScxStorage/Storage/MimicContentStream.cs`, `MimicFile.cs`, `ScxDocument.cs`, `SdeExport.cs` |
| командная строка | `ViewXFileDocTools` |
| эта спецификация | `docs/MIMIC.md` |

Модель — это классы с именованными свойствами, а не плоский список полей, и порядок свойств
совпадает с порядком потока, поэтому побайтовый round-trip остался критерием, а JSON стал
читаемым.

## Результат

```
ViewXFileDocTools verify <каталог с *.doc | файл со списком>
files=1190 ok=1190 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 graph-fail=0 viewx-fail=0
mimics=1190 layers=1346 objects=51434 viewx-objects=9927
graphs=0 y-axes=0 traces=0
```

Все **1190** документов живой базы разбираются полностью и восстанавливаются байт в байт.
`ok` означает, что для документа выполнены все четыре проверки:

1. **payload** — `MimicDocument.Parse(payload).ToArray()` совпадает с распакованным телом;
2. **container** — пересобранный поток содержимого (префикс, zlib, дескриптор кэша) совпадает
   с исходным файлом;
3. **json** — `MimicJson.Deserialize(MimicJson.Serialize(doc)).ToArray()` совпадает с payload;
4. **viewx** — документ открывается через `ViewXApplication.Open(...)`, и число объектов,
   полученных через `IMimicDoc.Layers[i].Count` (`9927`), совпадает с моделью.

Эталонные документы поменьше:

| файл | байт (контейнер) | тело | слоёв | объектов (с слоями) |
|---|---:|---:|---:|---:|
| `Symbol Library.Static Symbols.Common.Pipes.Pipe Horizontal` | 1067 | 745 | 1 | 2 |
| `Presentation.Product Life Cycle` | 2716 | 15896 | 4 | 42 |
| `Presentation.Operate.Navigation` | 4098 | 8490 | 3 | 22 |
| `Opening Page` | 3313621 | 3360953 | 3 | 34 |

## Команды

```powershell
dotnet build ViewXFileDocTools.slnx

ViewXFileDocTools verify "<каталог с корпусом>"  # 1190/1190
ViewXFileDocTools info   "<корпус>\Presentation.Product Life Cycle.doc"
ViewXFileDocTools tree   <file>                            # слои и объекты
ViewXFileDocTools json   <file> [out.json]                 # lossless представление модели
ViewXFileDocTools fromjson <in.json> <out>                 # JSON -> поток содержимого
ViewXFileDocTools roundtrip <file>                         # payload + контейнер + JSON
ViewXFileDocTools viewx  <file>                            # обход через объектную модель
ViewXFileDocTools sde    <file>                            # дерево .sde-экспорта и документы
ViewXFileDocTools sde-extract <file> <out>                 # поток содержимого одиночного .sde
ViewXFileDocTools sde-extract-all <file> <dir>             # все документы экспорта
ViewXFileDocTools sde-replace <file> <object> <doc> <out>  # положить документ в экспорт
ViewXFileDocTools sde-check <file>                         # экспорт и каждый документ, круговой обход
ViewXFileDocTools fetch  localhost "<путь>" orig.doc       # чтение из живой БД
ViewXFileDocTools push   localhost "<путь>" mod.doc        # запись в живую БД
```

`info`, `tree`, `json` и `roundtrip` определяют вид документа сами, поэтому те же команды
работают и для графиков (`docs/GRAPH.ru.md`); `viewx`, `sde*`, `fetch`, `push` — для мимиков.

## Контейнер потока содержимого

То, что возвращает `GetDocumentContent` для `CMimic`, — префикс, zlib-поток и дескриптор кэша
ViewX:

```
0x00  WORD   2
0x02  WORD   6, "CMimic", WORD 0              класс содержимого
0x12  DWORD  3
0x16  WORD   1, BYTE 0
0x19  WORD   0xFFFF
0x1B  WORD   11, "CFileObject", WORD 0        имя содержимого
0x35  DWORD  size1 = compressed + 22
0x39  WORD   5
0x3B  DWORD  size2 = compressed + 8
0x3F  "ZLIB"
0x43  DWORD  длина после распаковки
0x47  zlib-поток (compressed байт)
      дескриптор кэша ViewX ("CDBObject" …), переменной длины
```

Префикс побайтово одинаков во всех 1184 файлах живой базы (различаются только размеры),
`size1 = size2 + 14` проверяется при разборе, длина zlib берётся как `size2 − 8`.

Дескриптор кэша (`CDBObject`, пользователь, метки времени, ссылки) **не регенерируется**: он
переносится из исходного файла, поэтому неизменённый документ записывается обратно байт в байт.
Документ, собранный «с нуля» (например из JSON), получает пустой дескриптор; для записи на
сервер берите поток, полученный из `GetDocumentContent`.

### `.sde`: экспорт объектов конфигурации

`.sde` — не контейнер мимика, а файл экспорта: в нём дерево объектов конфигурации и по одной записи
конфигурации на каждый объект. Читатель в `ScxStorage/Storage/SdeExport.cs` применяет эти правила
строго: экспорт предназначен для переноса между базами, поэтому его структура самопроверяемая.

```
0x00  DWORD magic 0x900DBEEF
0x04  WORD  версия формата 3..7 (7 во всех экспортах 6.88)
0x06  WORD старшая версия сборки, WORD младшая, WORD сборка      6.88.9742
      [версия >= 7] CStr имя зоны интересов
      DWORD число корневых записей — всегда 1, ImportVerify иные значения отвергает
      дерево записей, по записи на объект, в прямом порядке:
          CStr класс, CStr имя
          [DWORD число детей, столько записей детей]      — только для классов от CGroup
      [версия > 5] таблица экземпляров шаблонов:
          { CStr относительное имя, DWORD, BSTR } ... до пустого CStr
          нулевое заполнение до секции объектов
      секция объектов, по записи на объект, в том же порядке:
          WORD 2 (тип записи), CStr класс,
          { DWORD длина в байтах, столько байт, WORD связи
            [связи == 0: { CStr имя, CStr класс, одна вложенная запись } ...] } ...
          до пустого имени класса
```

Файл несёт magic, версию и версию сборки экспортирующего сервера, зону интересов, константное число
корней, дерево записей, таблицу экземпляров шаблонов (объекты, у которых записан экземпляр шаблона,
по относительному имени и ссылке) и наконец по одной записи конфигурации на объект, в порядке
дерева. Признак «запись несёт число детей» следует из класса объекта — его несут только классы,
производные от `CGroup`, — и никакой пометки в самой записи для этого нет.

Запись `CMimic` побайтово совпадает с потоком содержимого из раздела выше, поэтому документ внутри
экспорта группы читается и пишется `MimicContentStream` так же, как одиночный экспорт; лишними
оказываются только дерево, таблица шаблонов и записи остальных объектов. `SdeExport` хранит
исходные байты и копирует нетронутые записи дословно, поэтому чтение и сохранение экспорта
воспроизводит файл байт в байт, а запись с заменённым документом сериализуется из этого документа
(её длины берутся из `size1`/`size2` самого потока содержимого).

Двух фактов в потоке нет, их нужно поставлять:

* **число детей** — производен ли класс от `CGroup`, решает схема базы, а не файл; база 6.88
  отвечает: `CGroup`, `CTemplate`, `CTemplateInstance`, `COperatorDocStore`. Читатель несёт эту
  таблицу (`SdeContainerClasses`), а если файл не сходится — принимает класс вне таблицы, когда это
  единственное чтение, при котором дерево сходится с записями объектов; класс попадает в
  `SdeExport.UnlistedContainerClasses`.
* **класс, с которого начинается запись** — класс без собственной конфигурации записывается под
  своим базовым классом: запись `CGraph` начинается с `CFileObject`, запись `COperatorDocStore` — с
  `CGroup`. `SdeObject.RecordClass` хранит класс записи, `SdeObject.ClassName` — класс из дерева.

Проверено на пяти экспортах живой системы 6.88: `product.sde` и `pipe.sde` (по одному мимику),
`opening.sde` (один мимик, 3,3 МБ), группа из 311 объектов с 216 документами (20,8 МБ) и группа из
19 объектов с документом и блэклистом паролей на 6,9 МБ. Каждый экспорт проходит круговой обход байт
в байт, и каждый документ проходит проверки полезной нагрузки, вложенного контейнера, JSON и ViewX.

## Примитивы потока

| примитив | байты |
|---|---|
| `U8/U16/U32/U64` | little endian |
| `F32/F64` | IEEE-754, порядок байт не меняется |
| `CStringW` | `FF FE FF` + длина (`BYTE`; при `0xFF` — `WORD`) + UTF-16 |
| `Moniker` | `DWORD 0x0BADF00D` + `DWORD` длина в байтах + UTF-16 + `DWORD 0xC001D00D`; пустой моникер допустим |
| `Tag` | `DWORD 0xDEADBEEF` + `DWORD` длина в байтах + `DWORD 0` + UTF-16 + `DWORD 0xCABBA6E5` |
| `CDrwPoint` | `BYTE` версия (2; у версии 1 — лишний байт) + `LONG x` + `LONG y` |
| `CDrwPath` | `WORD 1` + `DWORD n` + `n × (LONG x, LONG y)` — **без** байта версии у точки |
| `SerializeGUID` | `DWORD` + `WORD` + `WORD` + 8 байт (совпадает с `Guid.ToByteArray`) |

`Moniker` — путь объекта (`SCX:////CMimic/…`), используется встроенными мимиками и графиками.
`Tag` применяется для тегов скриптов и относительных ссылок.

## Документ, версии 0x35…0x3B

`CMimicDoc`:

```
WORD   version        0x35..0x3B (в живой базе — 0x3B)
5 ×    GUID           идентификаторы документа
DWORD  flags          this+0x388
[> 0x39] BYTE flags2  this+0x38c
CDataGroupParam       параметры
CDrwImage             слои
BYTE   scriptFlag     0 = скрипта нет, 1 = дальше CScriptConfiguration
[если 1] CScriptConfiguration
[> 0x3A] BYTE tail    this+0x6c0
```

Конец последнего поля обязан совпасть с концом потока — это и есть проверка вложенности и
счётчиков: каждый блок читается ровно по объявленному количеству, а остаток после последнего
поля должен быть нулевым.

### Параметры: `CDataGroupParam` / `CDataItemParam`

`CDataGroupParam`:

```
WORD  version     5 или 6 (writer всегда 6)
DWORD count
count × CDataItemParam
```

`CDataItemParam`:

```
DWORD    id
CStringW name          "LinkName", "Page.Title", …
GUID     guid
[version < 6] WORD + CStringW   (legacy-пара, читается и отбрасывается)
VARIANT  value         COleVariant
[version > 5] BYTE hasChildren
              DWORD parentId      0xFFFFFFFF = нет родителя
              [hasChildren ≠ 0] GUID, GUID
```

`VARIANT` в потоке — `WORD vartype` и полезная нагрузка по типу: `EMPTY/NULL` — 0 байт,
`UI1` — 1, `I2/BOOL/UI2` — 2, `I4/R4/ERROR/UI4/INT` — 4, `R8/CY/DATE/I8/UI8` — 8,
`BSTR` — `DWORD` длина в байтах + UTF-16. Нагрузка хранится как есть: это union, и только
его ширина и байты доказуемо переносимы.

### `CDrwImage` — слои

`CDrwImage`:

```
WORD  10                      версия
WORD  layerCount
layerCount × (слой CDrwGroup, BYTE active)   байт пишет сам CDrwImage после слоя
WORD  viewCount
viewCount × CDrwView
DWORD +0xE8
DWORD +0xEC
QWORD +0xD8                   записаны сырыми 8 байтами
QWORD +0xE0
DWORD +0xFC
BYTE  +0xF0
DWORD +0xF4
DWORD +0xF8
```

Слой — это `CDrwGroup`, вызванный **без** тега `DrwType` (у слоя нет родительской
группы), поэтому он всегда несёт расширенный заголовок. Имя слоя, которое показывает ViewX
(`Background`, `Header`, …), — это имя группы из базового блока; строка в расширенном
заголовке (+0x1e0) в корпусе пуста.

### `CDrwGroup` — группа и слой

`CDrwGroup`:

```
BYTE  0x10                     версия схемы группы
[только слой] расширенный заголовок:
    BYTE  nsub
    nsub × (DWORD key, атрибут)
    DWORD  +0x1d8
    CStringW +0x1e0
    QWORD  +0x1e8
    DWORD  +0x1f0
    DWORD  +0x1f4
    BYTE   +0x1f8
    BYTE   +0x1f9
    BYTE  paletteCount
    paletteCount × DWORD  (+0x20c …)
WORD  3                        версия блока содержимого
DWORD count
count × (DWORD DrwType, объект)
CDataTarget
CDrwObject
```

Ключи карты атрибутов слоя и их классы:

| ключ | класс |
|---|---|
| `0x8001011D`, `0x8001011E`, `0x80010140`, `0x80010141`, `0x80010142` | `CDrwBrushInfo` |
| `0x8001011F`, `0x8001015D` | `CDrwPenInfo` |
| `0x80010120`, `0x80010143` | `CDrwFontInfo` |
| `0x8001014D` | `CDrwPipeBrush` |

Два ключа (`0x8001011D`/`1E`, кисть, и `0x8001011F`, перо) называют свой класс в следующем за ними
блоке. Для остальных ключей имени класса в блоке нет, поэтому класс определён по байту версии схемы
самого блока (кисть 3, перо 3/4, шрифт 5, pipe brush 1) и подтверждён точным попаданием в блок
содержимого на всех 1346 слоях.

## Объект

### `CDrwObject` — базовый блок

`CDrwObject`, пишется последним у каждого объекта:

```
BYTE     9
CStringW name
BYTE     visible
CDrwPickMenu
CStringW text2                 подсказка
BYTE     kind
CDrwPath
[path n > 0] QWORD, QWORD, QWORD, BYTE
```

Три `QWORD` и байт после непустого пути — отдельные поля объекта (не часть пути), в модели
хранятся как `ExtentData` (A, B, C, Flag).

### `CDrwPath`, `CDrwPoint`, `CDrwSegment`

`CDrwPath`: `WORD 1`, `DWORD n`, `n × (LONG x, LONG y)` — у точек
пути **нет** байта версии, в отличие от `CDrwPoint`.

`CDrwPoint`: `BYTE` версия (`2`; у версии `1` — один лишний байт),
`LONG x`, `LONG y`.

`CDrwSegment`: `BYTE 3`, `BYTE (style << 4 | count)`,
`count × CDrwPoint`.

### `CDrwPickMenu` — контекстное меню

`CDrwPickMenu`: `WORD 3`, `CDrwPickMenuBase`, `CStringW`, `BYTE`.

`CDrwPickMenuBase`: `WORD 1`, `DWORD n`,
`n × (BYTE isSubMenu, пункт)`; `isSubMenu = 0` — `CDrwPickAction`, иначе `CDrwPickSubMenu`.

`CDrwPickAction`:

```
WORD   version      7..10
DWORD  kind         +0x20 (см. DrwPickType)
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

`CDrwPickSubMenu`: `WORD 1`, `CStringW` (заголовок), `CDrwPickMenuBase`. Своего имени класса блок
не несёт; это единственный вариант меню, чьё содержимое начинается с `WORD 1`, заголовка и базового
меню, — по этому признаку читатель его и отличает.

`CDrwPickActionArgs`: `WORD 1`, `CPropertyData`, `CDataTarget`.
`CPropertyData`: `WORD 2`, `DWORD n`, `n × (CStringW, DWORD, WORD)`.

### `CDataTarget` — анимации

`CDataTarget`: `WORD` версия (`0x0F`/`0x10`/`0x11`),
`DWORD n`, `n × SerializeAnimation`:

```
DWORD    длина блоба
BYTE[]   блоб               внутренняя анимация, класс не реконструирован
CStringW имя
WORD
DWORD
DWORD    rate
```

Блоб переносится как есть: его содержимое — сериализация другого класса, и только длина
доказуемо известна.

## Классы объектов

Диспетчеризация — по `DrwType`, который пишет родительская группа:

| DrwType | класс |
|---:|---|
| 0 | `CDrwGroup` |
| 1 | `CDrwPolyline` |
| 2 | `CDrwText` |
| 3 | `CDrwMimic` |
| 4 | `CDrwOLE` |
| 5 | `CDrwDeleted` (тела нет, только базовый блок) |
| 6 | `CDrwLocalBitmap` |
| 7 | — класса нет (`DrwHLink`), разбор отвергает |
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
BYTE  version       3 (4 при archiveVersion[2] > 0x40)
BYTE  +0x28
BYTE  +0x19
BYTE  (char)+0x1c << 4 | (byte)+0x20     стиль / вид
DWORD +0x2c
[стиль 4/5/6] DWORD +0x44
FLOAT +0x50
BYTE  +0x58, +0x5c, +0x60, +0x64
[version 4] DWORD +0x68
BYTE  +0x6c
[≠ 0] DWORD +0x74
BYTE  +0x70
[≠ 0] DWORD +0x78
```

Фиксированная часть 18 байт, плюс 4 за каждое из четырёх условий: 18…34.

`CDrwBrushInfo`:

```
BYTE  version       3
BYTE  +0x28
BYTE  +0x19
BYTE  (char)+0x1c << 4 | (byte)+0x20
DWORD +0x2c
DWORD +0x4c
[стиль 4/5/6] DWORD +0x44, DWORD +0x64
BYTE  +0x6c
[+0x28 ∈ 4/5/6] DWORD +0x70, +0x74, +0x78
```

13 байт, 13/21/25/33.

### `CDrwText`, `CDrwFontInfo`

`CDrwText`:

```
WORD   version        0x0E / 0x0F
CDrwPoint +0x188
CDrwPoint +0x190
CDrwBrushInfo +0x218
CDrwBrushInfo +0x2A0
CStringW +0x1C0       текст
VARIANT  +0x198       COleVariant
DWORD  +0x1BC         источник варианта
[0x0F] CDrwPenInfo +0x328
CDataTarget
CDrwObject
CDrwFontInfo +0x1C8   ← блок шрифта идёт ПОСЛЕ базового блока
```

`CDrwFontInfo`:

```
BYTE     5
CStringW +0x28        имя семейства ("Arial")
FLOAT    +0x30        размер
DWORD    +0x38
BYTE     (char)+0x40 << 4 | (byte)+0x3C
BYTE     +0x44
```

### `CDrwLocalBitmap`, `CDrwRemoteBitmap`

`CDrwLocalBitmap`: `WORD 4`, `CDrwPoint +0x1b0`, `CDrwPoint +0x1b8`,
`DWORD +0x1c0`, `[version < 4] 8 байт` (loader их отбрасывает), `DWORD` длина блоба + блоб
(длина 0 — данных нет), `CDataTarget`, `CDrwObject`.

`CDrwRemoteBitmap`: `WORD 1`, `CDrwPoint +0x1b0`, `CDrwPoint +0x1b8`,
`DWORD +0x1c0`, `CStringW +0x1d8` (URL), `DWORD +0x1f0`, `CDataTarget`, `CDrwObject`.

### `CDrwMimic` — встроенный мимик

`CDrwMimic`: `WORD 7`, `Moniker`, `CDrwPoint`, `CDrwPoint`, `BYTE`,
`DWORD`, `CDataTarget`, `CDrwObject`. Моникер — путь встроенного мимика
(`SCX:////CMimic/.~Config.Pages.Header`).

### `CDrwPipe`, `CDrwPipeBrush`

`CDrwPipe`: `BYTE 1`, `F64` (ширина), `CDrwPipeBrush`, `DWORD n`,
`n × CDrwSegment`, `CDataTarget`, `CDrwObject`.

`CDrwPipeBrush`:
`BYTE 1`, `BYTE +0x19`, `BYTE (+0x1c << 4 | +0x20)`, `DWORD +0x28`, `DWORD +0x48`,
`[стиль 4/5/6] DWORD +0x40, DWORD +0x60` — 11 или 19 байт.

### Встроенные панели

У этих классов есть общая деталь: под-объекты, которые пишутся через **виртуальный**
`Serialize`, определяются по первому байту блока — `5` шрифт, `3` кисть, `4` перо
(«полиморфный атрибут GDI»).

```
CDrwOLE: WORD 2, Point 198, Point 1a0, Font 190, Targets, Base
CDrwGraph: WORD 6..9, Moniker, DWORD 1a8, Font 198, attr 1e8, attr 270,
                              [≥8] Font 2a0, [≥7] BYTE 2f0..2f3, [≥9] BYTE 2f4,
                              Point 2f8, Point 300, Targets, Base
CDrwList: WORD 3|4, CStringW 190, CStringW 198, Point 1a0, Point 1a8,
                              Font 1b0, DWORD 250, 254, Font 200, DWORD 258..270 (7),
                              [>3] BYTE 274, Targets, Base
CDrwButton: WORD 1|2, Point 188, Point 190, Font 198, attr 1e8, attr 270,
                              BYTE стиль, CStringW 300, [≥2] DWORD 308, Targets, Base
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
                              затем тело CDrwList (с его Targets и Base)
CDrwDeleted    (тип 5):       только Base
```

`Point` = `CDrwPoint`, `Font` = `CDrwFontInfo`, `attr` = полиморфный атрибут GDI,
`Targets` = `CDataTarget`, `Base` = `CDrwObject`. Смещения (`198`, `1e8`, …) — это имена, под
которыми эти блоки значатся в собственной раскладке объекта у продукта; они сохранены в именах
полей модели, чтобы поле файла можно было сопоставить с тем же полем объекта.

## Скрипт `CScriptConfiguration`

`CScriptConfiguration`:

```
WORD     version      1..3 (writer всегда 3)
GUID     engine       CLSID движка
CStringW text         текст скрипта
[version > 1] DWORD tagCount, tagCount × SerializeTag
[version > 2] DWORD itemCount, itemCount × (DWORD, DWORD, DWORD, BYTE)
```

`SerializeTag`: `DWORD 0xDEADBEEF`, `DWORD` длина в байтах, `DWORD 0`,
UTF-16-байты, `DWORD 0xCABBA6E5`. В корпусе 47 документов со скриптом, 72 тега; список
элементов (`+0x68`) всегда пуст.

`CScript` — отдельный поток скрипта, в документ мимика не входит.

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

Правила: `byte[]` — base64, перечисления — именами, `Guid` — строкой, числа сохраняют точность
(`ulong` не превращается в `double`); отсутствующие в потоке поля (`D44` у кисти, `C8` у
действия меню, `B35` у оси) пишутся как `null`. Абстрактные базовые классы (`DrawObject`,
`GdiAttribute`, `PickItem`) несут дискриминатор `"$type"`. Цикл JSON → модель → байты
проверяется в `verify` и совпадает с исходным телом.

## Объектная модель ViewXApp

`ViewXApp` повторяет COM-модель `Serck.ViewXApplication` ([ViewXApp/README.ru.md](../ViewXApp/README.ru.md)):

| модель ScxStorage | интерфейсы ViewXApp |
|---|---|
| `MimicDocument` | `IMimicDoc`, `IFileDoc`, `IServerDoc`, `IViewXDoc` |
| `DrawGroup` (слой) | `IDrwLayers` → `IDrwGroup` |
| `DrawGroup` (группа) | `IDrwGroup`, `IDrwObject` |
| `DrawPolyline` | `IDrwPolyline`, `IDrwObject` |
| `DrawText` | `IDrwText`, `IDrwObject` |
| `DrawLocalBitmap` / `DrawRemoteBitmap` | `IDrwImage` / `IDrwRemoteImage` |
| `DrawEmbeddedMimic` | `IDrwEmbeddedMimic` |
| `DrawPipe` | `IDrwPipe` |
| `PenInfo` / `BrushInfo` / `FontInfo` / `PipeBrushInfo` | `IDrwPen` / `IDrwBrush` / `IDrwFont` / `IDrwPipeBrush` |
| `DrawObject.Path` | `IDrwPath`, `IDrwPoint` |
| `MimicSegment` (и группы) | `IDrwSegment(s)`, `IDrwFigures`, `IDrwFigure` |
| `AnimationList` | `IDrwAnimations`, `IDrwAnimation` |
| `PickMenu` и пункты | `IDrwPickMenu`, `IDrwPickAction/SubMenu/Arguments` |
| `ParameterCollection` | `IDrwParameters`, `IDrwParameter` |

`X1/Y1/X2/Y2` вычисляются из геометрии объекта (в потоке их нет, ViewX тоже выводит их из
геометрии). Члены, которых нет в модели (изменение геометрии, `Add*`, `Cut/Paste`, палитры
стилей), объявлены, но бросают `ViewXNotSupportedException` с именем члена.

## Что осталось непроверенным

* `CDrwImage.view` — список именованных видов внутри документа. В корпусе
  `viewCount = 0` во всех 1190 документах, поэтому reader падает явной ошибкой, если вид
  встретится.
* Старые версии схем не моделируются: полилиния `< 17`, текст `< 0x0E`, группа 6…14,
  документ `0x35…0x38`, перо 1…2, кисть 1…2. Современный writer их не создаёт; reader
  сообщает об этом явной ошибкой вместо догадок.
* Классы ключей слоя `0x80010140…43`, `0x80010120`, `0x8001014D`, `0x8001015D` своего имени не
  несут; сопоставление проверено точным round-trip на всех 1346 слоях, а не поблочно.
* Дескриптор кэша ViewX (`CDBObject`) не разбирается и не генерируется: он переносится из
  исходного потока. Документ «с нуля» (из JSON) получает пустой дескриптор.
* `.sde`-экспорты: раскладка версий 6 и 7, которую пишет 6.88, читается и пишется точно; блок зоны
  интересов версии формата 5 не разбирается, и такой файл отвергается. Таблица экземпляров шаблонов
  проверяется, но переносится байтами. Таблица «есть ли дети» в `SdeContainerClasses` — это знание
  схемы, а не содержимое потока, и класс вне таблицы принимается только тогда, когда файл иначе не
  разбирается.
* Смыслы полей, названных по смещениям (`+0x2e0`, `+0x188`, `F118`), не восстановлены: это
  скаляры, которые переносятся без изменений, и для формата файла их роль не нужна.

## Как получены образцы

Корпус — 1190 документов живой базы Geo SCADA Expert 2025 R2 (6.88.9742.1): 1184 файла,
выгруженных обходом дерева `$Root` и вызовом `IObjectConfiguration.GetDocumentContent`
(класс `CMimic`), плюс 6 документов, переданных отдельно. Файлы называются
`<полный путь>.doc`; любой из них можно получить заново:

```
ViewXFileDocTools fetch localhost "Presentation.Product Life Cycle" my-mimic.doc
```

Полный корпус не закоммичен, потому что мимики занимают сотни мегабайт; в этом репозитории из
больших двоичных образцов лежат только графики (`samples/graphs`).

В `samples/exports` лежат три небольших экспорта из той же базы: `product.sde` (один мимик, 2,8 КБ)
и `pipe.sde` (один мимик, 1 КБ) в том виде, в каком их записал ViewX, и `group-of-two.sde` (4,3 КБ),
собранный из этих двух записей `CMimic` и одной настоящей записи `CGroup`, — чтобы у
многообъектного пути был образец, который можно положить в репозиторий. Пять экспортов, на которых
проверялся читатель, — это два одиночных, `opening.sde` (один мимик, 3,3 МБ), группа из 311 объектов
с 216 документами (20,8 МБ) и группа из 19 объектов с блэклистом паролей на 6,9 МБ; последние три не
закоммичены из-за размера, и любой из них можно получить снова через «Экспорт объектов…» в ViewX.

## Проверка на живом сервере

Цикл «чтение → запись → чтение обратно» выполнен на объекте
`Presentation.Product Life Cycle`:

```
ViewXFileDocTools fetch localhost "Presentation.Product Life Cycle" orig.doc  # 2716 байт, 4 слоя, 42 объекта
ViewXFileDocTools push  localhost "Presentation.Product Life Cycle" orig.doc
    stored      : class=CMimic version=7 crc=-1550564357  warnings=0
ViewXFileDocTools fetch localhost "Presentation.Product Life Cycle" back.doc
    payload     : 15896 -> 15896  identical
    container   : 2716 -> 2716  identical
    json        : 107606 chars, rebuild identical
```

Сервер принял поток, вернул его без предупреждений, и повторный разбор/сборка совпали байт в
байт. Важная деталь: при `SetDocumentContent` сервер **пересобирает дескриптор кэша** — у
мимика его длина не меняется (494 байта), но меняются версия конфигурации (`0xCA`: 6 → 7) и
CRC (6 байт из 494), тело документа при этом сохраняется без изменений. Поэтому
`MimicContentStream` хранит дескриптор как непрозрачные байты и не пытается его вычислить;
документ, полученный из БД заново, разбирается и собирается с тем дескриптором, который вернул
сервер.

Изменение содержимого проверялось тем же путём: правка таблицы стилей слоя в модели, запись в БД
(`warnings=0`), чтение обратно — изменение на месте, исходное содержимое восстановлено. В `ViewXFileDocTools`
редактирующих команд для мимиков нет; модель правится из кода (`MimicDocument` →
`MimicContentStream.ToArray()` → `push`).
