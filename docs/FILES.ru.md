# Остальные файловые объекты Geo SCADA (CDBArchive, таблицы, логика, Python, XY-plot)

[Русский](FILES.ru.md) | [English](FILES.md)

`ScxStorage/Docs` и `ScxStorage/Storage/DocFile.cs` реализуют разбор и обратную сборку
содержимого остальных документов, которые ViewX хранит для объектов БД (кроме мимиков и
графиков — они разобраны в [MIMIC.ru.md](MIMIC.ru.md) и [GRAPH.ru.md](GRAPH.ru.md)).

Критерий тот же: последовательный разбор по объявленным длинам и счётчикам и **побайтовый
round-trip** файла целиком (контейнер + тело + хвост).

## Структура библиотеки

| часть | файлы |
|---|---|
| примитивы потока | `ScxStorage/Mimic/Wire` — `ArchiveReader`/`ArchiveWriter`, включая строковую форму `CStr` |
| файловые объекты | `ScxStorage/Storage/DocFile.cs` (`DocFile` + `CdbArchiveDoc`, `FileObjectDoc`, `PythonDoc`, `DataTableDoc`, `DocJson`) |
| тела документов | `ScxStorage/Docs/DocBodies.cs` (`CLogicST`, `CLogicFBD`, `CSchedule`, `CXYZPlot`) |
| таблицы и гриды | `ScxStorage/Docs/DataGrid.cs`, `ScxStorage/Storage/DocFile.cs` |
| определение вида | `ScxDocument` (`DocumentKind.Other`): вид документа определяется по байтам, поэтому `info`/`tree`/`json`/`roundtrip`/`verify`/`fetch` понимают и эти файлы |
| командная строка | `ViewXFileDocTools` (`doc-text`, `doc-set-text`; остальное — общие команды) |
| спецификация | `docs/FILES.md` |

## Результат

```
ViewXFileDocTools verify samples\other_docs
files=16 ok=16 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 graph-fail=0 doc-fail=0 viewx-fail=0
mimics=0 layers=0 objects=0 viewx-objects=0
graphs=0 y-axes=0 traces=0
docs=16 CDBArchive:CDataGrid=2, CDBArchive:CLogicFBD=2, CDBArchive:CLogicST=2, CDBArchive:CSchedule=1, CDataTable=1, CFileObject=1, Python=7
```

| класс | документов | что разобрано |
|---|---:|---|
| `CPythonProgram`, `CPythonLibrary` | 7 | весь исходный текст |
| `CDataTable` | 1 | версия, base, все поля |
| `CDataGrid` | 2 | имя, заголовок, 38 полей, 50 групп × 38 ячеек |
| `CLogicSTProgram` | 2 | весь ST-текст, включая встроенные теги-ссылки |
| `CLogicFBDDiagram` | 2 | таблица классов FBD; граф — непрозрачные байты |
| `CSchedule` | 1 | версия, режим, 7 групп, 5 элементов, 0 действий |
| `CXYPlot` | 1 | `CDataTarget` (заголовок и подписи осей); остальное — непрозрачные байты |

Все 16 файлов восстанавливаются байт в байт.

## Контейнеры

### CDBArchive (логика, расписание, таблицы данных)

```
WORD   2
CStr   имя класса            (WORD длина + UTF-16; без FF FE FF)
WORD   0
DWORD  длина тела
BYTE[] тело
BYTE[] хвост                 (секции CDBObject / CLogicCore / CLogicDebug)
```

`CStr` — это `CDBArchive`: `WORD` длина, UTF-16, `WORD 0`-терминатор.
Хвост — серверные метаданные объекта и подчинённых объектов; он сохраняется как есть.
Начало хвоста — секция:

```
WORD 0xFFFF, CStr имя, WORD 0, DWORD size1, WORD method, DWORD size2, данные…
```

`size1` отсчитывается от поля `method` до конца секции (проверено по `CLogicDebug` /
`CLogicCore`: `method + size1` совпадает с началом следующей секции). Секции не
пересобираются: они приходят от сервера и обновляются им при сохранении объекта.

