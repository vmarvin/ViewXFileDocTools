# ViewXApp — управляемая объектная модель Serck.ViewXApplication

[Русский](README.ru.md) | [English](README.md)

Библиотека воспроизводит в C# объектную модель COM-сервера автоматизации Geo SCADA Expert
(библиотека типов `Serck Controls ViewX Object Library`, LIBID `eead1000-0777-11d2-af05-0000e82e7a14`)
поверх `ScxStorage`: те же имена типов и членов, те же `DispId`, те же перечисления и та же
иерархия `IViewXApp → документы → слои → объекты`. Приложение, написанное против COM-интеропа,
переносится заменой ссылки на сборку и перечисленных ниже синтаксических правок.

## Откуда берётся поверхность

`Generated/*.g.cs` не пишутся руками — они генерируются из самой библиотеки типов:

```
TlbImp.exe "C:\Program Files\Schneider Electric\ClearSCADA Client\ViewXCore.dll" ^
           /out:interop\ViewXInterop.dll /namespace:Serck
ViewXGen.exe surface interop\ViewXInterop.dll ViewXApp\Generated
```

`ViewXGen` отражает результат `TlbImp` (то есть ровно то, что видит проект, ссылающийся на
COM-интероп), и выводит:

| файл | содержимое |
|---|---|
| `Generated/Enums.g.cs` | все перечисления (`DrwType`, `WndState`, `DrwPickType`, …) с точными значениями |
| `Generated/Interfaces.g.cs` | все интерфейсы с `[Guid]`, `[InterfaceType]` и `[DispId]` на каждом члене |
| `Generated/CoClasses.g.cs` | справочный список CoClass'ов (в компиляцию не входит) |

CoClass'ы пишутся руками: управляемый класс обязан реализовать все члены своего интерфейса,
поэтому «пустых» CoClass'ов быть не может. Реализованные классы — в `Runtime/`.

## Что реализовано

| интерфейс | класс | состояние |
|---|---|---|
| `IViewXApp` | `ApplicationClass` (+ `[ProgId("Serck.ViewXApplication")]`) | коллекции документов, `WindowState`, `Visible` |
| `IViewXDocs`/`IServerDocs`/`IFileDocs` | `ViewXDocsClass`, `FileDocsClass`, `ServerDocsClass` | перечисление, индекс, `Count`, `Close`, `Open(файл)` |
| `IMimicDoc`/`IFileDoc`/`IServerDoc` | `MimicClass` | имя, монейкер, слои, параметры, скрипт, `Save`/`SaveAs`, размеры |
| `IDrwLayers` | `DrwLayersClass` | перечисление, `Add`, `Remove`, `Move` |
| `IDrwObject` | `DrwObjectClass` | имя, тип, координаты, видимость, подсказка, путь, меню, анимации |
| `IDrwGroup` | `DrwGroupClass` | слой и вложенная группа, `Count`, индекс, `FindObject` |
| `IDrwPolyline` | `DrwPolylineClass` | перо, кисть, фигуры (`IDrwFigures`) |
| `IDrwText` | `DrwTextClass` | текст, значение, шрифт, кисти, рамка |
| `IDrwImage`/`IDrwRemoteImage` | `DrwImageClass`, `DrwRemoteImageClass` | MIME-тип, содержимое, URL |
| `IDrwEmbeddedMimic` | `DrwEmbeddedMimicClass` | `Definition` (монейкер встроенного мимика) |
| `IDrwPipe` | `DrwPipeClass` | ширина, заливка |
| `IDrwPen`, `IDrwBrush`, `IDrwFont`, `IDrwPipeBrush` | `DrwPenClass`, `DrwBrushClass`, `DrwFontClass`, `DrwPipeBrushClass` | те члены, что стоят в потоке (цвет, ширина, семья/размер шрифта, альфа) |
| `IDrwPath`, `IDrwPoint`, `IDrwSegment(s)`, `IDrwFigures`, `IDrwFigure` | `DrwPathClass`, `DrwPointClass`, `DrwSegmentClass`, `DrwSegmentsClass`, `DrwFiguresClass`, `DrwFigureClass` | полная геометрия |
| `IDrwAnimations`, `IDrwAnimation` | `DrwAnimationsClass`, `DrwAnimationClass` | перечисление и имена анимаций |
| `IDrwPickMenu`, `IDrwPickItem/Action/SubMenu`, `IDrwPickActionArguments` | `DrwPickMenuClass`, `DrwPickActionClass`, `DrwPickSubMenuClass`, `DrwPickActionArgumentsClass` | дерево меню, пункты, аргументы |
| `IDrwParameters`, `IDrwParameter` | `DrwParametersClass`, `DrwParameterClass` | таблица параметров, значения |
| `IDrwViews`, `IDrwView` | `DrwViewsClass`, `DrwViewClass` | именованные виды (в памяти) |

