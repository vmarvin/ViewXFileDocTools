// The sub-objects of a drawing object: pens, brushes, fonts, paths, points, segments, figures,
// animation lists and pick menus.
//
// Only the members whose value is actually present in the stored document are backed by the
// model; everything else throws ViewXNotSupportedException, so a ported application fails at the
// exact member it uses instead of silently returning a default.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using ScxStorage.Mimic;

namespace Serck
{
    /// <summary>IDrwPoint: one point of a path or a segment.</summary>
    public class DrwPointClass : DrwPoint
    {
        internal readonly MimicPoint Model;

        internal DrwPointClass(MimicPoint model)
        {
            Model = model;
        }

        public int X
        {
            get => Model.X;
            set => Model.X = value;
        }

        public int Y
        {
            get => Model.Y;
            set => Model.Y = value;
        }

        public override string ToString() => "(" + Model.X + "," + Model.Y + ")";
    }

    /// <summary>IDrwPath: the CDrwPath of a drawing object.</summary>
    public class DrwPathClass : DrwPath
    {
        private readonly ViewXContext _context;
        private readonly DrawObject _model;
        private readonly DrwObject _parent;

        internal DrwPathClass(ViewXContext context, DrawObject model, DrwObject parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public DrwObject Parent => _parent;

        public Application Application => _context.Application;

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < _model.Path.Count; i++) yield return this[i];
        }

        public DrwPoint this[int Idx]
        {
            get
            {
                if (Idx < 0 || Idx >= _model.Path.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "point index " + Idx + " is out of range");
                PathPoint point = _model.Path[Idx];
                return new DrwPointClass(new MimicPoint { X = point.X, Y = point.Y });
            }
        }

        public int Count => _model.Path.Count;

        public DrwPoint Add(int Idx, int X, int Y)
        {
            var point = new PathPoint { X = X, Y = Y };
            int index = Idx < 0 ? 0 : (Idx > _model.Path.Count ? _model.Path.Count : Idx);
            _model.Path.Insert(index, point);
            return new DrwPointClass(new MimicPoint { X = point.X, Y = point.Y });
        }

        public void Remove(int Idx)
        {
            if (Idx >= 0 && Idx < _model.Path.Count) _model.Path.RemoveAt(Idx);
        }

