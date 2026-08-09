using System.Runtime.InteropServices;

namespace QuickActions.ShellExtension;

internal static class ShellGuids
{
    // This value is also used by Packaging/AppxManifest.xml.
    public const string CommandClsid = "2D7EAA4A-CE9D-4A58-9B49-2D61C85F06C3";
}

internal static class HResults
{
    public const int Ok = 0;
    public const int False = 1;
    public const int NotImplemented = unchecked((int)0x80004001);
    public const int Fail = unchecked((int)0x80004005);
    public const int Pointer = unchecked((int)0x80004003);
    public const int FileNotFound = unchecked((int)0x80070002);
}

[Flags]
public enum ExplorerCommandFlags : uint
{
    Default = 0,
    HasSubCommands = 0x1,
    SeparatorBefore = 0x20,
    SeparatorAfter = 0x40,
    AutoMenuIcons = 0x200
}

public enum ExplorerCommandState : uint
{
    Enabled = 0,
    Disabled = 0x1,
    Hidden = 0x2
}

[ComVisible(true)]
[Guid("A08CE4D0-FA25-44AB-B57C-C7B1C323E0B9")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IExplorerCommand
{
    [PreserveSig]
    int GetTitle(IShellItemArray? items, out IntPtr title);

    [PreserveSig]
    int GetIcon(IShellItemArray? items, out IntPtr icon);

    [PreserveSig]
    int GetToolTip(IShellItemArray? items, out IntPtr toolTip);

    [PreserveSig]
    int GetCanonicalName(out Guid canonicalName);

    [PreserveSig]
    int GetState(
        IShellItemArray? items,
        [MarshalAs(UnmanagedType.Bool)] bool okToBeSlow,
        out ExplorerCommandState state);

    [PreserveSig]
    int Invoke(IShellItemArray? items, IntPtr bindContext);

    [PreserveSig]
    int GetFlags(out ExplorerCommandFlags flags);

    [PreserveSig]
    int EnumSubCommands([MarshalAs(UnmanagedType.Interface)] out IEnumExplorerCommand? commands);
}

[ComVisible(true)]
[Guid("A88826F8-186F-4987-AADE-EA0CEF8FBFE8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IEnumExplorerCommand
{
    // pCommands points to an array of IExplorerCommand*. Explorer normally asks
    // for one item at a time, but the implementation supports larger batches too.
    [PreserveSig]
    int Next(uint count, IntPtr pCommands, IntPtr fetched);

    [PreserveSig]
    int Skip(uint count);

    [PreserveSig]
    int Reset();

    [PreserveSig]
    int Clone([MarshalAs(UnmanagedType.Interface)] out IEnumExplorerCommand clone);
}

[ComImport]
[Guid("B63EA76D-1F85-456F-A19C-48159EFA858B")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IShellItemArray
{
    [PreserveSig]
    int BindToHandler(IntPtr bindContext, in Guid handlerId, in Guid interfaceId, out IntPtr result);

    [PreserveSig]
    int GetPropertyStore(int flags, in Guid interfaceId, out IntPtr result);

    [PreserveSig]
    int GetPropertyDescriptionList(IntPtr keyType, in Guid interfaceId, out IntPtr result);

    [PreserveSig]
    int GetAttributes(uint attributeFlags, uint mask, out uint attributes);

    [PreserveSig]
    int GetCount(out uint count);

    [PreserveSig]
    int GetItemAt(uint index, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [PreserveSig]
    int EnumItems(out IntPtr enumerator);
}

[ComImport]
[Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IShellItem
{
    [PreserveSig]
    int BindToHandler(IntPtr bindContext, in Guid handlerId, in Guid interfaceId, out IntPtr result);

    [PreserveSig]
    int GetParent([MarshalAs(UnmanagedType.Interface)] out IShellItem parent);

    [PreserveSig]
    int GetDisplayName(uint displayNameType, out IntPtr name);

    [PreserveSig]
    int GetAttributes(uint mask, out uint attributes);

    [PreserveSig]
    int Compare(IShellItem other, uint hint, out int order);
}
