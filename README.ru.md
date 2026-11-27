# ViewX FileDoc Tools — файловые объекты Geo SCADA Expert на C#

[Русский](README.ru.md) | [English](README.md)

Управляемая (net48) реализация документов, которые Geo SCADA Expert / ClearSCADA хранит для
объектов базы, — мимиков, графиков и остальных файловых объектов (логика, расписания, таблицы
данных и сетки, Python-программы, XY-графики), — без COM-сервера автоматизации:

| проект | что делает |
|---|---|
| **ScxStorage** | форматы `CMimic`, `CGraphDoc` и остальных файловых объектов: точная десериализация/сериализация, JSON, `.sde`-файлы, поток содержимого из `ClearScada.Client.dll` |
| **ViewXApp** | управляемая копия объектной модели `Serck.ViewXApplication` (`Serck`-пространство имён, интерфейсы, `DispId`, перечисления) поверх ScxStorage |
| **ViewXFileDocTools** | консольная утилита: просмотр, проверка, конвертация, обмен с живой системой |
| **tools/ViewXGen** | генератор `ViewXApp/Generated/*.g.cs` из библиотеки типов ViewX |

Каждая раскладка в этих документах проверяется на документах, которые создал сам продукт:
**1190 мимиков, 9 графиков и 16 остальных документов разбираются точно и восстанавливаются байт в
байт** — включая контейнер, полезную нагрузку, JSON и обход через объектную модель.

## Документация

* [docs/MIMIC.ru.md](docs/MIMIC.ru.md) — формат `CMimicDoc`: контейнер потока содержимого, примитивы,
  документ, параметры, слои, базовый блок объекта, все классы объектов, JSON и объектная модель
  ViewXApp.
* [docs/GRAPH.ru.md](docs/GRAPH.ru.md) — формат `CGraphDoc`: контейнер `CFileObject`, оси, тренды,
  источники.
* [docs/FILES.ru.md](docs/FILES.ru.md) — остальные файловые объекты: `CDBArchive`, `CFileObject`,
  плоские документы; тела логики ST/FBD, расписания, таблиц и сеток, Python и XY-plot.
* [ViewXApp/README.ru.md](ViewXApp/README.ru.md) — что реализовано в объектной модели и как переносить
  код с COM-интеропа.

Основные файлы документации — английские: [README.md](README.md), [docs/MIMIC.md](docs/MIMIC.md),
[docs/GRAPH.md](docs/GRAPH.md), [docs/FILES.md](docs/FILES.md), [ViewXApp/README.md](ViewXApp/README.md);
русские версии — с суффиксом `.ru.md`. Переключатель языка — в первой строке каждого файла.

## Сборка

```
dotnet build ViewXFileDocTools.slnx
```

