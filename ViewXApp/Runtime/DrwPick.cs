// Pick menus of the ViewX object model: the context menu tree stored in every drawing object.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using ScxStorage.Mimic;

namespace Serck
{
    /// <summary>Serck DrwPickMenu - the pick tree of one drawing object.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwPickMenuClass : DrwPickMenu
    {
        private readonly ViewXContext _context;
        private readonly PickMenu _model;
        private readonly DrwObject _parent;

        internal DrwPickMenuClass(ViewXContext context, PickMenu model, DrwObject parent)
        {
            _context = context;
            _model = model ?? new PickMenu();
            _parent = parent;
        }

        public DrwObject Parent => _parent;

        public Application Application => _context.Application;

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < _model.Items.Count; i++) yield return this[i];
        }

        public DrwPickItem this[int Idx]
        {
            get
            {
                int index = Convert.ToInt32(Idx, CultureInfo.InvariantCulture);
                if (index < 0 || index >= _model.Items.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "menu index " + index + " is out of range");
                PickItem item = _model.Items[index];
                return ViewXFactory.WrapPick(_context, item, this);
            }
        }

        public int Count => _model.Items.Count;

        public DrwPickAction AddAction(DrwPickType Type, string Name, string Param, int Pos)
        {
            var action = new PickAction
            {
                Discriminator = 0,
                Kind = (uint)Type,
                Caption = Name ?? string.Empty,
                Moniker1 = Param ?? string.Empty,
            };
            int index = Pos < 0 ? _model.Items.Count : Math.Min(Pos, _model.Items.Count);
            _model.Items.Insert(index, action);
            return (DrwPickAction)this[index];
        }

        public DrwPickSubMenu AddMenu(string Name, int Pos)
        {
            var subMenu = new PickSubMenu { Discriminator = 1, Caption = Name ?? string.Empty };
            int index = Pos < 0 ? _model.Items.Count : Math.Min(Pos, _model.Items.Count);
            _model.Items.Insert(index, subMenu);
            return (DrwPickSubMenu)this[index];
        }

        public void Remove(int Pos)
        {
            if (Pos >= 0 && Pos < _model.Items.Count) _model.Items.RemoveAt(Pos);
        }

        public void Clear() => _model.Items.Clear();

        public string Comment
        {
            get => _model.Text;
            set => _model.Text = value ?? string.Empty;
        }
    }

    /// <summary>Serck DrwPickAction - one action entry of a pick menu.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwPickActionClass : DrwPickAction, DrwPickItem
    {
        private readonly ViewXContext _context;
        private readonly PickAction _model;
        private readonly object _parent;

        internal DrwPickActionClass(ViewXContext context, PickAction model, object parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public object Parent => _parent;

        public Application Application => _context.Application;

        public string Param
        {
            get => _model.Moniker1;
            set => _model.Moniker1 = value ?? string.Empty;
        }

        public string Name
        {
            get => _model.Caption;
            set => _model.Caption = value ?? string.Empty;
        }

        public DrwPickType Type
        {
            get => (DrwPickType)(int)_model.Kind;
            set => _model.Kind = (uint)value;
        }

        public string AltParam
        {
            get => _model.Moniker2;
            set => _model.Moniker2 = value ?? string.Empty;
        }

        public DrwPickActionArguments GetArguments() =>
            _model.Args1 == null ? null : ViewXFactory.WrapArguments(_context, _model.Args1, this);

        public DrwPickActionArguments GetAltArguments() =>
            _model.Args2 == null ? null : ViewXFactory.WrapArguments(_context, _model.Args2, this);

        public DrwAnimations Animations => throw new ViewXNotSupportedException("IDrwPickAction.Animations");
    }

    /// <summary>Serck DrwPickSubMenu - a nested menu of a pick menu.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwPickSubMenuClass : DrwPickSubMenu, DrwPickItem
    {
        private readonly ViewXContext _context;
        private readonly PickSubMenu _model;
        private readonly object _parent;

        internal DrwPickSubMenuClass(ViewXContext context, PickSubMenu model, object parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public object Parent => _parent;

        public Application Application => _context.Application;

        public string Name
        {
            get => _model.Caption;
            set => _model.Caption = value ?? string.Empty;
        }

        public DrwPickType Type
        {
            get => DrwPickType.PickMenu;
            set => throw new ViewXNotSupportedException("IDrwPickSubMenu.Type set");
        }

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < _model.Items.Count; i++) yield return this[i];
        }

        public DrwPickItem this[int Idx]
        {
            get
            {
                int index = Convert.ToInt32(Idx, CultureInfo.InvariantCulture);
                if (index < 0 || index >= _model.Items.Count)
                    throw new ArgumentOutOfRangeException(nameof(Idx), "menu index " + index + " is out of range");
                return ViewXFactory.WrapPick(_context, _model.Items[index], this);
            }
        }

        public int Count => _model.Items.Count;

        public DrwPickAction AddAction(DrwPickType Type, string Name, string Param, int Pos)
        {
            var action = new PickAction
            {
                Discriminator = 0,
                Kind = (uint)Type,
                Caption = Name ?? string.Empty,
                Moniker1 = Param ?? string.Empty,
            };
            int index = Pos < 0 ? _model.Items.Count : Math.Min(Pos, _model.Items.Count);
            _model.Items.Insert(index, action);
            return (DrwPickAction)this[index];
        }

        public DrwPickSubMenu AddMenu(string Name, int Pos)
        {
            var subMenu = new PickSubMenu { Discriminator = 1, Caption = Name ?? string.Empty };
            int index = Pos < 0 ? _model.Items.Count : Math.Min(Pos, _model.Items.Count);
            _model.Items.Insert(index, subMenu);
            return (DrwPickSubMenu)this[index];
        }

        public void Remove(int Pos)
        {
            if (Pos >= 0 && Pos < _model.Items.Count) _model.Items.RemoveAt(Pos);
        }

        public void Clear() => _model.Items.Clear();
    }

    /// <summary>Serck DrwPickActionArguments - the CPropertyData arguments of an action.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    public class DrwPickActionArgumentsClass : DrwPickActionArguments
    {
        private readonly ViewXContext _context;
        private readonly PickActionArgs _model;
        private readonly object _parent;

        internal DrwPickActionArgumentsClass(ViewXContext context, PickActionArgs model, object parent)
        {
            _context = context;
            _model = model;
            _parent = parent;
        }

        public int Count => _model.Properties.Items.Count;

        public string get_Name(int Idx)
        {
            if (Idx < 0 || Idx >= _model.Properties.Items.Count)
                throw new ArgumentOutOfRangeException(nameof(Idx), "argument index " + Idx + " is out of range");
            return _model.Properties.Items[Idx].Name;
        }

        public short get_Type(int Idx)
        {
            if (Idx < 0 || Idx >= _model.Properties.Items.Count)
                throw new ArgumentOutOfRangeException(nameof(Idx), "argument index " + Idx + " is out of range");
            return (short)_model.Properties.Items[Idx].Word;
        }

        public DrwAnimations Animations =>
            _context.Wrap(_model.Animations, () => (DrwAnimations)new DrwAnimationsClass(
                _context, _model.Animations, _parent));
    }
}

