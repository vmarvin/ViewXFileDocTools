// IMimicDoc: the document object of the ViewX object model, its layers, parameters and views.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.IO;
using ScxStorage.Mimic;
using ScxStorage.Storage;

namespace Serck
{
    /// <summary>
    /// Serck Mimic - a file document that exposes the drawing tree. Declares the coclass
    /// interfaces FileDoc and ServerDoc as well, because the COM library lets callers cast a
    /// document to either of them.
    /// </summary>
    [Guid("EEAD1004-0777-11D2-AF05-0000E82E7A14")]
    [ProgId("Serck.ViewXMimic")]
    [ClassInterface(ClassInterfaceType.None)]
    public class MimicClass : Mimic, FileDoc, ServerDoc
    {
        private readonly ViewXContext _context;
        private readonly MimicFile _file;
        private readonly string _fullName;
        private DrwLayersClass _layers;
        private DrwParametersClass _parameters;
        private DrwViewsClass _views;

        internal MimicClass(ViewXContext context, MimicFile file, string fullName)
        {
            _context = context;
            _file = file;
            _fullName = fullName;
        }

        internal ViewXContext Context => _context;

        internal MimicFile File => _file;

        internal MimicDocument Document => _file.Document;

        public ViewXDocs Parent => _context.Application.ViewXDocs;

        public Application Application => _context.Application;

        public string Name
        {
            get
            {
                if (!string.IsNullOrEmpty(_fullName))
                {
                    int dot = _fullName.LastIndexOf('.');
                    return dot >= 0 ? _fullName.Substring(dot + 1) : _fullName;
                }
                return _file.SavedPath == null ? "Mimic" : System.IO.Path.GetFileNameWithoutExtension(_file.SavedPath);
            }
        }

        public void Close()
        {
            _context.Application.ViewXDocs.Documents.Remove(this);
        }

        public WndState WindowState { get; set; } = WndState.WndNormal;

        public string Moniker =>
            string.IsNullOrEmpty(_fullName) ? "SCX:///Local/CMimic/" + Name : "SCX:///Local/CMimic/" + _fullName;

        public string FullName =>
            !string.IsNullOrEmpty(_fullName) ? _fullName : (_file.SavedPath ?? Name);

        public string Path
        {
            get
            {
                string full = FullName;
                int dot = full.LastIndexOf('.');
                return dot >= 0 ? full.Substring(0, dot) : full;
            }
        }

        public string ServerSystem => "Local";

        public int ServerId => 0;

        public void Save() => _file.Save();

        public void SaveAs(string FileName) => _file.Save(FileName);

        public void SaveCopyAs(string FileName) => _file.Save(FileName);

        public DrwLayers Layers => _layers ?? (_layers = new DrwLayersClass(_context, this));

        public DrwGroup ActiveLayer
        {
            get => Layers.Count > 0 ? Layers[0] : null;
            set => throw new ViewXNotSupportedException("IMimicDoc.ActiveLayer set");
        }

        public DrwParameters EditParameters => _parameters ?? (_parameters = new DrwParametersClass(_context, this));

        public DrwViews Views => _views ?? (_views = new DrwViewsClass(_context, this));

        public string Script
        {
            get => Document.Script == null ? string.Empty : Document.Script.Text;
            set
            {
                if (Document.Script == null)
                    Document.Script = new ScriptConfiguration { Engine = Guid.Empty };
                Document.Script.Text = value ?? string.Empty;
            }
        }

        public string ScriptLanguage
        {
            get => "JScript";
            set => throw new ViewXNotSupportedException("IMimicDoc.ScriptLanguage set");
        }

        public string ImportDXFError => string.Empty;

        public int X => 0;

        public int Y => 0;

        public int W
        {
            get
            {
                int width = 0;
                for (int i = 0; i < Layers.Count; i++)
                {
                    DrwGroup layer = Layers[i];
                    width = Math.Max(width, layer.X2);
                }
                return width;
            }
        }

        public int H
        {
            get
            {
                int height = 0;
                for (int i = 0; i < Layers.Count; i++)
                {
                    DrwGroup layer = Layers[i];
                    height = Math.Max(height, layer.Y2);
                }
                return height;
            }
        }

        // Not implemented: editing and view state. The document model is a file reader here.
        public int BackColour
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.BackColour");
            set => throw new ViewXNotSupportedException("IMimicDoc.BackColour");
        }

