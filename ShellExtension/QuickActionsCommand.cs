using System.Diagnostics;
using System.Runtime.InteropServices;

namespace QuickActions.ShellExtension;

[ComVisible(true)]
[Guid(ShellGuids.CommandClsid)]
[ProgId("QuickActions.ExplorerCommand")]
[ClassInterface(ClassInterfaceType.None)]
public sealed class QuickActionsCommand : IExplorerCommand
{
    private readonly MenuDefinition _menu = MenuConfigLoader.Load();

    public int GetTitle(IShellItemArray? items, out IntPtr title)
        => ReturnString(_menu.Title, out title);

    public int GetIcon(IShellItemArray? items, out IntPtr icon)
        => ReturnString(_menu.Icon, out icon);

    public int GetToolTip(IShellItemArray? items, out IntPtr toolTip)
        => ReturnString(_menu.Title, out toolTip);

    public int GetCanonicalName(out Guid canonicalName)
    {
        canonicalName = Guid.Parse(ShellGuids.CommandClsid);
        return HResults.Ok;
    }

    public int GetState(IShellItemArray? items, bool okToBeSlow, out ExplorerCommandState state)
    {
        state = _menu.Entries.Count == 0 ? ExplorerCommandState.Hidden : ExplorerCommandState.Enabled;
        return HResults.Ok;
    }

    public int Invoke(IShellItemArray? items, IntPtr bindContext) => HResults.NotImplemented;

    public int GetFlags(out ExplorerCommandFlags flags)
    {
        flags = ExplorerCommandFlags.HasSubCommands | ExplorerCommandFlags.AutoMenuIcons;
        return HResults.Ok;
    }

    public int EnumSubCommands(out IEnumExplorerCommand? commands)
    {
        if (_menu.Entries.Count == 0)
        {
            commands = null;
            return HResults.NotImplemented;
        }

        // Explorer does not support subcommands which themselves have subcommands.
        // Preserve configured groups in the one supported submenu level by using
        // disabled group headings and separators between groups.
        commands = new ExplorerCommandEnumerator(_menu.Entries.Select(entry => entry switch
        {
            GroupHeaderEntry group => (IExplorerCommand)new GroupHeaderCommand(group.Header),
            ActionEntry action => new ActionCommand(_menu.AppDirectory, action.Action),
            _ => throw new InvalidOperationException("Unknown menu entry type.")
        }).ToList());
        return HResults.Ok;
    }

    internal static int ReturnString(string? value, out IntPtr result)
    {
        if (string.IsNullOrEmpty(value))
        {
            result = IntPtr.Zero;
            return HResults.NotImplemented;
        }

        result = Marshal.StringToCoTaskMemUni(value);
        return HResults.Ok;
    }
}

[ComVisible(true)]
[Guid("D3BDC2AB-1CDF-46CB-B2F4-F2318D460AAC")]
[ClassInterface(ClassInterfaceType.None)]
public sealed class GroupHeaderCommand : IExplorerCommand
{
    private readonly MenuGroupHeader _header;

    internal GroupHeaderCommand(MenuGroupHeader header)
    {
        _header = header;
    }

    public int GetTitle(IShellItemArray? items, out IntPtr title)
        => QuickActionsCommand.ReturnString(_header.Title, out title);

    public int GetIcon(IShellItemArray? items, out IntPtr icon)
        => QuickActionsCommand.ReturnString(_header.Icon, out icon);

    public int GetToolTip(IShellItemArray? items, out IntPtr toolTip)
        => QuickActionsCommand.ReturnString(_header.Title, out toolTip);

    public int GetCanonicalName(out Guid canonicalName)
    {
        canonicalName = _header.CanonicalName;
        return HResults.Ok;
    }

    public int GetState(IShellItemArray? items, bool okToBeSlow, out ExplorerCommandState state)
    {
        state = ExplorerCommandState.Disabled;
        return HResults.Ok;
    }

    public int Invoke(IShellItemArray? items, IntPtr bindContext) => HResults.NotImplemented;

    public int GetFlags(out ExplorerCommandFlags flags)
    {
        flags = _header.SeparatorBefore
            ? ExplorerCommandFlags.SeparatorBefore
            : ExplorerCommandFlags.Default;
        return HResults.Ok;
    }

    public int EnumSubCommands(out IEnumExplorerCommand? commands)
    {
        commands = null;
        return HResults.NotImplemented;
    }
}

