using System.IO;

namespace QuickActions.Services;

/// <summary>
/// Replaces placeholders in command/argument strings with values derived from
/// the folder the user right-clicked.
/// </summary>
public static class Placeholders
{
    /// <summary>{folder} full path, {folderName} leaf name, {parent} parent dir.</summary>
    public static string Apply(string? template, string folder)
    {
        if (string.IsNullOrEmpty(template)) return template ?? "";

        folder = folder.Trim().Trim('"');
        var trimmed = folder.TrimEnd('\\', '/');
        var name = Path.GetFileName(trimmed);
        var parent = "";
        try { parent = Path.GetDirectoryName(trimmed) ?? ""; } catch { /* ignore */ }

        var now = DateTime.Now;
        return template
            .Replace("{folder}", folder)
            .Replace("{folderName}", name)
            .Replace("{parent}", parent)
            .Replace("{date}", now.ToString("yyyy-MM-dd"))
            .Replace("{time}", now.ToString("HH-mm-ss"));
    }

    public static string ResolveWorkingDir(string? workingDir, string folder)
    {
        if (string.IsNullOrWhiteSpace(workingDir)) return folder.Trim().Trim('"');
        return Apply(workingDir, folder);
    }
}