### CFileObject (XY-plot)

Тот же контейнер, что у графиков: `WORD 2`, `"CFileObject"`, `WORD 0`,
`size1 = size2 + 14`, `WORD 5`, `size2`, тело, трейлер (496 байт).

### Плоские документы

* Python: `WORD 1`, `DWORD число символов`, UTF-16, `WORD 0`.
* `CDataTable`: сразу блок полей, см. ниже.

## Тела документов

### Python (`CPythonProgram`, `CPythonLibrary`)

```
WORD  1
DWORD число символов
UTF-16 текст
WORD  0
```

Проверено на 7 документах (включая библиотеку): длина текста, терминатор и весь файл
совпадают.

### `CDataTable` — таблицы данных

`CDataTable` хранит базовый id и список полей; на каждое поле пишется запись:

```
WORD  3
DWORD base                     (+0x30c)
DWORD fieldCount
fieldCount × {
    DWORD  id
    CStr   name
    DWORD  type                (SCXFIELDTYPE)
    BYTE   indexed
    DWORD  size                (всегда 4 байта)
    DWORD  flags               (+0x34)
    type == 6 ? DWORD extra : ничего
}
```

Размер всегда пишется 4 байтами; reader принимает только эту
вариант и сообщает ошибку, если значение не помещается.

### `CDataGrid` — гриды данных

`CDataGrid` хранит имя, заголовок, поля и матрицу групп:

```
WORD  2 | 3                    (3 при новой версии архива)
CStr  name
CStr  title
DWORD fieldCount
fieldCount × {
    CStr  name
    DWORD type
    DWORD width
    type == 6 ? DWORD extra
  : type == 5 ? CStr extraText
  : ничего
}
DWORD groupCount
groupCount × {
    [version > 2] DWORD id
    fieldCount × CStr cell
}
[version > 2] DWORD tail
```

Проверено на двух сетках: 38 полей, 50 групп по 38 ячеек, конец тела совпадает с
объявленной длиной (798 384 и 716 484 байта).

### `CLogicST` — структурированный текст

`CLogicST` (версия 3, режим 2) начинается заголовком `WORD 1`, далее:

```
WORD  1
DWORD число символов            (длинная форма строки)
UTF-16 текст                    (2 × число символов байт)
WORD  0
```

В текст встроены относительные ссылки: `SerializeTag` — `DWORD 0xDEADBEEF`,
`DWORD длина в байтах`, `DWORD 0`, UTF-16, `DWORD 0xCABBA6E5`. Reader разбирает текст в
последовательность «текст / тег», writer собирает обратно; `DocTool text` печатает
исходный ST-код, `DocTool set-text` заменяет текст целиком (теги при этом удаляются).

### `CLogicFBD` — функциональные блоки

`CLogicFBD` (версия 6, режим 2) начинается заголовком `WORD 1`, далее:

```
WORD  1
DWORD длина графа в байтах
BYTE[] граф
```

Начало графа — таблица классов:

```
WORD count, count × { WORD id; WORD длина имени; UTF-16 имя; WORD 0 }
```

Она разобрана (`CLogicInternalVariable`, `CLogicInputVariable`, …, `CLogicFBDConversion`).
Остальные байты — переменные, функциональные блоки и связи; они сохраняются как есть
(см. «Ограничения»).

### `CSchedule` — расписания

`CSchedule` (версия 3, режим 2) устроен так:

```
WORD  3
BYTE  flag2b8
DWORD mode                     (2)
BYTE  flag2c0
CDBTempRef: DWORD 1; DWORD refId; WORD len; (len + 1) × 2 байта текста
DWORD field318
DWORD groupCount
groupCount × { DWORD n; n × DWORD }
DWORD actionCount
actionCount × CScheduleAction
```

В корпусе: 7 групп (5 со значением 1020, 2 пустые), действий нет. Действия сохраняются
как непрозрачные байты; режимы/версии, отличные от 3/2, также сохраняются как есть и
помечаются в `Describe` как unparsed.

### `CXYPlot` — XY-графики

