// Adapts the ScxStorage drawing model to the ViewX object model: one class per coclass, with the
// flat interface re-declarations of the type library satisfied by the shared base.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using ScxStorage.Mimic;

namespace Serck
{
    /// <summary>Serck DrwObject - IDrwObject over a ScxStorage drawing object.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwObjectClass : DrwObject
    {
        internal readonly ViewXContext Context;
        internal readonly DrawObject Model;
        internal readonly object ParentObject;

        internal DrwObjectClass(ViewXContext context, DrawObject model, object parent)
        {
            Context = context;
            Model = model;
            ParentObject = parent;
        }

        protected internal DrawGroup ModelGroup => Model as DrawGroup;

        public virtual string Name
        {
            get => Model.Name;
            set => Model.Name = value ?? string.Empty;
        }

        public virtual object Parent => ParentObject;

        public virtual DrwType Type => (DrwType)(int)Model.Type;

        public virtual DrwGroup Group => ParentObject as DrwGroup;

        public virtual int X1
        {
            get
            {
                Model.GetBounds(out int x1, out int _, out int __, out int ___);
                return x1;
            }
        }

        public virtual int Y1
        {
            get
            {
                Model.GetBounds(out int _, out int y1, out int __, out int ___);
                return y1;
            }
        }

        public virtual int X2
        {
            get
            {
                Model.GetBounds(out int _, out int __, out int x2, out int ___);
                return x2;
            }
        }

        public virtual int Y2
        {
            get
            {
                Model.GetBounds(out int _, out int __, out int ___, out int y2);
                return y2;
            }
        }

        public virtual bool Selected { get; set; }

        public virtual DrwAnimations Animations =>
            Context.Wrap(Model.Animations, () => (DrwAnimations)new DrwAnimationsClass(
                Context, Model.Animations, this));

        public virtual bool Visible
        {
            get => Model.Visible;
            set => Model.Visible = value;
        }

        public virtual string TooltipText
        {
            get => Model.ExtraText;
            set => Model.ExtraText = value ?? string.Empty;
        }

        public virtual DrwPickMenu PickMenu =>
            Context.Wrap(Model.PickMenu, () => (DrwPickMenu)new DrwPickMenuClass(Context, Model.PickMenu, this));

        public virtual DrwPickType PickType
        {
            get => DrwPickType.PickNone;
            set => throw new ViewXNotSupportedException("IDrwObject.PickType set");
        }

        public virtual string PickParam
        {
            get => string.Empty;
            set => throw new ViewXNotSupportedException("IDrwObject.PickParam set");
        }

        public virtual string PickComment
        {
            get => string.Empty;
            set => throw new ViewXNotSupportedException("IDrwObject.PickComment set");
        }

        public virtual double PosMax
        {
            get => throw new ViewXNotSupportedException("IDrwObject.PosMax");
            set => throw new ViewXNotSupportedException("IDrwObject.PosMax");
        }

        public virtual double PosMin
        {
            get => throw new ViewXNotSupportedException("IDrwObject.PosMin");
            set => throw new ViewXNotSupportedException("IDrwObject.PosMin");
        }

        public virtual double PosVal
        {
            get => throw new ViewXNotSupportedException("IDrwObject.PosVal");
            set => throw new ViewXNotSupportedException("IDrwObject.PosVal");
        }

        public virtual DrwPosition PosAnchor
        {
            get => throw new ViewXNotSupportedException("IDrwObject.PosAnchor");
            set => throw new ViewXNotSupportedException("IDrwObject.PosAnchor");
        }

        public virtual DrwPath Path => Context.Wrap(Model.Path, () => (DrwPath)new DrwPathClass(Context, Model, this));

        public virtual bool PickDisabled
        {
            get => false;
            set => throw new ViewXNotSupportedException("IDrwObject.PickDisabled set");
        }

        public virtual Application Application => Context.Application;

        public virtual void Index()
        {
            // Z-order index: the records are stored in drawing order, so there is nothing to do.
        }

        public virtual void Delete()
        {
            if (Model.Parent != null)
            {
                Model.Parent.Children.Remove(Model);
                return;
            }
            if (Model is DrawGroup group && group.Header != null && ParentObject is MimicClass document)
                document.Document.Image.Layers.Remove(group);
        }

        public virtual void Move(int X, int Y) => throw new ViewXNotSupportedException("IDrwObject.Move");

        public virtual void Rotate(double Angle) => throw new ViewXNotSupportedException("IDrwObject.Rotate");

        public virtual void Resize(int W, int H) => throw new ViewXNotSupportedException("IDrwObject.Resize");

        public override string ToString() => Model.ToString();
    }