[ComVisible(true)]
[Guid("EABEF8B8-6B08-4455-A91D-63A165144587")]
[ClassInterface(ClassInterfaceType.None)]
public sealed class ActionCommand : IExplorerCommand
{
    private const uint DisplayNameFileSystemPath = 0x80058000;
    private readonly string _appDirectory;
    private readonly MenuAction _action;

    internal ActionCommand(string appDirectory, MenuAction action)
    {
        _appDirectory = appDirectory;
        _action = action;
    }

    public int GetTitle(IShellItemArray? items, out IntPtr title)
        => QuickActionsCommand.ReturnString(_action.Title, out title);

    public int GetIcon(IShellItemArray? items, out IntPtr icon)
        => QuickActionsCommand.ReturnString(_action.Icon, out icon);

    public int GetToolTip(IShellItemArray? items, out IntPtr toolTip)
        => QuickActionsCommand.ReturnString(_action.ToolTip, out toolTip);

    public int GetCanonicalName(out Guid canonicalName)
    {
        canonicalName = _action.CanonicalName;
        return HResults.Ok;
    }

    public int GetState(IShellItemArray? items, bool okToBeSlow, out ExplorerCommandState state)
    {
        state = ExplorerCommandState.Enabled;
        return HResults.Ok;
    }

    public int Invoke(IShellItemArray? items, IntPtr bindContext)
    {
        var folder = FirstFileSystemPath(items);
        if (string.IsNullOrWhiteSpace(folder)) return HResults.Fail;

        var exePath = Path.Combine(_appDirectory, "QuickActions.exe");
        if (!File.Exists(exePath)) return HResults.FileNotFound;

        try
        {
            var start = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = _appDirectory
            };
            start.ArgumentList.Add("--run");
            start.ArgumentList.Add(_action.Id);
            start.ArgumentList.Add(folder);
            Process.Start(start);
            return HResults.Ok;
        }
        catch
        {
            return HResults.Fail;
        }
    }

    public int GetFlags(out ExplorerCommandFlags flags)
    {
        flags = ExplorerCommandFlags.Default;
        return HResults.Ok;
    }

    public int EnumSubCommands(out IEnumExplorerCommand? commands)
    {
        commands = null;
        return HResults.NotImplemented;
    }

    private static string? FirstFileSystemPath(IShellItemArray? items)
    {
        if (items is null || items.GetCount(out var count) < 0 || count == 0)
            return null;
        if (items.GetItemAt(0, out var item) < 0)
            return null;

        try
        {
            if (item.GetDisplayName(DisplayNameFileSystemPath, out var rawPath) < 0 || rawPath == IntPtr.Zero)
                return null;
            try { return Marshal.PtrToStringUni(rawPath); }
            finally { Marshal.FreeCoTaskMem(rawPath); }
        }
        finally
        {
            if (Marshal.IsComObject(item)) Marshal.FinalReleaseComObject(item);
        }
    }
}

[ComVisible(true)]
[Guid("C7EF05D6-5C0B-4A19-A809-25EBBC7331FD")]
[ClassInterface(ClassInterfaceType.None)]
public sealed class ExplorerCommandEnumerator : IEnumExplorerCommand
{
    private readonly IReadOnlyList<IExplorerCommand> _commands;
    private int _index;

    internal ExplorerCommandEnumerator(IReadOnlyList<IExplorerCommand> commands, int index = 0)
    {
        _commands = commands;
        _index = index;
    }

    public int Next(uint count, IntPtr pCommands, IntPtr fetched)
    {
        if (pCommands == IntPtr.Zero) return HResults.Pointer;

        uint actual = 0;
        while (actual < count && _index < _commands.Count)
        {
            var commandPointer = Marshal.GetComInterfaceForObject(_commands[_index++], typeof(IExplorerCommand));
            Marshal.WriteIntPtr(pCommands, checked((int)(actual * (uint)IntPtr.Size)), commandPointer);
            actual++;
        }

        if (fetched != IntPtr.Zero) Marshal.WriteInt32(fetched, checked((int)actual));
        return actual == count ? HResults.Ok : HResults.False;
    }

    public int Skip(uint count)
    {
        var remaining = _commands.Count - _index;
        var skipped = Math.Min(remaining, checked((int)count));
        _index += skipped;
        return skipped == count ? HResults.Ok : HResults.False;
    }

    public int Reset()
    {
        _index = 0;
        return HResults.Ok;
    }

    public int Clone(out IEnumExplorerCommand clone)
    {
        clone = new ExplorerCommandEnumerator(_commands, _index);
        return HResults.Ok;
    }
}
