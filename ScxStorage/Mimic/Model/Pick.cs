// The pick (context menu) tree of a drawing object: CDrwPickMenu, CDrwPickMenuBase,
// CDrwPickAction, CDrwPickSubMenu, CDrwPickActionArgs and CPropertyData.
//
// The menu is tagged with its own class. An item is a sub-menu when its flag is non-zero and an
// action otherwise; the arguments block of an action follows the action itself.
using System;
using System.Collections.Generic;
using ScxStorage.Mimic.Wire;

namespace ScxStorage.Mimic
{
    /// <summary>Base of the two entries a <see cref="PickMenu"/> can hold.</summary>
    public abstract class PickItem
    {
        /// <summary>
        /// The discriminator byte CDrwPickMenuBase writes before the item: 0 selects
        /// CDrwPickAction, any other value selects CDrwPickSubMenu. It is kept verbatim.
        /// </summary>
        public byte Discriminator { get; set; }

        /// <summary>Item caption.</summary>
        public abstract string Caption { get; set; }

        /// <summary>Writes the item body (the discriminator byte is written by the menu).</summary>
        public abstract void Write(ArchiveWriter writer);
    }

    /// <summary>
    /// CDrwPickAction, store branch:
    ///   WORD version (7..10), DWORD kind, CStringW caption, moniker, moniker,
    ///   DWORD +0xb8, +0xbc, +0xc0, +0xc4, [version > 9] BYTE +0xc8, DWORD +0xcc,
    ///   BYTE flag + CDrwPickActionArgs (+0xa0), BYTE flag + CDrwPickActionArgs (+0xa8),
    ///   [version > 7] CDataTarget.
    /// </summary>
    public sealed class PickAction : PickItem
    {
        public ushort Version { get; set; } = 10;

        /// <summary>Action kind (+0x20); see <see cref="Serck.DrwPickType"/> values.</summary>
        public uint Kind { get; set; }

        public override string Caption { get; set; } = string.Empty;

        public string Moniker1 { get; set; } = string.Empty;

        public string Moniker2 { get; set; } = string.Empty;

        public uint D8 { get; set; }

        public uint DC { get; set; }

        public uint C0 { get; set; }

        public uint C4 { get; set; }

        public byte? C8 { get; set; }

        public uint CC { get; set; }

        /// <summary>Flag byte in front of <see cref="Args1"/> (0 means the pointer is null).</summary>
        public byte Args1Flag { get; set; }

        public PickActionArgs Args1 { get; set; }

        public byte Args2Flag { get; set; }

        public PickActionArgs Args2 { get; set; }

        /// <summary>CDataTarget block, present only for action versions above 7.</summary>
        public AnimationList Animations { get; set; }

        public static PickAction Read(ArchiveReader reader, byte discriminator)
        {
            var action = new PickAction { Discriminator = discriminator, Version = reader.U16("pick action version") };
            if (action.Version < 7 || action.Version > 10)
                throw reader.Fail("CDrwPickAction", "format version " + action.Version +
                    "; expected 7..10 (legacy 1..6 use a different layout)");

            action.Kind = reader.U32("pick action kind");
            action.Caption = reader.WStr("pick action caption");
            action.Moniker1 = reader.Moniker("pick action moniker 1");
            action.Moniker2 = reader.Moniker("pick action moniker 2");
            action.D8 = reader.U32("pick action +0xb8");
            action.DC = reader.U32("pick action +0xbc");
            action.C0 = reader.U32("pick action +0xc0");
            action.C4 = reader.U32("pick action +0xc4");
            if (action.Version > 9) action.C8 = reader.U8("pick action +0xc8");
            action.CC = reader.U32("pick action +0xcc");

            action.Args1 = PickActionArgs.ReadFlagged(reader, out byte flag1);
            action.Args1Flag = flag1;
            action.Args2 = PickActionArgs.ReadFlagged(reader, out byte flag2);
            action.Args2Flag = flag2;

            if (action.Version > 7) action.Animations = AnimationList.Read(reader);
            return action;
        }

        public override void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.U32(Kind);
            writer.WStr(Caption);
            writer.Moniker(Moniker1);
            writer.Moniker(Moniker2);
            writer.U32(D8);
            writer.U32(DC);
            writer.U32(C0);
            writer.U32(C4);
            if (Version > 9) writer.U8(C8.GetValueOrDefault());
            writer.U32(CC);
            PickActionArgs.WriteFlagged(writer, Args1, Args1Flag);
            PickActionArgs.WriteFlagged(writer, Args2, Args2Flag);
            if (Version > 7) (Animations ?? new AnimationList()).Write(writer);
        }