        public void Clear() => _model.Path.Clear();
    }

    /// <summary>IDrwSegment: one CDrwSegment of a figure.</summary>
    public class DrwSegmentClass : DrwSegment
    {
        private readonly ViewXContext _context;
        private readonly MimicSegment _model;
        private readonly DrwSegments _parent;

        internal DrwSegmentClass(ViewXContext context, MimicSegment model, DrwSegments parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public DrwSegments Parent => _parent;

        public Application Application => _context.Application;

        public int PointCount => _model.Points.Count;

        public DrwPoint get_Point(int Idx)
        {
            if (Idx < 0 || Idx >= _model.Points.Count)
                throw new ArgumentOutOfRangeException(nameof(Idx), "point index " + Idx + " is out of range");
            return new DrwPointClass(_model.Points[Idx]);
        }

        public DrwSegmentStyle Style
        {
            get => (DrwSegmentStyle)_model.Style;
            set => _model.Style = (int)value;
        }

        public DrwSegment Split() => throw new ViewXNotSupportedException("IDrwSegment.Split");

        public void Curve1() => throw new ViewXNotSupportedException("IDrwSegment.Curve1");

        public void Curve2() => throw new ViewXNotSupportedException("IDrwSegment.Curve2");

        public void Straighten() => throw new ViewXNotSupportedException("IDrwSegment.Straighten");

        public void Delete()
        {
            var parent = _parent as DrwSegmentsClass;
            parent?.RemoveSegment(_model);
        }
    }

    /// <summary>IDrwSegments: the segments of one figure.</summary>
    public class DrwSegmentsClass : DrwSegments
    {
        private readonly ViewXContext _context;
        private readonly List<MimicSegment> _model;
        private readonly DrwFigure _parent;

        internal DrwSegmentsClass(ViewXContext context, List<MimicSegment> model, DrwFigure parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public DrwFigure Parent => _parent;

        public Application Application => _context.Application;

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < _model.Count; i++) yield return this[i];
        }

        public DrwSegment this[int Idx]
        {
            get
            {
                if (Idx < 0 || Idx >= _model.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "segment index " + Idx + " is out of range");
                MimicSegment segment = _model[Idx];
                return new DrwSegmentClass(_context, segment, this);
            }
        }

        public int Count => _model.Count;

        internal void RemoveSegment(MimicSegment segment) => _model.Remove(segment);
    }

    /// <summary>IDrwFigures: the sub-paths of a polyline (the segment groups of the stream).</summary>
    public class DrwFiguresClass : DrwFigures
    {
        private readonly ViewXContext _context;
        private readonly DrawPolyline _model;
        private readonly DrwPolyline _parent;

        internal DrwFiguresClass(ViewXContext context, DrawPolyline model, DrwPolyline parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public DrwPolyline Parent => _parent;

        public Application Application => _context.Application;

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < _model.Groups.Count; i++) yield return this[i];
        }

        public DrwFigure this[int Idx]
        {
            get
            {
                if (Idx < 0 || Idx >= _model.Groups.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "figure index " + Idx + " is out of range");
                return new DrwFigureClass(_context, _model.Groups[Idx], this);
            }
        }

        public int Count => _model.Groups.Count;

        internal void RemoveFigure(SegmentGroup group) => _model.Groups.Remove(group);

        public DrwFigure Add()
        {
            var group = new SegmentGroup();
            _model.Groups.Add(group);
            return new DrwFigureClass(_context, group, this);
        }
    }

    /// <summary>IDrwFigure: one sub-path of a polyline.</summary>
    public class DrwFigureClass : DrwFigure
    {
        private readonly ViewXContext _context;
        private readonly SegmentGroup _model;
        private readonly DrwFigures _parent;
        private DrwSegmentsClass _segments;

        internal DrwFigureClass(ViewXContext context, SegmentGroup model, DrwFigures parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public DrwFigures Parent => _parent;

        public Application Application => _context.Application;

        public DrwSegments Segments => _segments ?? (_segments = new DrwSegmentsClass(_context, _model.Segments, this));

        public void AppendLineSegment(DrwSegmentStyle Style, int X, int Y)
        {
            var segment = new MimicSegment();
            segment.Style = (int)Style;
            segment.Points.Add(new MimicPoint(X, Y));
            _model.Segments.Add(segment);
        }

        public void AppendCurve2Segment(DrwSegmentStyle Style, int X1, int Y1, int X2, int Y2)
        {
            var segment = new MimicSegment();
            segment.Style = (int)Style;
            segment.Points.Add(new MimicPoint(X1, Y1));
            segment.Points.Add(new MimicPoint(X2, Y2));
            _model.Segments.Add(segment);
        }

        public void AppendCurve3Segment(DrwSegmentStyle Style, int X1, int Y1, int X2, int Y2, int X3, int Y3)
        {
            var segment = new MimicSegment();
            segment.Style = (int)Style;
            segment.Points.Add(new MimicPoint(X1, Y1));
            segment.Points.Add(new MimicPoint(X2, Y2));
            segment.Points.Add(new MimicPoint(X3, Y3));
            _model.Segments.Add(segment);
        }

        public void Delete()
        {
            var parent = _parent as DrwFiguresClass;
            parent?.RemoveFigure(_model);
        }
    }

    /// <summary>IDrwAnimations: the CDataTarget animation list of an object.</summary>
    public class DrwAnimationsClass : DrwAnimations
    {
        private readonly ViewXContext _context;
        private readonly AnimationList _model;
        private readonly object _parent;

        internal DrwAnimationsClass(ViewXContext context, AnimationList model, object parent)
        {
            _context = context;
            _model = model ?? new AnimationList();
            _parent = parent;
        }

        public object Parent => _parent;

        public Application Application => _context.Application;

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < _model.Items.Count; i++) yield return this[i];
        }

        public DrwAnimation this[object Idx]
        {
            get
            {
                int index = Convert.ToInt32(Idx, CultureInfo.InvariantCulture);
                if (index < 0 || index >= _model.Items.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "animation index " + index + " is out of range");
                Animation animation = _model.Items[index];
                return _context.Wrap(animation, () => (DrwAnimation)new DrwAnimationClass(_context, animation, this));
            }
        }

        public int Count => _model.Items.Count;

        public DrwAnimation Add(string Property, string Expr, object Fast) =>
            throw new ViewXNotSupportedException("IDrwAnimations.Add");

        public DrwAnimation AddTag(string Property, string System, string Tag, object Fast) =>
            throw new ViewXNotSupportedException("IDrwAnimations.AddTag");

        public void Remove(string Property) => throw new ViewXNotSupportedException("IDrwAnimations.Remove");

        public DrwAnimation AddHover(string Property, string Expr) =>
            throw new ViewXNotSupportedException("IDrwAnimations.AddHover");
    }

    /// <summary>IDrwAnimation: one animation entry.</summary>
    public class DrwAnimationClass : DrwAnimation
    {
        private readonly ViewXContext _context;
        private readonly Animation _model;
        private readonly DrwAnimations _parent;

        internal DrwAnimationClass(ViewXContext context, Animation model, DrwAnimations parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public object Parent => _parent;

        public Application Application => _context.Application;

        public string Property => _model.Name;

        public string Expression
        {
            get => throw new ViewXNotSupportedException("IDrwAnimation.Expression");
            set => throw new ViewXNotSupportedException("IDrwAnimation.Expression");
        }

        public bool Hover => false;

        public bool FastUpdates
        {
            get => throw new ViewXNotSupportedException("IDrwAnimation.FastUpdates");
            set => throw new ViewXNotSupportedException("IDrwAnimation.FastUpdates");
        }

        public bool Valid => throw new ViewXNotSupportedException("IDrwAnimation.Valid");
    }

    /// <summary>IDrwPen: the CDrwPenInfo of an object.</summary>
    public class DrwPenClass : DrwPen
    {
        private readonly ViewXContext _context;
        private readonly PenInfo _model;
        private readonly DrwObject _parent;

        internal DrwPenClass(ViewXContext context, PenInfo model, DrwObject parent)
        {
            _context = context;
            _model = model ?? new PenInfo();
            _parent = parent;
        }

        internal PenInfo Model => _model;

        public DrwObject Parent => _parent;

        public Application Application => _context.Application;

        public DrwPenType Type
        {
            get => (DrwPenType)(_model.B28 == 0 ? 0 : 1);
            set => throw new ViewXNotSupportedException("IDrwPen.Type set");
        }

        public int Colour
        {
            get => unchecked((int)_model.D2C);
            set => _model.D2C = unchecked((uint)value);
        }

        public int Alpha
        {
            get => _model.B19;
            set => _model.B19 = (byte)value;
        }

        public bool Blink
        {
            get => _model.B58 != 0;
            set => _model.B58 = (byte)(value ? 1 : 0);
        }

        public double Width
        {
            get => _model.F50;
            set => _model.F50 = (float)value;
        }

        public DrwLineStyle LineStyle
        {
            get => throw new ViewXNotSupportedException("IDrwPen.LineStyle");
            set => throw new ViewXNotSupportedException("IDrwPen.LineStyle");
        }

        public DrwDashStyle DashStyle
        {
            get => throw new ViewXNotSupportedException("IDrwPen.DashStyle");
            set => throw new ViewXNotSupportedException("IDrwPen.DashStyle");
        }

        public DrwJoinStyle JoinStyle
        {
            get => throw new ViewXNotSupportedException("IDrwPen.JoinStyle");
            set => throw new ViewXNotSupportedException("IDrwPen.JoinStyle");
        }

        public DrwDashCap DashCap
        {
            get => throw new ViewXNotSupportedException("IDrwPen.DashCap");
            set => throw new ViewXNotSupportedException("IDrwPen.DashCap");
        }

        public DrwLineCap StartCap
        {
            get => throw new ViewXNotSupportedException("IDrwPen.StartCap");
            set => throw new ViewXNotSupportedException("IDrwPen.StartCap");
        }

        public DrwLineCap EndCap
        {
            get => throw new ViewXNotSupportedException("IDrwPen.EndCap");
            set => throw new ViewXNotSupportedException("IDrwPen.EndCap");
        }

        public int StartCapSize
        {
            get => throw new ViewXNotSupportedException("IDrwPen.StartCapSize");
            set => throw new ViewXNotSupportedException("IDrwPen.StartCapSize");
        }

        public int EndCapSize
        {
            get => throw new ViewXNotSupportedException("IDrwPen.EndCapSize");
            set => throw new ViewXNotSupportedException("IDrwPen.EndCapSize");
        }

        public int FlashColour
        {
            get => throw new ViewXNotSupportedException("IDrwPen.FlashColour");
            set => throw new ViewXNotSupportedException("IDrwPen.FlashColour");
        }

        public int FlashAlpha
        {
            get => throw new ViewXNotSupportedException("IDrwPen.FlashAlpha");
            set => throw new ViewXNotSupportedException("IDrwPen.FlashAlpha");
        }

        public DrwFlashMode FlashMode
        {
            get => throw new ViewXNotSupportedException("IDrwPen.FlashMode");
            set => throw new ViewXNotSupportedException("IDrwPen.FlashMode");
        }

        public int FlashOffset
        {
            get => throw new ViewXNotSupportedException("IDrwPen.FlashOffset");
            set => throw new ViewXNotSupportedException("IDrwPen.FlashOffset");
        }

        public float MitreLimit
        {
            get => throw new ViewXNotSupportedException("IDrwPen.MitreLimit");
            set => throw new ViewXNotSupportedException("IDrwPen.MitreLimit");
        }
    }

    /// <summary>IDrwBrush: the CDrwBrushInfo of an object.</summary>
    public class DrwBrushClass : DrwBrush
    {
        private readonly ViewXContext _context;
        private readonly BrushInfo _model;
        private readonly DrwObject _parent;

        internal DrwBrushClass(ViewXContext context, BrushInfo model, DrwObject parent)
        {
            _context = context;
            _model = model ?? new BrushInfo();
            _parent = parent;
        }

        internal BrushInfo Model => _model;

        public DrwObject Parent => _parent;

        public Application Application => _context.Application;

        public DrwBrushType Type
        {
            get => (DrwBrushType)_model.Style;
            set => throw new ViewXNotSupportedException("IDrwBrush.Type set");
        }

        public int FillColour
        {
            get => unchecked((int)_model.D2C);
            set => _model.D2C = unchecked((uint)value);
        }

        public int FillAlpha
        {
            get => _model.B19;
            set => _model.B19 = (byte)value;
        }

        public int GradColour
        {
            get => unchecked((int)_model.D4C);
            set => _model.D4C = unchecked((uint)value);
        }

        public int GradAlpha
        {
            get => _model.B6C;
            set => _model.B6C = (byte)value;
        }

        public bool Blink
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.Blink");
            set => throw new ViewXNotSupportedException("IDrwBrush.Blink");
        }

        public DrwHatchStyle Hatch
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.Hatch");
            set => throw new ViewXNotSupportedException("IDrwBrush.Hatch");
        }

        public int GradAngle
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.GradAngle");
            set => throw new ViewXNotSupportedException("IDrwBrush.GradAngle");
        }

        public int GradXPos
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.GradXPos");
            set => throw new ViewXNotSupportedException("IDrwBrush.GradXPos");
        }

        public int GradYPos
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.GradYPos");
            set => throw new ViewXNotSupportedException("IDrwBrush.GradYPos");
        }

        public int FlashFillColour
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.FlashFillColour");
            set => throw new ViewXNotSupportedException("IDrwBrush.FlashFillColour");
        }

        public int FlashFillAlpha
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.FlashFillAlpha");
            set => throw new ViewXNotSupportedException("IDrwBrush.FlashFillAlpha");
        }

        public int FlashGradColour
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.FlashGradColour");
            set => throw new ViewXNotSupportedException("IDrwBrush.FlashGradColour");
        }

        public int FlashGradAlpha
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.FlashGradAlpha");
            set => throw new ViewXNotSupportedException("IDrwBrush.FlashGradAlpha");
        }

        public DrwFlashMode FlashMode
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.FlashMode");
            set => throw new ViewXNotSupportedException("IDrwBrush.FlashMode");
        }

        public int FlashOffset
        {
            get => throw new ViewXNotSupportedException("IDrwBrush.FlashOffset");
            set => throw new ViewXNotSupportedException("IDrwBrush.FlashOffset");
        }
    }

    /// <summary>IDrwFont: the CDrwFontInfo of an object.</summary>
    public class DrwFontClass : DrwFont
    {
        private readonly ViewXContext _context;
        private readonly FontInfo _model;
        private readonly DrwObject _parent;

        internal DrwFontClass(ViewXContext context, FontInfo model, DrwObject parent)
        {
            _context = context;
            _model = model ?? new FontInfo();
            _parent = parent;
        }

        public DrwObject Parent => _parent;

        public Application Application => _context.Application;

        public string Family
        {
            get => _model.Family;
            set => _model.Family = value ?? string.Empty;
        }

        public double Height
        {
            get => _model.Size;
            set => _model.Size = (float)value;
        }

        public int Style
        {
            get => _model.Style;
            set => _model.Style = value;
        }

        public DrwTextAlignment HorzAlignment
        {
            get => throw new ViewXNotSupportedException("IDrwFont.HorzAlignment");
            set => throw new ViewXNotSupportedException("IDrwFont.HorzAlignment");
        }

        public DrwTextAlignment VertAlignment
        {
            get => throw new ViewXNotSupportedException("IDrwFont.VertAlignment");
            set => throw new ViewXNotSupportedException("IDrwFont.VertAlignment");
        }

        public DrwTextOrientation Orientation
        {
            get => throw new ViewXNotSupportedException("IDrwFont.Orientation");
            set => throw new ViewXNotSupportedException("IDrwFont.Orientation");
        }
    }

    /// <summary>IDrwPipeBrush: the CDrwPipeBrush fill of a pipe.</summary>
    public class DrwPipeBrushClass : DrwPipeBrush
    {
        private readonly ViewXContext _context;
        private readonly PipeBrushInfo _model;
        private readonly DrwObject _parent;

        internal DrwPipeBrushClass(ViewXContext context, PipeBrushInfo model, DrwObject parent)
        {
            _context = context;
            _model = model ?? new PipeBrushInfo();
            _parent = parent;
        }

        public DrwObject Parent => _parent;

        public Application Application => _context.Application;

        public int FillColour
        {
            get => unchecked((int)_model.D28);
            set => _model.D28 = unchecked((uint)value);
        }

        public int FillAlpha
        {
            get => _model.B19;
            set => _model.B19 = (byte)value;
        }

        public int GradColour
        {
            get => unchecked((int)_model.D48);
            set => _model.D48 = unchecked((uint)value);
        }

        public int GradAlpha
        {
            get => throw new ViewXNotSupportedException("IDrwPipeBrush.GradAlpha");
            set => throw new ViewXNotSupportedException("IDrwPipeBrush.GradAlpha");
        }

        public bool Blink
        {
            get => throw new ViewXNotSupportedException("IDrwPipeBrush.Blink");
            set => throw new ViewXNotSupportedException("IDrwPipeBrush.Blink");
        }

        public int FlashFillColour
        {
            get => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashFillColour");
            set => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashFillColour");
        }

        public int FlashFillAlpha
        {
            get => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashFillAlpha");
            set => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashFillAlpha");
        }

        public int FlashGradColour
        {
            get => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashGradColour");
            set => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashGradColour");
        }

        public int FlashGradAlpha
        {
            get => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashGradAlpha");
            set => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashGradAlpha");
        }

        public DrwFlashMode FlashMode
        {
            get => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashMode");
            set => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashMode");
        }

        public int FlashOffset
        {
            get => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashOffset");
            set => throw new ViewXNotSupportedException("IDrwPipeBrush.FlashOffset");
        }
    }
}