Всё остальное — создание объектов (`IDrwGroup.AddLine`, `AddText`, `AddEmbeddedMimic`, …),
редактирование (`DeleteSelected`, `Cut`, `Paste`, `Undo`), диалоги (`IDrwGroup.MakeGroup`,
`BreakGroup`), графики/списки/карты/скрипт-формы (`IDrwGraph`, `IDrwEmbeddedList`, `IDrwMap`,
`IViewXScript*`) — объявлено в интерфейсах (код, написанный против COM, компилируется), но при
вызове бросает `ViewXNotSupportedException` с именем члена. Это сделано намеренно: лучше явный
отказ в точке использования, чем «почти правильное» значение.

## Перенос кода с COM-интеропа

1. **Создание приложения.** Вместо `new Serck.ApplicationClass()` (COM) —
   `Serck.ViewXApplication.Create()`; вместо `CreateObject("Serck.ViewXApplication")` —
   `Serck.ViewXApplication.Create()`. Открыть файл/поток:
   `ViewXApplication.Open(MimicFile)` или `ViewXApplication.Open(MimicContentStream, fullName)`.

2. **Индексируемые свойства.** C# не умеет объявлять именованные свойства с параметрами, поэтому:
   * `collection.Item[i]` → `collection[i]` (настоящий индексатор с именем метаданных `Item`);
   * свойства с параметрами, не являющиеся `Item`, стали методами: `app.Documents["2"]` →
     `app.get_Documents("2")`, `app.IsSystemConnected["Local"]` →
     `app.get_IsSystemConnected("Local")`, `group.FindObject[x, y, …]` →
     `group.get_FindObject(x, y, …)`, `app.OpenURL["…", out err]` →
     `app.get_OpenURL("…", out err)`, `segment.Point[i]` → `segment.get_Point(i)`.

3. **События.** `DViewXDocEvents` не реализованы (у библиотеки нет источника событий); интерфейсы
   `*_Event` присутствуют, но пусты. Код, подписывавшийся на события, нужно заменить опросом.

4. **`Marshal`/`COM`-специфика.** Интерфейсы не помечены `[ComImport]` (иначе их нельзя
   реализовать в управляемом коде), поэтому `Marshal.IsComObject`, `Marshal.GetTypeFromCLSID`
   и подобное к ним неприменимы; вместо `Activator.CreateInstance(Type.GetTypeFromProgID(...))`
   используется `ViewXApplication.Create()`.

5. **`object`-возвраты.** Часть членов возвращает coclass-интерфейсы (`DrwObject`, `FileDoc`,
   `ServerDoc`, …) — они реализованы теми же классами, так что приведение
   `(Serck.DrwPolyline)layer[j]` работает; для типов, у которых нет реализации (графики, списки,
   карты), приведение даёт обычный `InvalidCastException`.

## Пример

```csharp
using Serck;
using ScxStorage.Storage;

ApplicationClass app = ViewXApplication.Open(MimicFile.Open(@"C:\mimics\Product.sde"));
IViewXDocs documents = app.Mimics;                 // FileDocs
IMimicDoc mimic = (IMimicDoc)documents[0];

Console.WriteLine(mimic.Name + "  " + mimic.Moniker + "  " + mimic.Width + "x" + mimic.Height);

for (int l = 0; l < mimic.Layers.Count; l++)
{
    DrwGroup layer = mimic.Layers[l];
    Console.WriteLine(layer.Name + ": " + layer.Count + " object(s)");
    for (int i = 0; i < layer.Count; i++)
    {
        DrwObject o = layer[i];
        Console.WriteLine("  " + o.Type + " " + o.Name +
                          " (" + o.X1 + "," + o.Y1 + ")-(" + o.X2 + "," + o.Y2 + ")");
        if (o is DrwText text) Console.WriteLine("     text: " + text.Text + " / " + text.Font.Family);
        if (o is DrwPolyline polyline) Console.WriteLine("     figures: " + polyline.Figures.Count);
    }
}
```

## Ограничения, о которых стоит знать

* Координаты `X1/Y1/X2/Y2` выводятся из геометрии объекта (точки, вложенные объекты), а не берутся
  из отдельного поля: в потоке их нет, ViewX тоже вычисляет их из геометрии.
* `DrwType` — это `Serck.DrwType` из библиотеки типов; значения совпадают с `DrwType` в ScxStorage
  (оба получены из одной библиотеки типов).
* Изменение документа меняет модель ScxStorage; сохранение (`IMimicDoc.Save`) пишет её в исходном
  формате (поток содержимого, `.sde` или JSON — как файл был открыт).