Проекты — SDK-style под `net48`. Ссылок на `ClearScada.Client` нет ни в одном проекте: клиент Geo
SCADA подключается **динамически** во время выполнения, поэтому решение собирается и на машине, где
он не установлен. Как именно он ищется и загружается — в разделе
[«Динамическое подключение клиента Geo SCADA»](#динамическое-подключение-клиента-geo-scada).

## Проверка на живой базе

```
ViewXFileDocTools verify <каталог с *.doc | файл со списком>
```

```
files=1190 ok=1190 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 viewx-fail=0
viewx objects=9927
layers=1346 objects=51434
```

Для каждого документа проверяются четыре независимых утверждения:

1. **payload** — `MimicDocument.Parse(payload).ToArray()` совпадает с распакованным телом;
2. **container** — пересобранный поток содержимого (префикс, zlib, дескриптор кэша) совпадает с
   исходным файлом байт в байт;
3. **json** — `MimicJson.Deserialize(MimicJson.Serialize(doc)).ToArray()` совпадает с payload;
4. **viewx** — документ открывается через `ViewXApplication.Open(...)`, и число объектов,
   полученных через `IMimicDoc.Layers[i].Count`, совпадает с моделью (`9927` верхнеуровневых
   объектов, `1346` слоёв).

Графики (`CGraphDoc`) проверяются той же командой:

```
ViewXFileDocTools verify samples\graphs
files=9 ok=9 parse-fail=0 payload-fail=0 container-fail=0 json-fail=0 graph-fail=0 viewx-fail=0
mimics=0 layers=0 objects=0 viewx-objects=0
graphs=9 y-axes=18 traces=21
```

Для них проверяются тело `CGraphDoc`, контейнер `CFileObject` и цикл JSON→модель→байты; все три
совпадают байт в байт (18 Y-осей и 21 тренд — как в исходном корпусе сеанса CGraph).

Остальные файловые объекты — той же командой:

```
ViewXFileDocTools verify samples\other_docs
files=16 ok=16 ... doc-fail=0 ...
docs=16 CDBArchive:CDataGrid=2, CDBArchive:CLogicFBD=2, CDBArchive:CLogicST=2, CDBArchive:CSchedule=1, CDataTable=1, CFileObject=1, Python=7
```

Для них проверяются контейнер (или плоский файл) и цикл JSON→модель→байты. `verify` сам
определяет вид документа, поэтому один прогон по каталогу может охватывать все три вида.

Экспорты проверяются по объектам:

```
ViewXFileDocTools verify samples\exports
files=3 ok=3 ... sde-fail=0 ...
exports=3 export-objects=5 export-documents=4
```

```
ViewXFileDocTools sde-check exports\group-of-two.sde
ok   : ... - 3 object(s), 2 document(s), 5 layer(s), 45 object(s) in documents, 40 through ViewX
```

Для экспорта сначала разбирается и записывается обратно весь файл — байт в байт, затем каждый его
документ проходит четыре проверки выше, и наконец один документ возвращается через `SetDocument`,
чтобы доказать, что обрамление записей воспроизводит файл.

`verify samples` охватывает всё, что лежит в репозитории: `files=28 ok=28`, 9 графиков, 16 файловых
объектов и 3 экспорта.

## Форматы

### Поток содержимого (то, что отдаёт `GetDocumentContent`)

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
0x43  DWORD  длина после распаковки
0x47  zlib-поток
      дескриптор кэша ViewX ("CDBObject" …), сохраняется как есть
```

Префикс побайтово одинаков во всех 1184 документах живой базы (различаются только два размера).
Дескриптор кэша не регенерируется: он содержит учётные данные ViewX (пользователь, метки времени,
ссылки), поэтому переносится без изменений — благодаря этому неизменённый документ записывается
обратно байт в байт, а изменённый пересжимается заново.

### `.sde` (экспорт объектов конфигурации)

```
0x00  DWORD 0x900DBEEF
0x04  WORD  версия формата 3..7 (7 во всех экспортах 6.88)
0x06  WORD старшая версия сборки, WORD младшая, WORD сборка   6.88.9742
      CStr имя зоны интересов                          (версия формата 7 и новее)
      DWORD число корневых записей — всегда 1
      дерево записей:  CStr класс, CStr имя, [DWORD число детей, записи детей ...]
      таблица экземпляров шаблонов: { CStr относительное имя, DWORD, BSTR } ... пустой CStr
      объекты:      по записи на объект, в порядке дерева:
                    WORD 2, CStr класс,
                    { DWORD длина в байтах, столько байт, WORD связи
                      [связи == 0: { CStr имя, CStr класс, одна вложенная запись } ...] } ...
                    до пустого имени класса
```

Запись конфигурации `CMimic` — это **ровно** поток содержимого, который возвращает
`GetDocumentContent`, поэтому документ внутри экспорта группы читается и пишется тем же кодом, что
и одиночный экспорт, а лишними оказываются только дерево и записи объектов вокруг него. `SdeExport`
отдаёт дерево, сегменты записей каждого объекта и документы; при сохранении нетронутые записи
копируются из исходного файла, поэтому экспорт, который только читали, пишется байт в байт.

Число детей пишется только для классов, производных от `CGroup`, — это следует из схемы базы, а не
из файла, — поэтому таблица таких классов вынесена в `SdeContainerClasses`, а класс вне таблицы
принимается как контейнер, если это единственное чтение, при котором дерево и записи сходятся.
Запись класса без собственной конфигурации начинается с его базового класса (`CGraph` записывается
как `CFileObject`), поэтому `SdeObject.RecordClass` и `SdeObject.ClassName` хранятся раздельно.

Проверено на пяти экспортах живой системы 6.88 — мимик, ещё два мимика, группа из 311 объектов с
216 документами и группа пользователей, — каждый проходит круговой обход байт в байт.

### График (`CFileObject`, `method = 5`)

Содержимое `CGraph` — тот же контейнер `CFileObject`, но без второй обёртки `CMimic` и без
`ZLIB`: тело лежит сразу после заголовка.

```
WORD   2
WORD   n, UTF-16 "CFileObject"
WORD   0
DWORD  size1        всегда size2 + 14
WORD   method       5 = без сжатия
DWORD  size2        длина тела
BYTE[] тело         CGraphDoc (см. docs/GRAPH.ru.md)
BYTE[] трейлер      метаданные БД, уникальны для документа
```

Трейлер не генерируется: он переносится из прочитанного файла, а для нового документа берётся у
шаблона (`ViewXFileDocTools graph-pack <template> <body> <out>`). Тело — `CGraphDoc` версии `0x10`
(4 шрифта, цвета, заголовок, X-ось, Y-оси, тренды, источники, колонки); его полевая
спецификация — [docs/GRAPH.ru.md](docs/GRAPH.ru.md).

### Остальные файловые объекты

Три формы (подробно — [docs/FILES.ru.md](docs/FILES.ru.md)):

```
CDBArchive   WORD 2, CString класс, WORD 0, DWORD длина тела, тело, хвост
             классы CDataGrid, CLogicST, CLogicFBD, CSchedule
CFileObject  WORD 2, "CFileObject", WORD 0, size1, WORD 5, size2, тело, трейлер
             CXYPlot — тот же контейнер, что у графиков; вид различается по телу
плоский      Python:     WORD 1, DWORD число символов, UTF-16, WORD 0
             CDataTable: WORD 3, base, поля
```

Хвост `CDBObject` / `CLogicCore` / `CLogicDebug` — серверные метаданные: они переносятся как
есть, как и дескриптор кэша у мимиков.

### JSON документа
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

График пишется так же, с `"format": "GeoSCADA.Graph"`; поля модели те же, что в
[docs/GRAPH.ru.md](docs/GRAPH.ru.md) (`Fonts`, `Title`, `XAxis`, `YAxes`, `Traces`, `Columns`, …).

Правила отображения: `byte[]` — base64, перечисления — именами, `Guid` — строкой, числа
сохраняют точность (`ulong` не превращается в `double`); поля, которых нет в формате (например,
`D44` у кисти, `C8` у действия меню), пишутся как `null`. Абстрактные базовые классы
(`DrawObject`, `GdiAttribute`, `PickItem`) несут дискриминатор `"$type"`.

## ViewXFileDocTools

| команда | назначение |
|---|---|
| `info <file>` | контейнер и сводка документа (мимик, график или файловый объект) |
| `tree <file>` | слои и объекты, оси и тренды, поля и группы |
| `roundtrip <file>` | разбор → сборка → побайтовое сравнение (тело, контейнер, JSON) |
| `json <file> [out.json]` | JSON-представление |
| `fromjson <in.json> <out>` | документ из JSON |
| `verify <dir\|list>` | все проверки по корпусу (все виды документов) |
| `jsontrip <file>` | диагностика расхождения JSON-цикла |
| `sde <file>` | дерево объектов экспорта вместе с документами |
| `sde-extract <file> <out>` | поток содержимого одиночного экспорта |
| `sde-extract-all <file> <dir>` | все документы экспорта, по файлу на объект |
| `sde-replace <file> <object> <doc> <out>` | положить документ в экспорт (запись пересобирается) |
| `sde-check <file>` | круговой обход экспорта и все проверки каждого его документа |
| `viewx <file>` | обход документа через объектную модель ViewXApp |
| `graph-info <file>` | контейнер и документ графика |
| `graph-tree <file>` | оси, тренды и источники графика |
| `graph-body <file> <out>` | выгрузить тело `CGraphDoc` |
| `graph-pack <template> <body> <out>` | тело в контейнер шаблона (с его трейлером) |
| `graph-set-title`, `graph-set-axis-label`, `graph-set-trace-colour`, `graph-set-font-size` | правка графика и запись в том же формате |
| `doc-text <file>` | исходный текст Python-программы или ST-документа |
| `doc-set-text <in> <out> <txt>` | заменить этот текст (с самопроверкой) |
| `fetch <server> <path> <out>` | прочитать документ через клиент Geo SCADA (динамически) |
| `push <server> <path> <file>` | записать документ обратно на сервер |
| `client` | показать, какой `ClearScada.Client.dll` найден и загружен |

`fetch`/`push` работают с живой системой: подключение `ClearScada.Client.Simple.Connection`,
при необходимости — «provisional logon» текущей учётной записью Windows, содержимое читается и
пишется через `IObjectConfiguration.GetDocumentContent` / `SetDocumentContent`.

### Динамическое подключение клиента Geo SCADA

`ClearScada.Client.dll` — отдельно устанавливаемый закрытый компонент, поэтому в проекте нет ни
`<Reference>`, ни `HintPath`: `ViewXFileDocTools` собирается на машине без Geo SCADA. Всё нужное
(`Connection`, `IObjectConfiguration`, `ObjectDetails`, `Warning`) вызывается через отражение в
[ViewXFileDocTools/ClearScadaClient.cs](ViewXFileDocTools/ClearScadaClient.cs). Сборка ищется в порядке:

1. каталог из переменной окружения `VIEWXFILEDOC_CLIENT_DIR`;
2. `C:\Program Files\Schneider Electric\ClearSCADA Client`;
3. каталог самого приложения (локальная копия).

Найденный каталог дополнительно назначается путём поиска нативных DLL (`SetDllDirectory`), потому
что клиент работает через `DBClient.dll` и другие нативные библиотеки, лежащие рядом с ним, а его
собственные управляемые зависимости (`NLog.dll`) разрешаются обработчиком `AssemblyResolve` из того
же каталога. Если клиент не найден, команда завершается с кодом 3 и сообщением, что установить;
`ViewXFileDocTools client` показывает найденный путь и версию.

## Использование библиотек

```csharp
using ScxStorage.Mimic;
using ScxStorage.Storage;

// файл: .sde, .doc (поток содержимого) или .json — формат определяется по имени и первым байтам
MimicFile file = MimicFile.Open(@"C:\mimics\Product.sde");
MimicDocument document = file.Document;

foreach (DrawGroup layer in document.Image.Layers)
{
    Console.WriteLine(layer.Name + ": " + layer.Children.Count);
    foreach (DrawObject o in layer.SelfAndDescendants())
        Console.WriteLine("  " + o.ClassName + " '" + o.Name + "'");
}

file.Save(@"C:\mimics\Product-copy.sde");       // тот же формат, что и у исходного файла

// поток из ClearScada.Client (MemoryStream от GetDocumentContent)
MimicContentStream content = MimicContentStream.FromStream(serverStream);
MimicDocument fromServer = content.Document;
content.Document.Layers[0].Name = "Renamed";
MemoryStream back = content.ToMemoryStream();   // для SetDocumentContent

// JSON
string json = MimicJson.Serialize(document);
MimicDocument restored = MimicJson.Deserialize(json);

// график: тот же вход, другой вид документа
ScxDocument graphFile = ScxDocument.Open(@"C:\mimics\Full trend.doc");
if (graphFile.Kind == DocumentKind.Graph)
{
    GraphDocument graph = graphFile.Graph.Document;
    Console.WriteLine(graph.Title.Text + ": " + graph.YAxes.Count + " оси, " +
                      graph.Traces.Count + " тренда");
    graph.Title.Text = "Renamed";                     // модель изменяема
    graphFile.Save(@"C:\mimics\Full trend copy.doc"); // контейнер, трейлер сохраняется
}
```

```csharp
// объектная модель в стиле ViewX Automation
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

Подробности переноса кода с COM — [ViewXApp/README.ru.md](ViewXApp/README.ru.md).

## Границы

* `CDrwImage.view` (список именованных видов внутри документа) не реконструирован: в корпусе
  `viewCount = 0` везде, при ненулевом значении разбор падает с явной ошибкой.
* Старые версии схем (полилиния < 17, текст < 0x0E, группа 6–14, документ 0x35–0x38) не
  моделируются — современный writer их не создаёт.
* Экспорты `.sde` читаются для раскладки версий 6 и 7, которую пишет 6.88; блок зоны интересов
  версии формата 5 не разбирается, и файл с ним отвергается. Таблица экземпляров шаблонов
  проверяется, но хранится байтами, а не интерпретируется. Признак «есть дети» следует из класса, и
  `SdeContainerClasses` перечисляет производные от `CGroup` классы базы 6.88; класс вне таблицы
  принимается автоматически, если это единственное чтение, при котором файл сходится, и попадает в
  `UnlistedContainerClasses`.
* Дескриптор кэша ViewX переносится без изменений; его поля не интерпретируются. Поэтому документ,
  собранный «с нуля» из JSON (`MimicJson.Deserialize` → `ToArray`), содержит пустой дескриптор:
  структура записи `CDBObject` не реконструирована. Для записи на сервер берите поток, полученный
  из `GetDocumentContent`, — тогда дескриптор сохраняется.
* Графики: принимается только текущая комбинация версий (документ `0x10`, ось `8`, Y-ось `0x0E`,
  тренд `0x16`, источник `3`) и только `method = 5` (без сжатия). Трейлер, как и у мимиков,
  переносится, а не вычисляется; старые ветки формата не моделируются.
* Графики не выставляются через объектную модель ViewXApp: интерфейсы `IGraphDoc`,
  `IGraphXAxis`, `IGraphTrace` и остальные объявлены (код против COM компилируется), но
  реализованы чтение и запись самого документа на уровне ScxStorage.
* Остальные файловые объекты: у `CLogicFBD` разобрана таблица классов, сам граф — непрозрачные
  байты; у `CXYZPlot` разобран `CDataTarget` (заголовок, подписи осей), оси и кривые — байты;
  `CSchedule` полноценно разбирается для версии 3 и режима 2, прочие варианты сохраняются как
  есть. Неизвестный класс тела сохраняется как `RawBody`, поэтому файл всё равно
  восстанавливается байт в байт.
* В объектной модели ViewXApp реализованы чтение и структура документа, изменение геометрии,
  палитры и большинство свойств пера/кисти/шрифта — нет (они бросают
  `ViewXNotSupportedException` с именем члена). Полный список — в ViewXApp/README.ru.md.

## Статус этой спецификации

Форматы не документированы Schneider Electric. Здесь приведено независимое описание байтов,
которые продукт читает и пишет, вместе с реализацией, которая их воспроизводит: каждый документ
корпуса разбирается, собирается и сравнивается байт в байт, а там, где какой-то ветки формата в
корпусе нет, текст говорит об этом прямо, вместо того чтобы додумывать её смысл.

Это независимый проект. Он не связан со Schneider Electric, не одобрен ею и не поддерживается ею;
Geo SCADA Expert и ClearSCADA — товарные знаки их владельцев. Исходный код, двоичные файлы и
библиотеки типов Schneider Electric здесь не распространяются.

Полевые спецификации: мимики — [docs/MIMIC.ru.md](docs/MIMIC.ru.md), графики —
[docs/GRAPH.ru.md](docs/GRAPH.ru.md), остальные файловые объекты —
[docs/FILES.ru.md](docs/FILES.ru.md). Образцы: `samples/graphs` (9 документов живой базы),
`samples/other_docs` (16 документов) и `samples/exports` (3 экспорта); полный корпус мимиков не
закоммичен из-за размера.