    /// <summary>Serck DrwGroup - a layer or a nested group.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwGroupClass : DrwObjectClass, DrwGroup
    {
        internal DrwGroupClass(ViewXContext context, DrawGroup model, object parent)
            : base(context, model, parent)
        {
        }

        internal DrawGroup GroupModel => (DrawGroup)Model;

        public override string Name
        {
            get
            {
                // The layer name ViewX shows is the group name of the base block; the header
                // string at +0x1e0 is empty in every document of the live corpus.
                if (!string.IsNullOrEmpty(GroupModel.Name)) return GroupModel.Name;
                return GroupModel.Header != null ? GroupModel.Header.Name : string.Empty;
            }
            set
            {
                GroupModel.Name = value ?? string.Empty;
                if (GroupModel.Header != null) GroupModel.Header.Name = value ?? string.Empty;
            }
        }

        public virtual int Count => GroupModel.Children.Count;

        public DrwObject this[object Idx]
        {
            get
            {
                int index = Convert.ToInt32(Idx, CultureInfo.InvariantCulture);
                if (index < 0 || index >= GroupModel.Children.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "object index " + index + " is out of range");
                return ViewXFactory.Wrap(Context, GroupModel.Children[index], this);
            }
        }

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < GroupModel.Children.Count; i++) yield return this[i];
        }

        public virtual DrwObject get_FindObject(int X, int Y, int TrackerSize, int Tolerance, int HandleSize)
        {
            for (int i = GroupModel.Children.Count - 1; i >= 0; i--)
            {
                DrwObject candidate = this[i];
                int margin = Tolerance < 0 ? 0 : Tolerance;
                if (X >= candidate.X1 - margin && X <= candidate.X2 + margin &&
                    Y >= candidate.Y1 - margin && Y <= candidate.Y2 + margin)
                    return candidate;
            }
            return null;
        }

        public virtual DrwImageAlignment ImageAlignment
        {
            get => throw new ViewXNotSupportedException("IDrwGroup.ImageAlignment");
            set => throw new ViewXNotSupportedException("IDrwGroup.ImageAlignment");
        }

        public virtual int MinZoom
        {
            get => throw new ViewXNotSupportedException("IDrwGroup.MinZoom");
            set => throw new ViewXNotSupportedException("IDrwGroup.MinZoom");
        }

        public virtual int MaxZoom
        {
            get => throw new ViewXNotSupportedException("IDrwGroup.MaxZoom");
            set => throw new ViewXNotSupportedException("IDrwGroup.MaxZoom");
        }

        public virtual string Format
        {
            get => throw new ViewXNotSupportedException("IDrwGroup.Format");
            set => throw new ViewXNotSupportedException("IDrwGroup.Format");
        }

        public virtual double Rotation
        {
            get => throw new ViewXNotSupportedException("IDrwGroup.Rotation");
            set => throw new ViewXNotSupportedException("IDrwGroup.Rotation");
        }

        public virtual DrwPosition PivotType
        {
            get => throw new ViewXNotSupportedException("IDrwGroup.PivotType");
            set => throw new ViewXNotSupportedException("IDrwGroup.PivotType");
        }

        public virtual DrwBrush PolyFill => throw new ViewXNotSupportedException("IDrwGroup.PolyFill");

        public virtual DrwBrush TextPen => throw new ViewXNotSupportedException("IDrwGroup.TextPen");

        public virtual DrwPen PolyLine => throw new ViewXNotSupportedException("IDrwGroup.PolyLine");

        public virtual DrwFont TextFont => throw new ViewXNotSupportedException("IDrwGroup.TextFont");

        public virtual bool Fixed
        {
            get => throw new ViewXNotSupportedException("IDrwGroup.Fixed");
            set => throw new ViewXNotSupportedException("IDrwGroup.Fixed");
        }

        public virtual bool OperatorControlled
        {
            get => throw new ViewXNotSupportedException("IDrwGroup.OperatorControlled");
            set => throw new ViewXNotSupportedException("IDrwGroup.OperatorControlled");
        }

        public virtual DrwBrush TextFill => throw new ViewXNotSupportedException("IDrwGroup.TextFill");

        public virtual DrwBrush ButtonPen => throw new ViewXNotSupportedException("IDrwGroup.ButtonPen");

        public virtual DrwBrush ButtonFill => throw new ViewXNotSupportedException("IDrwGroup.ButtonFill");

        public virtual DrwFont ButtonFont => throw new ViewXNotSupportedException("IDrwGroup.ButtonFont");

        public virtual DrwPipeBrush PipeFill => throw new ViewXNotSupportedException("IDrwGroup.PipeFill");

        public virtual double PipeWidth
        {
            get => throw new ViewXNotSupportedException("IDrwGroup.PipeWidth");
            set => throw new ViewXNotSupportedException("IDrwGroup.PipeWidth");
        }

        public virtual DrwPolyline AddLine(int X1, int Y1, int X2, int Y2) => throw NotSupported("AddLine");

        public virtual DrwPolyline AddRectangle(int X1, int Y1, int X2, int Y2) => throw NotSupported("AddRectangle");

        public virtual DrwText AddText(int X1, int Y1, int X2, int Y2) => throw NotSupported("AddText");

        public virtual DrwPolyline AddEllipse(int X1, int Y1, int X2, int Y2) => throw NotSupported("AddEllipse");

        public virtual DrwEmbeddedMimic AddEmbeddedMimic(string System, string Mimic, int X1, int Y1, int X2, int Y2) =>
            throw NotSupported("AddEmbeddedMimic");

        public virtual DrwOLE AddOLE(string Name, int X1, int Y1, int X2, int Y2) => throw NotSupported("AddOLE");

        public virtual DrwPolyline AddPolyline() => throw NotSupported("AddPolyline");

        public virtual void SelectAll(bool Select) => throw NotSupported("SelectAll");

        public virtual void SelectAt(int X, int Y, int TrackerSize, int Tolerance, int HandleSize) =>
            throw NotSupported("SelectAt");

        public virtual void SelectInRange(int X1, int Y1, int X2, int Y2) => throw NotSupported("SelectInRange");

        public virtual void MakeGroup() => throw NotSupported("MakeGroup");

        public virtual void BreakGroup() => throw NotSupported("BreakGroup");

        public virtual void RotateSelected(double Angle) => throw NotSupported("RotateSelected");

        public virtual DrwImage AddImage(string FileName, int X1, int Y1, int X2, int Y2) => throw NotSupported("AddImage");

        public virtual void AlignToLeft() => throw NotSupported("AlignToLeft");

        public virtual void AlignToCentreHoriz() => throw NotSupported("AlignToCentreHoriz");

        public virtual void AlignToRight() => throw NotSupported("AlignToRight");

        public virtual void AlignToTop() => throw NotSupported("AlignToTop");

        public virtual void AlignToCentreVert() => throw NotSupported("AlignToCentreVert");

        public virtual void AlignToBottom() => throw NotSupported("AlignToBottom");

        public virtual void BringToFront() => throw NotSupported("BringToFront");

        public virtual void SendToBack() => throw NotSupported("SendToBack");

        public virtual void Undo() => throw NotSupported("Undo");

        public virtual void Redo() => throw NotSupported("Redo");

        public virtual void SelectObject(DrwObject pObject) => throw NotSupported("SelectObject");

        public virtual DrwRemoteImage AddRemoteImage(string url, int X1, int Y1, int X2, int Y2) =>
            throw NotSupported("AddRemoteImage");

        public virtual DrwEmbeddedGraph AddEmbeddedGraph(string System, string Graph, int X1, int Y1, int X2, int Y2) =>
            throw NotSupported("AddEmbeddedGraph");

        public virtual DrwEmbeddedList AddEmbeddedList(string System, string Sql, int X1, int Y1, int X2, int Y2) =>
            throw NotSupported("AddEmbeddedList");

        public virtual DrwButton AddButton(int X1, int Y1, int X2, int Y2) => throw NotSupported("AddButton");

        public virtual DrwEmbeddedAlarmList AddEmbeddedAlarmList(string System, int X1, int Y1, int X2, int Y2) =>
            throw NotSupported("AddEmbeddedAlarmList");

        public virtual DrwPieChart AddPieChart(int X1, int Y1, int X2, int Y2) => throw NotSupported("AddPieChart");

        public virtual DrwPipe AddPipe() => throw NotSupported("AddPipe");

        public virtual DrwSVGFile AddSVGFile(string FileName, int X1, int Y1, int X2, int Y2) => throw NotSupported("AddSVGFile");

        public virtual DrwMap AddMap(string System, string Sql, string Source, string Position, int Zoom,
            int X1, int Y1, int X2, int Y2) => throw NotSupported("AddMap");

        private static ViewXNotSupportedException NotSupported(string member) =>
            new ViewXNotSupportedException("IDrwGroup." + member);
    }

    /// <summary>Serck DrwPolyline - the polylines and figures of a mimic.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwPolylineClass : DrwObjectClass, DrwPolyline
    {
        internal DrwPolylineClass(ViewXContext context, DrawPolyline model, object parent)
            : base(context, model, parent)
        {
        }

        internal DrawPolyline Polyline => (DrawPolyline)Model;

        public virtual double Rotation
        {
            get => throw new ViewXNotSupportedException("IDrwPolyline.Rotation");
            set => throw new ViewXNotSupportedException("IDrwPolyline.Rotation");
        }

        public virtual DrwPosition PivotType
        {
            get => throw new ViewXNotSupportedException("IDrwPolyline.PivotType");
            set => throw new ViewXNotSupportedException("IDrwPolyline.PivotType");
        }

        public virtual double SizeMax
        {
            get => throw new ViewXNotSupportedException("IDrwPolyline.SizeMax");
            set => throw new ViewXNotSupportedException("IDrwPolyline.SizeMax");
        }

        public virtual double SizeMin
        {
            get => throw new ViewXNotSupportedException("IDrwPolyline.SizeMin");
            set => throw new ViewXNotSupportedException("IDrwPolyline.SizeMin");
        }

        public virtual double SizeVal
        {
            get => throw new ViewXNotSupportedException("IDrwPolyline.SizeVal");
            set => throw new ViewXNotSupportedException("IDrwPolyline.SizeVal");
        }

        public virtual int SizeDir
        {
            get => throw new ViewXNotSupportedException("IDrwPolyline.SizeDir");
            set => throw new ViewXNotSupportedException("IDrwPolyline.SizeDir");
        }

        public virtual DrwBrush Fill =>
            Context.Wrap(Polyline.Brush, () => (DrwBrush)new DrwBrushClass(Context, Polyline.Brush, this));

        public virtual DrwPen Line =>
            Context.Wrap(Polyline.Pen, () => (DrwPen)new DrwPenClass(Context, Polyline.Pen, this));

        private DrwFiguresClass _figures;

        public virtual DrwFigures Figures =>
            _figures ?? (_figures = new DrwFiguresClass(Context, Polyline, this));

        public virtual bool LineExtents
        {
            get => throw new ViewXNotSupportedException("IDrwPolyline.LineExtents");
            set => throw new ViewXNotSupportedException("IDrwPolyline.LineExtents");
        }

        public virtual DrwFillMode FillMode
        {
            get => throw new ViewXNotSupportedException("IDrwPolyline.FillMode");
            set => throw new ViewXNotSupportedException("IDrwPolyline.FillMode");
        }
    }

    /// <summary>Serck DrwText - a text object.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwTextClass : DrwObjectClass, DrwText
    {
        internal DrwTextClass(ViewXContext context, DrawText model, object parent)
            : base(context, model, parent)
        {
        }

        internal DrawText TextModel => (DrawText)Model;

        public virtual string Format
        {
            get => throw new ViewXNotSupportedException("IDrwText.Format");
            set => throw new ViewXNotSupportedException("IDrwText.Format");
        }

        public virtual DrwBrush Pen =>
            Context.Wrap(TextModel.Brush1, () => (DrwBrush)new DrwBrushClass(Context, TextModel.Brush1, this));

        public virtual DrwFont Font =>
            Context.Wrap(TextModel.Font, () => (DrwFont)new DrwFontClass(Context, TextModel.Font, this));

        public virtual string Text
        {
            get => TextModel.Text;
            set => TextModel.Text = value ?? string.Empty;
        }

        public virtual object Value
        {
            get => TextModel.Value.Value;
            set => TextModel.Value = Variant.FromValue(0x0008, value);
        }

        public virtual DrwBrush Fill =>
            Context.Wrap(TextModel.Brush2, () => (DrwBrush)new DrwBrushClass(Context, TextModel.Brush2, this));

        public virtual DrwPen Border =>
            Context.Wrap(TextModel.Pen, () => (DrwPen)new DrwPenClass(Context, TextModel.Pen, this));
    }

    /// <summary>Serck DrwImage - a bitmap embedded in the document.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwImageClass : DrwObjectClass, DrwImage
    {
        internal DrwImageClass(ViewXContext context, DrawLocalBitmap model, object parent)
            : base(context, model, parent)
        {
        }

        internal DrawLocalBitmap Bitmap => (DrawLocalBitmap)Model;

        public virtual DrwImageAlignment Alignment
        {
            get => throw new ViewXNotSupportedException("IDrwImage.Alignment");
            set => throw new ViewXNotSupportedException("IDrwImage.Alignment");
        }

        public virtual string MimeType => SniffMime(Bitmap.Data) ?? "image/png";

        private static string SniffMime(byte[] data)
        {
            if (data == null || data.Length < 8) return null;
            if (data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47) return "image/png";
            if (data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46) return "image/gif";
            if (data[0] == 0x42 && data[1] == 0x4D) return "image/bmp";
            return null;
        }

        public virtual string Extension => ".png";

        public virtual object Content => Bitmap.Data;
    }

    /// <summary>Serck DrwRemoteImage - an image referenced by URL.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwRemoteImageClass : DrwImageClass, DrwRemoteImage
    {
        internal DrwRemoteImageClass(ViewXContext context, DrawRemoteBitmap model, object parent)
            : base(context, new DrawLocalBitmap { Name = model.Name }, parent)
        {
            RemoteModel = model;
        }

        internal DrawRemoteBitmap RemoteModel { get; }

        public virtual string url
        {
            get => RemoteModel.Url;
            set => RemoteModel.Url = value ?? string.Empty;
        }

        public virtual int RefreshRate
        {
            get => (int)RemoteModel.Dword2;
            set => RemoteModel.Dword2 = (uint)value;
        }

        public override string Name
        {
            get => RemoteModel.Name;
            set => RemoteModel.Name = value ?? string.Empty;
        }
    }

    /// <summary>Serck DrwEmbeddedMimic - a reference to another mimic.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwEmbeddedMimicClass : DrwObjectClass, DrwEmbeddedMimic
    {
        internal DrwEmbeddedMimicClass(ViewXContext context, DrawEmbeddedMimic model, object parent)
            : base(context, model, parent)
        {
        }

        internal DrawEmbeddedMimic Embedded => (DrawEmbeddedMimic)Model;

        public virtual bool MaintainAspectRatio
        {
            get => throw new ViewXNotSupportedException("IDrwEmbeddedMimic.MaintainAspectRatio");
            set => throw new ViewXNotSupportedException("IDrwEmbeddedMimic.MaintainAspectRatio");
        }

        public virtual string Definition => Embedded.Moniker;

        public virtual bool RelativeReference
        {
            get => throw new ViewXNotSupportedException("IDrwEmbeddedMimic.RelativeReference");
            set => throw new ViewXNotSupportedException("IDrwEmbeddedMimic.RelativeReference");
        }

        public virtual bool Shared
        {
            get => throw new ViewXNotSupportedException("IDrwEmbeddedMimic.Shared");
            set => throw new ViewXNotSupportedException("IDrwEmbeddedMimic.Shared");
        }
    }

    /// <summary>Serck DrwPipe - a polyline drawn as a pipe.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwPipeClass : DrwObjectClass, DrwPipe
    {
        internal DrwPipeClass(ViewXContext context, DrawPipe model, object parent)
            : base(context, model, parent)
        {
        }

        internal DrawPipe PipeModel => (DrawPipe)Model;

        public virtual DrwFigures Figures => throw new ViewXNotSupportedException("IDrwPipe.Figures");

        public virtual DrwPipeBrush Fill =>
            Context.Wrap(PipeModel.Fill, () => (DrwPipeBrush)new DrwPipeBrushClass(Context, PipeModel.Fill, this));

        public virtual double Width
        {
            get => PipeModel.Width;
            set => PipeModel.Width = value;
        }
    }

    /// <summary>Creates the adapter that matches the model class of a drawing object.</summary>
    internal static class ViewXFactory
    {
        public static DrwObject Wrap(ViewXContext context, DrawObject model, object parent)
        {
            if (model is DrawGroup group)
                return context.Wrap(group, () => new DrwGroupClass(context, group, parent));
            if (model is DrawPolyline polyline)
                return context.Wrap(polyline, () => new DrwPolylineClass(context, polyline, parent));
            if (model is DrawText text)
                return context.Wrap(text, () => new DrwTextClass(context, text, parent));
            if (model is DrawLocalBitmap bitmap)
                return context.Wrap(bitmap, () => new DrwImageClass(context, bitmap, parent));
            if (model is DrawRemoteBitmap remote)
                return context.Wrap(remote, () => new DrwRemoteImageClass(context, remote, parent));
            if (model is DrawEmbeddedMimic embedded)
                return context.Wrap(embedded, () => new DrwEmbeddedMimicClass(context, embedded, parent));
            if (model is DrawPipe pipe)
                return context.Wrap(pipe, () => new DrwPipeClass(context, pipe, parent));
            return context.Wrap(model, () => new DrwObjectClass(context, model, parent));
        }

        public static DrwPickItem WrapPick(ViewXContext context, PickItem item, object parent)
        {
            if (item is PickSubMenu subMenu)
                return context.Wrap(subMenu, () => new DrwPickSubMenuClass(context, subMenu, parent));
            var action = (PickAction)item;
            return context.Wrap(action, () => new DrwPickActionClass(context, action, parent));
        }

        public static DrwPickActionArguments WrapArguments(ViewXContext context, PickActionArgs model, object parent) =>
            context.Wrap(model, () => (DrwPickActionArguments)new DrwPickActionArgumentsClass(context, model, parent));

        private static string SniffMime(byte[] data)        {
            if (data == null || data.Length < 8) return null;
            if (data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47) return "image/png";
            if (data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46) return "image/gif";
            if (data[0] == 0x42 && data[1] == 0x4D) return "image/bmp";
            return null;
        }
    }
}