Тело начинается с `CDataTarget` (3 анимации: `Title`, `XAxis.Label`, `YAxis.Label`),
затем идут шрифты, цвета, оси и кривые. Разбирается `CDataTarget`; остальное
сохраняется как непрозрачные байты. Заголовок графика доступен как `XYPlotDocBody.Title`.

## Команды

```powershell
dotnet build ViewXFileDocTools.slnx

ViewXFileDocTools verify "samples\other_docs"         # 16/16: контейнер + JSON
ViewXFileDocTools info   <file>                       # контейнер и тело документа
ViewXFileDocTools tree   <file>                       # поля, группы, классы, анимации
ViewXFileDocTools json   <file> [out.json]            # lossless представление модели
ViewXFileDocTools roundtrip <file>                    # контейнер + JSON
ViewXFileDocTools doc-text <file>                     # исходный текст Python или ST
ViewXFileDocTools doc-set-text <in> <out> <txt file>  # заменить текст (с self-check)
```

`info`, `tree`, `json`, `roundtrip` и `verify` определяют вид документа сами, поэтому те же
команды работают и для мимиков, и для графиков.

## Проверка на живой базе

Живая запись (`setcontent`) для этих классов не выполнялась: документы используются
демонстрационной базой, а сервер при записи пересобирает `CDBObject`-хвост (это уже показано на
графиках: 496 → 494 байта). Проверка ограничена полным побайтовым round-trip на всех 16 документах
базы.

## Как получены образцы

Образцы выгружены из живой базы обходом `$Root` и вызовом `GetDocumentContent` для каждого
объекта (тем же способом, что и корпус мимиков); файлы называются `<класс>.<путь>.doc`.
16 документов не-мимиков лежат в `samples/other_docs`. Два уникальных `CMimic`-документа из
того же дампа в набор не входят — они обрабатываются как мимики.

Любой документ можно получить заново:

```
ViewXFileDocTools fetch localhost "Symbol Library.Example Symbols.Clock Analogue.CalcTime" calc.doc
```

## Ограничения

* `CLogicFBD`: таблица классов разобрана, граф (переменные, блоки, связи) — нет;
  байты графа сохраняются, поэтому файл восстанавливается точно, но структура графа
  недоступна для редактирования.
* `CXYPlot`: разобран только `CDataTarget`; оси/кривые — непрозрачные байты.
* `CSchedule`: полноценно разобраны версия 3 и режим 2 (единственный в корпусе); прочие
  варианты сохраняются как есть.
* `CDataTable`: размер читается как 4-байтовое значение (так его пишет
  `CDBArchive` для всех значений корпуса).
* `CDataGrid`: версии 2 и 3; типы полей 5 и 6 с дополнительным значением; остальные типы
  не имеют дополнительных полей.
* `CMimic` обрабатывается `MimicFile`; `DocFile.FromBytes` явно отказывается от него,
  чтобы не смешивать модели.
* Графики (`CGraphDoc`) обрабатывает `GraphFile`; контейнер `CFileObject` у графика и у
  XY-plot одинаков, поэтому вид различается по первому слову тела (у графика — `0x10`).
* Хвост `CDBObject` (и `CLogicCore`/`CLogicDebug`) не разбирается и не генерируется: он
  переносится из исходного файла, как и дескриптор кэша у мимиков и графиков.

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

Правила те же, что у мимиков и графиков: `byte[]` — base64, абстрактные базовые классы
(`DocFile`, `IDocBody`, `LogicTextRun`) несут `$type`, числа сохраняют точность. Цикл
JSON → модель → байты проверяется в `verify` (`doc-fail`) и совпадает с исходным файлом.

## Что проверено, а что нет

Каждое утверждение в этом файле проверено на 16 документах корпуса: файл разбирается, собирается и
сравнивается байт в байт, а не подходящая раскладка проявляется как расхождение, а не как
правдоподобный разбор. В ограничениях выше перечислено то, что сознательно оставлено непрозрачными
байтами, поэтому «переносится как есть» всегда означает «байты возвращаются без изменений», а не
«смысл угадан».