        public bool GridEnabled
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.GridEnabled");
            set => throw new ViewXNotSupportedException("IMimicDoc.GridEnabled");
        }

        public bool GridVisible
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.GridVisible");
            set => throw new ViewXNotSupportedException("IMimicDoc.GridVisible");
        }

        public int GridX
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.GridX");
            set => throw new ViewXNotSupportedException("IMimicDoc.GridX");
        }

        public int GridY
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.GridY");
            set => throw new ViewXNotSupportedException("IMimicDoc.GridY");
        }

        public bool RulerVisible
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.RulerVisible");
            set => throw new ViewXNotSupportedException("IMimicDoc.RulerVisible");
        }

        public string NamedView
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.NamedView");
            set => throw new ViewXNotSupportedException("IMimicDoc.NamedView");
        }

        public int MinZoom
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.MinZoom");
            set => throw new ViewXNotSupportedException("IMimicDoc.MinZoom");
        }

        public int MaxZoom
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.MaxZoom");
            set => throw new ViewXNotSupportedException("IMimicDoc.MaxZoom");
        }

        public int Width
        {
            get => W;
            set => throw new ViewXNotSupportedException("IMimicDoc.Width set");
        }

        public int Height
        {
            get => H;
            set => throw new ViewXNotSupportedException("IMimicDoc.Height set");
        }

        public bool ZoomEnabled
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.ZoomEnabled");
            set => throw new ViewXNotSupportedException("IMimicDoc.ZoomEnabled");
        }

        public bool ScriptEnabled
        {
            get => Document.Script != null;
            set => throw new ViewXNotSupportedException("IMimicDoc.ScriptEnabled set");
        }

        public bool AntiAlias
        {
            get => throw new ViewXNotSupportedException("IMimicDoc.AntiAlias");
            set => throw new ViewXNotSupportedException("IMimicDoc.AntiAlias");
        }

        public void DeleteSelected() => throw new ViewXNotSupportedException("IMimicDoc.DeleteSelected");

        public void Cut() => throw new ViewXNotSupportedException("IMimicDoc.Cut");

        public void Copy() => throw new ViewXNotSupportedException("IMimicDoc.Copy");

        public void Paste() => throw new ViewXNotSupportedException("IMimicDoc.Paste");

        public void PasteAt(int X, int Y) => throw new ViewXNotSupportedException("IMimicDoc.PasteAt");

        public void PasteSpecial(int Format) => throw new ViewXNotSupportedException("IMimicDoc.PasteSpecial");

        public void SetView(int X, int Y, int W, int H) => throw new ViewXNotSupportedException("IMimicDoc.SetView");

        public void ImportDXF(string FileName) => throw new ViewXNotSupportedException("IMimicDoc.ImportDXF");

        public override string ToString() => "Mimic '" + Name + "'";
    }

    /// <summary>IDrwLayers: the ordered layers of the document.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwLayersClass : DrwLayers
    {
        private readonly ViewXContext _context;
        private readonly MimicClass _document;

        internal DrwLayersClass(ViewXContext context, MimicClass document)
        {
            _context = context;
            _document = document;
        }

        private IList<DrawGroup> Model => _document.Document.Image.Layers;

        public Mimic Parent => _document;

        public Application Application => _context.Application;

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < Model.Count; i++) yield return this[i];
        }

        public DrwGroup this[object Idx]
        {
            get
            {
                int index = Convert.ToInt32(Idx, CultureInfo.InvariantCulture);
                if (index < 0 || index >= Model.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "layer index " + index + " is out of range");
                DrawGroup layer = Model[index];
                return _context.Wrap(layer, () => (DrwGroup)new DrwGroupClass(_context, layer, _document));
            }
        }

        public int Count => Model.Count;

        public DrwGroup Add(string Name)
        {
            var layer = new DrawGroup
            {
                Type = ScxStorage.Mimic.DrwType.DrwGroup,
                Header = new LayerHeader { Name = Name ?? string.Empty },
                ImageActive = 0,
            };
            Model.Add(layer);
            return this[Model.Count - 1];
        }

        public void Remove(string Name)
        {
            for (int i = 0; i < Model.Count; i++)
            {
                if (!string.Equals(Model[i].Header?.Name, Name, StringComparison.OrdinalIgnoreCase)) continue;
                Model.RemoveAt(i);
                return;
            }
        }

        public void Move(string Name, DrwLayerMove Position)
        {
            int index = -1;
            for (int i = 0; i < Model.Count; i++)
                if (string.Equals(Model[i].Header?.Name, Name, StringComparison.OrdinalIgnoreCase)) index = i;
            if (index < 0) return;

            DrawGroup layer = Model[index];
            Model.RemoveAt(index);
            switch (Position)
            {
                case DrwLayerMove.LayerMoveUp:
                    Model.Insert(Math.Min(index + 1, Model.Count), layer);
                    break;
                case DrwLayerMove.LayerMoveDown:
                    Model.Insert(Math.Max(index - 1, 0), layer);
                    break;
                case DrwLayerMove.LayerMoveTop:
                    Model.Add(layer);
                    break;
                default:
                    Model.Insert(0, layer);
                    break;
            }
        }

        public override string ToString() => "Layers(" + Model.Count + ")";
    }

    /// <summary>IDrwParameters: the dynamic parameter table of the document.</summary>
    public class DrwParametersClass : DrwParameters
    {
        private readonly ViewXContext _context;
        private readonly MimicClass _document;

        internal DrwParametersClass(ViewXContext context, MimicClass document)
        {
            _context = context;
            _document = document;
        }

        private List<Parameter> Model => _document.Document.Parameters.Items;

        public Mimic Parent => _document;

        public Application Application => _context.Application;

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < Model.Count; i++) yield return this[i];
        }

        public DrwParameter this[object Idx]
        {
            get
            {
                int index = Convert.ToInt32(Idx, CultureInfo.InvariantCulture);
                if (index < 0 || index >= Model.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "parameter index " + index + " is out of range");
                Parameter parameter = Model[index];
                return _context.Wrap(parameter, () => (DrwParameter)new DrwParameterClass(_context, parameter, this));
            }
        }

        public int Count => Model.Count;

        public DrwParameter Add(string Name, string Parent, bool IsGroup, string Hint, object Default)
        {
            var parameter = new Parameter
            {
                Name = Name ?? string.Empty,
                Guid = Guid.NewGuid(),
                Value = Variant.Empty,
                ParentId = 0xFFFFFFFF,
            };
            Model.Add(parameter);
            return this[Model.Count - 1];
        }

        public void Remove(string Name)
        {
            for (int i = 0; i < Model.Count; i++)
                if (string.Equals(Model[i].Name, Name, StringComparison.OrdinalIgnoreCase))
                {
                    Model.RemoveAt(i);
                    return;
                }
        }
    }

    /// <summary>IDrwParameter: one entry of the parameter table.</summary>
    public class DrwParameterClass : DrwParameter
    {
        private readonly ViewXContext _context;
        private readonly Parameter _model;
        private readonly DrwParametersClass _parent;

        internal DrwParameterClass(ViewXContext context, Parameter model, DrwParametersClass parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public DrwParameters Parent => _parent;

        public Application Application => _context.Application;

        public string Name
        {
            get => _model.Name;
            set => _model.Name = value ?? string.Empty;
        }

        public bool Group => _model.HasChildren != 0;

        public string Hint
        {
            get => string.Empty;
            set => throw new ViewXNotSupportedException("IDrwParameter.Hint set");
        }

        public object Default
        {
            get => _model.Value.Value;
            set => _model.Value = Variant.FromValue((ushort)0x0003, value);
        }
    }

    /// <summary>IDrwViews: the named views of the document.</summary>
    public class DrwViewsClass : DrwViews
    {
        private readonly ViewXContext _context;
        private readonly MimicClass _document;
        private readonly List<DrwViewClass> _items = new List<DrwViewClass>();

        internal DrwViewsClass(ViewXContext context, MimicClass document)
        {
            _context = context;
            _document = document;
        }

        public Mimic Parent => _document;

        public Application Application => _context.Application;

        public IEnumerator GetEnumerator() => _items.GetEnumerator();

        public DrwView this[object Idx]
        {
            get
            {
                int index = Convert.ToInt32(Idx, CultureInfo.InvariantCulture);
                if (index < 0 || index >= _items.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "view index " + index + " is out of range");
                return _items[index];
            }
        }

        public int Count => _items.Count;

        public DrwView Add(string Name, int X, int Y, int W, int H)
        {
            var view = new DrwViewClass(_context, this) { Name = Name, X = X, Y = Y, W = W, H = H };
            _items.Add(view);
            return view;
        }

        public void Remove(string Name)
        {
            for (int i = 0; i < _items.Count; i++)
                if (string.Equals(_items[i].Name, Name, StringComparison.OrdinalIgnoreCase))
                {
                    _items.RemoveAt(i);
                    return;
                }
        }
    }

    /// <summary>IDrwView: one named view.</summary>
    public class DrwViewClass : DrwView
    {
        private readonly ViewXContext _context;
        private readonly DrwViewsClass _parent;

        internal DrwViewClass(ViewXContext context, DrwViewsClass parent)
        {
            _context = context;
            _parent = parent;
        }

        public DrwViews Parent => _parent;

        public Application Application => _context.Application;

        public string Name { get; set; } = string.Empty;

        public int X { get; set; }

        public int Y { get; set; }

        public int W { get; set; }

        public int H { get; set; }

        public bool Default { get; set; }
    }
}