        public override string ToString() => "action '" + Caption + "' kind=" + Kind;
    }

    /// <summary>
    /// CDrwPickSubMenu, store branch:
    /// WORD 1, CStringW caption (+0x18), CDrwPickMenuBase.
    /// </summary>
    public sealed class PickSubMenu : PickItem
    {
        public ushort Version { get; set; } = 1;

        public override string Caption { get; set; } = string.Empty;

        /// <summary>Version WORD of the nested CDrwPickMenuBase block (1).</summary>
        public ushort ItemsVersion { get; set; } = 1;

        public List<PickItem> Items { get; } = new List<PickItem>();

        public static PickSubMenu Read(ArchiveReader reader, byte discriminator)
        {
            var menu = new PickSubMenu
            {
                Discriminator = discriminator,
                Version = reader.U16("pick submenu version"),
            };
            if (menu.Version != 1)
                throw reader.Fail("CDrwPickSubMenu", "unexpected version " + menu.Version + ", expected 1");

            menu.Caption = reader.WStr("pick submenu caption");
            menu.ItemsVersion = reader.U16("pick submenu base version");
            if (menu.ItemsVersion != 1)
                throw reader.Fail("CDrwPickSubMenu", "unexpected menu base version " + menu.ItemsVersion);
            PickMenu.ReadItems(reader, menu.Items, 0);
            return menu;
        }

        public override void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.WStr(Caption);
            writer.U16(ItemsVersion);
            PickMenu.WriteItems(writer, Items);
        }

        public override string ToString() => "submenu '" + Caption + "' (" + Items.Count + ")";
    }

    /// <summary>
    /// CDrwPickMenu: WORD 3, CDrwPickMenuBase, CStringW, BYTE.
    /// This is the menu attached to every CDrwObject (+0x30..+0x78 of CDrwObject).
    /// </summary>
    public sealed class PickMenu
    {
        public ushort Version { get; set; } = 3;

        /// <summary>Version WORD of the CDrwPickMenuBase block (1).</summary>
        public ushort ItemsVersion { get; set; } = 1;

        public List<PickItem> Items { get; } = new List<PickItem>();

        public string Text { get; set; } = string.Empty;

        public byte Flags { get; set; }

        public static PickMenu Read(ArchiveReader reader)
        {
            var menu = new PickMenu { Version = reader.U16("pick menu version") };
            if (menu.Version != 3)
                throw reader.Fail("CDrwPickMenu", "unexpected version " + menu.Version + ", expected 3");

            menu.ItemsVersion = reader.U16("pick menu base version");
            if (menu.ItemsVersion != 1)
                throw reader.Fail("CDrwPickMenu", "unexpected menu base version " + menu.ItemsVersion);
            PickMenu.ReadItems(reader, menu.Items, 0);

            menu.Text = reader.WStr("pick menu text");
            menu.Flags = reader.U8("pick menu byte");
            return menu;
        }

        public void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.U16(ItemsVersion);
            PickMenu.WriteItems(writer, Items);
            writer.WStr(Text);
            writer.U8(Flags);
        }

        /// <summary>Reads the `DWORD count` + entries of a CDrwPickMenuBase block.</summary>
        internal static void ReadItems(ArchiveReader reader, List<PickItem> items, int depth)
        {
            if (depth > 32) throw reader.Fail("pick menu", "nesting too deep");
            uint count = reader.U32("pick item count");
            if (count > 4096) throw reader.Fail("pick menu", "implausible item count " + count);

            for (uint i = 0; i < count; i++)
            {
                byte discriminator = reader.U8("pick item kind");
                items.Add(discriminator != 0
                    ? (PickItem)PickSubMenu.Read(reader, discriminator)
                    : PickAction.Read(reader, discriminator));
            }
        }

        internal static void WriteItems(ArchiveWriter writer, List<PickItem> items)
        {
            writer.U32((uint)items.Count);
            foreach (PickItem item in items)
            {
                writer.U8(item.Discriminator);
                if (item is PickAction action) action.Write(writer);
                else ((PickSubMenu)item).Write(writer);
            }
        }

        public override string ToString() => Items.Count + " menu item(s)";
    }

    /// <summary>
    /// CDrwPickActionArgs, store branch:
    /// WORD 1, CPropertyData, CDataTarget.
    /// </summary>
    public sealed class PickActionArgs
    {
        public ushort Version { get; set; } = 1;

        public PropertyData Properties { get; set; } = new PropertyData();

        public AnimationList Animations { get; set; } = new AnimationList();

        internal static PickActionArgs ReadFlagged(ArchiveReader reader, out byte flag)
        {
            flag = reader.U8("pick action args flag");
            return flag == 0 ? null : Read(reader);
        }

        internal static void WriteFlagged(ArchiveWriter writer, PickActionArgs args, byte flag)
        {
            writer.U8(args == null ? (byte)0 : flag);
            if (args != null) args.Write(writer);
        }

        public static PickActionArgs Read(ArchiveReader reader)
        {
            var args = new PickActionArgs { Version = reader.U16("pick args version") };
            if (args.Version != 1)
                throw reader.Fail("CDrwPickActionArgs", "unexpected version " + args.Version);
            args.Properties = PropertyData.Read(reader);
            args.Animations = AnimationList.Read(reader);
            return args;
        }

        public void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            Properties.Write(writer);
            Animations.Write(writer);
        }
    }

    /// <summary>
    /// CPropertyData, store branch:
    /// WORD 2, DWORD count, count x (CStringW name, DWORD +0x30, WORD +0x36).
    /// </summary>
    public sealed class PropertyData
    {
        public ushort Version { get; set; } = 2;

        public List<PropertyValue> Items { get; } = new List<PropertyValue>();

        public static PropertyData Read(ArchiveReader reader)
        {
            var data = new PropertyData { Version = reader.U16("property data version") };
            if (data.Version != 2)
                throw reader.Fail("CPropertyData", "unexpected version " + data.Version);

            uint count = reader.U32("property data count");
            if (count > 65536) throw reader.Fail("CPropertyData", "implausible property count " + count);
            for (uint i = 0; i < count; i++)
            {
                data.Items.Add(new PropertyValue
                {
                    Name = reader.WStr("property name"),
                    Dword = reader.U32("property dword"),
                    Word = reader.U16("property word"),
                });
            }
            return data;
        }

        public void Write(ArchiveWriter writer)
        {
            writer.U16(Version);
            writer.U32((uint)Items.Count);
            foreach (PropertyValue item in Items)
            {
                writer.WStr(item.Name);
                writer.U32(item.Dword);
                writer.U16(item.Word);
            }
        }
    }

    /// <summary>One CPropertyData entry.</summary>
    public sealed class PropertyValue
    {
        public string Name { get; set; } = string.Empty;

        public uint Dword { get; set; }

        public ushort Word { get; set; }
    }
}


