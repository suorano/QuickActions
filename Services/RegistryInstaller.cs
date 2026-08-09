using Microsoft.Win32;
using QuickActions.Models;

namespace QuickActions.Services;

/// <summary>
/// Generates / removes the cascading right-click menu by writing per-user
/// registry entries under HKCU\Software\Classes. No admin rights required.
///
/// Layout (Win11 shows these under "Show more options" / Shift+F10):
///   HKCU\Software\Classes\Directory\shell\QuickActions
///       MUIVerb = root label
///       ExtendedSubCommandsKey = "QuickActions.Cascade"
///   HKCU\Software\Classes\QuickActions.Cascade\shell\g00
///       MUIVerb = group label
///       ExtendedSubCommandsKey = "QuickActions.Cascade.g00"
///   HKCU\Software\Classes\QuickActions.Cascade.g00\shell\f00\command
///       (default) = "exe" --run <funcId> "%V"
/// The same cascade is referenced from Directory\Background and Drive.
/// </summary>
public static class RegistryInstaller
{
    private const string ClassesRoot = @"Software\Classes";
    private const string VerbKeyName = "QuickActions";
    private const string CascadeBase = "QuickActions.Cascade";

    // Where the top-level verb is attached.
    private static readonly string[] Anchors =
    {
        @"Directory\shell",            // right-click a folder
        @"Directory\Background\shell", // right-click empty space inside a folder
        @"Drive\shell"                 // right-click a drive root
    };

    private static readonly string[] DriveAnchor = { @"Drive\shell" };

    public static ContextMenuInstallResult Apply(AppConfig config, string exePath)
    {
        RemoveLegacy(); // clean slate first

        if (ModernContextMenuInstaller.IsSupported)
        {
            try
            {
                ModernContextMenuInstaller.Apply(exePath);

                // The package schema covers folders and folder backgrounds. Keep a
                // legacy fallback only for drive roots, which that schema excludes.
                InstallLegacy(config, exePath, DriveAnchor);
                return new ContextMenuInstallResult(ContextMenuInstallMode.Windows11Native);
            }
            catch (Exception ex)
            {
                InstallLegacy(config, exePath, Anchors);
                return new ContextMenuInstallResult(
                    ContextMenuInstallMode.Legacy,
                    "未能启用 Windows 11 一级菜单，已改用“显示更多选项”中的兼容菜单。\n\n" + ex.Message);
            }
        }

        InstallLegacy(config, exePath, Anchors);
        return new ContextMenuInstallResult(ContextMenuInstallMode.Legacy);
    }

    private static void InstallLegacy(AppConfig config, string exePath, IReadOnlyList<string> anchors)
    {

        using var classes = Registry.CurrentUser.CreateSubKey(ClassesRoot);

        // 1. Top-level verb under each anchor, all pointing at the same cascade.
        foreach (var anchor in anchors)
        {
            using var verb = classes.CreateSubKey($@"{anchor}\{VerbKeyName}");
            verb.SetValue("MUIVerb", config.RootLabel);
            verb.SetValue("Icon", IconOrDefault(config.RootIcon, exePath));
            verb.SetValue("ExtendedSubCommandsKey", CascadeBase);
        }

        // 2. Cascade container: one entry per group that has at least one enabled function.
        using var cascadeShell = classes.CreateSubKey($@"{CascadeBase}\shell");
        int gi = 0;
        foreach (var group in config.Groups)
        {
            var funcs = group.Functions.Where(fn => fn.Enabled).ToList();
            if (funcs.Count == 0) continue; // skip empty / fully-disabled submenus
            var groupKeyName = $"g{gi:D2}";
            var groupCascade = $"{CascadeBase}.{groupKeyName}";

            using (var g = cascadeShell.CreateSubKey(groupKeyName))
            {
                g.SetValue("MUIVerb", group.Label);
                g.SetValue("Icon", IconOrDefault(group.Icon, exePath));
                g.SetValue("ExtendedSubCommandsKey", groupCascade);
            }

            // 3. Functions of this group.
            using var funcShell = classes.CreateSubKey($@"{groupCascade}\shell");
            int fi = 0;
            foreach (var fn in funcs)
            {
                var fnKeyName = $"f{fi:D2}";
                using var f = funcShell.CreateSubKey(fnKeyName);
                f.SetValue("MUIVerb", fn.Label);
                f.SetValue("Icon", IconOrDefault(fn.Icon, exePath));
                using var cmd = f.CreateSubKey("command");
                cmd.SetValue("", $"\"{exePath}\" --run {fn.Id} \"%V\"");
                fi++;
            }
            gi++;
        }
    }

    /// <summary>Use the custom icon if set, otherwise the app exe's own icon.</summary>
    private static string IconOrDefault(string? custom, string exePath)
        => string.IsNullOrWhiteSpace(custom) ? $"{exePath},0" : custom!;

    public static void Remove()
    {
        Exception? modernError = null;
        try { ModernContextMenuInstaller.Remove(); }
        catch (Exception ex) { modernError = ex; }

        RemoveLegacy();
        if (modernError is not null)
            throw new InvalidOperationException("原生菜单移除失败：" + modernError.Message, modernError);
    }

    private static void RemoveLegacy()
    {
        using var classes = Registry.CurrentUser.OpenSubKey(ClassesRoot, writable: true);
        if (classes == null) return;

        foreach (var anchor in Anchors)
            DeleteTree(classes, $@"{anchor}\{VerbKeyName}");

        // Delete all cascade container keys (QuickActions.Cascade and *.gNN).
        foreach (var name in classes.GetSubKeyNames())
            if (name.Equals(CascadeBase, StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith(CascadeBase + ".", StringComparison.OrdinalIgnoreCase))
                DeleteTree(classes, name);
    }

    public static bool IsInstalled()
    {
        if (ModernContextMenuInstaller.IsInstalled()) return true;
        using var classes = Registry.CurrentUser.OpenSubKey(ClassesRoot);
        using var verb = classes?.OpenSubKey($@"Directory\shell\{VerbKeyName}");
        return verb != null;
    }

    private static void DeleteTree(RegistryKey parent, string subkey)
    {
        try { parent.DeleteSubKeyTree(subkey, throwOnMissingSubKey: false); }
        catch { /* ignore */ }
    }
}

public enum ContextMenuInstallMode
{
    Legacy,
    Windows11Native
}

public sealed record ContextMenuInstallResult(ContextMenuInstallMode Mode, string? Warning = null);
