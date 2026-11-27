# ViewXApp — the managed object model of Serck.ViewXApplication

[Русский](README.ru.md) | English

The library reproduces in C# the object model of the Geo SCADA Expert automation COM server
(type library `Serck Controls ViewX Object Library`, LIBID
`eead1000-0777-11d2-af05-0000e82e7a14`) on top of `ScxStorage`: the same type and member names,
the same `DispId`s, the same enumerations and the same `IViewXApp → documents → layers → objects`
hierarchy. An application written against the COM interop is ported by replacing the assembly
reference and applying the syntax adjustments listed below.

## Where the surface comes from

`Generated/*.g.cs` is not written by hand — it is generated from the type library itself:

```
TlbImp.exe "C:\Program Files\Schneider Electric\ClearSCADA Client\ViewXCore.dll" ^
           /out:interop\ViewXInterop.dll /namespace:Serck
ViewXGen.exe surface interop\ViewXInterop.dll ViewXApp\Generated
```

`ViewXGen` reflects the output of `TlbImp` (that is, exactly what a project referencing the COM
interop sees) and emits:

| file | content |
|---|---|
| `Generated/Enums.g.cs` | all enumerations (`DrwType`, `WndState`, `DrwPickType`, …) with exact values |
| `Generated/Interfaces.g.cs` | all interfaces with `[Guid]`, `[InterfaceType]` and `[DispId]` on every member |
| `Generated/CoClasses.g.cs` | a reference list of the CoClasses (not compiled) |

CoClasses are written by hand: a managed class must implement every member of its interface, so
there can be no "empty" CoClasses. The implemented classes live in `Runtime/`.

## What is implemented

| interface | class | state |
|---|---|---|
| `IViewXApp` | `ApplicationClass` (+ `[ProgId("Serck.ViewXApplication")]`) | document collections, `WindowState`, `Visible` |
| `IViewXDocs`/`IServerDocs`/`IFileDocs` | `ViewXDocsClass`, `FileDocsClass`, `ServerDocsClass` | enumeration, indexer, `Count`, `Close`, `Open(file)` |
| `IMimicDoc`/`IFileDoc`/`IServerDoc` | `MimicClass` | name, moniker, layers, parameters, script, `Save`/`SaveAs`, sizes |
| `IDrwLayers` | `DrwLayersClass` | enumeration, `Add`, `Remove`, `Move` |
| `IDrwObject` | `DrwObjectClass` | name, type, bounds, visibility, tooltip, path, menu, animations |
| `IDrwGroup` | `DrwGroupClass` | layer and nested group, `Count`, indexer, `FindObject` |
| `IDrwPolyline` | `DrwPolylineClass` | pen, brush, figures (`IDrwFigures`) |
| `IDrwText` | `DrwTextClass` | text, value, font, brushes, border |
| `IDrwImage`/`IDrwRemoteImage` | `DrwImageClass`, `DrwRemoteImageClass` | MIME type, content, URL |
| `IDrwEmbeddedMimic` | `DrwEmbeddedMimicClass` | `Definition` (moniker of the embedded mimic) |
| `IDrwPipe` | `DrwPipeClass` | width, fill |
| `IDrwPen`, `IDrwBrush`, `IDrwFont`, `IDrwPipeBrush` | `DrwPenClass`, `DrwBrushClass`, `DrwFontClass`, `DrwPipeBrushClass` | the members that exist in the stream (colour, width, font family/size, alpha) |
| `IDrwPath`, `IDrwPoint`, `IDrwSegment(s)`, `IDrwFigures`, `IDrwFigure` | `DrwPathClass`, `DrwPointClass`, `DrwSegmentClass`, `DrwSegmentsClass`, `DrwFiguresClass`, `DrwFigureClass` | the whole geometry |
| `IDrwAnimations`, `IDrwAnimation` | `DrwAnimationsClass`, `DrwAnimationClass` | enumeration and animation names |
| `IDrwPickMenu`, `IDrwPickItem/Action/SubMenu`, `IDrwPickActionArguments` | `DrwPickMenuClass`, `DrwPickActionClass`, `DrwPickSubMenuClass`, `DrwPickActionArgumentsClass` | menu tree, items, arguments |
| `IDrwParameters`, `IDrwParameter` | `DrwParametersClass`, `DrwParameterClass` | parameter table, values |
| `IDrwViews`, `IDrwView` | `DrwViewsClass`, `DrwViewClass` | named views (in memory) |

Everything else — object creation (`IDrwGroup.AddLine`, `AddText`, `AddEmbeddedMimic`, …),
editing (`DeleteSelected`, `Cut`, `Paste`, `Undo`), dialogs (`IDrwGroup.MakeGroup`,
`BreakGroup`), graphs/lists/maps/script forms (`IDrwGraph`, `IDrwEmbeddedList`, `IDrwMap`,
`IViewXScript*`) — is declared in the interfaces (code written against COM still compiles) but
throws `ViewXNotSupportedException` with the member name when called. This is deliberate: an
explicit refusal at the point of use is better than an "almost right" value.

## Porting code from the COM interop

1. **Creating the application.** Instead of `new Serck.ApplicationClass()` (COM) use
   `Serck.ViewXApplication.Create()`; instead of `CreateObject("Serck.ViewXApplication")` use
   `Serck.ViewXApplication.Create()` as well. To open a file or a stream:
   `ViewXApplication.Open(MimicFile)` or `ViewXApplication.Open(MimicContentStream, fullName)`.

2. **Indexed properties.** C# cannot declare named properties with parameters, so:
   * `collection.Item[i]` → `collection[i]` (a real indexer whose metadata name is `Item`);
   * parameterized properties that are not `Item` became methods: `app.Documents["2"]` →
     `app.get_Documents("2")`, `app.IsSystemConnected["Local"]` →
     `app.get_IsSystemConnected("Local")`, `group.FindObject[x, y, …]` →
     `group.get_FindObject(x, y, …)`, `app.OpenURL["…", out err]` →
     `app.get_OpenURL("…", out err)`, `segment.Point[i]` → `segment.get_Point(i)`.

3. **Events.** `DViewXDocEvents` is not implemented (the library has no event source); the
   `*_Event` interfaces exist but are empty. Code that subscribed to events has to be replaced by
   polling.

4. **`Marshal`/COM specifics.** The interfaces are not marked `[ComImport]` (otherwise they could
   not be implemented in managed code), so `Marshal.IsComObject`, `Marshal.GetTypeFromCLSID` and
   the like do not apply to them; instead of
   `Activator.CreateInstance(Type.GetTypeFromProgID(...))` use `ViewXApplication.Create()`.

5. **`object` returns.** Some members return coclass interfaces (`DrwObject`, `FileDoc`,
   `ServerDoc`, …) — these are implemented by the same classes, so casts such as
   `(Serck.DrwPolyline)layer[j]` work; for types without an implementation (graphs, lists, maps)
   the cast raises the ordinary `InvalidCastException`.

## Example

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

## Limitations worth knowing

* The `X1/Y1/X2/Y2` bounds are derived from the object's geometry (points, nested objects) and
  not read from a separate field: the stream has no such field, and ViewX also derives them from
  the geometry.
* `DrwType` is `Serck.DrwType` from the type library; the values match `DrwType` in ScxStorage
  (both come from the same type library).
* Changing the document changes the ScxStorage model; saving (`IMimicDoc.Save`) writes it in the
  format it was opened from (content stream, `.sde` or JSON).
