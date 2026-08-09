using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace QuickActions.ShellExtension;

internal sealed record MenuAction(
    string Id,
    string Title,
    string ToolTip,
    string Icon,
    Guid CanonicalName);

internal sealed record MenuGroupHeader(
    string Title,
    string Icon,
    Guid CanonicalName,
    bool SeparatorBefore);

internal abstract record MenuEntry;

internal sealed record GroupHeaderEntry(MenuGroupHeader Header) : MenuEntry;

internal sealed record ActionEntry(MenuAction Action) : MenuEntry;

internal sealed record MenuDefinition(
    string Title,
    string Icon,
    string AppDirectory,
    IReadOnlyList<MenuEntry> Entries);

internal static class MenuConfigLoader
{
    [UnconditionalSuppressMessage(
        "SingleFile",
        "IL3000:Avoid accessing Assembly file path when publishing as a single file",
        Justification = "This assembly is deployed beside its COM host and is never embedded in the main executable.")]
    public static MenuDefinition Load()
    {
        var componentDirectory = Path.GetDirectoryName(typeof(MenuConfigLoader).Assembly.Location)
                                 ?? AppContext.BaseDirectory;
        var appDirectory = ResolveAppDirectory(componentDirectory);
        var exePath = Path.Combine(appDirectory, "QuickActions.exe");
        var fallbackIcon = exePath + ",0";

        var configPath = ResolveConfigPath(appDirectory);
        if (configPath is null)
            return new MenuDefinition("快捷操作", fallbackIcon, appDirectory, Array.Empty<MenuEntry>());

        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(configPath));
            var root = json.RootElement;
            var rootTitle = String(root, "RootLabel") ?? "快捷操作";
            var rootIcon = ResolveIcon(String(root, "RootIcon"), appDirectory, fallbackIcon);
            var entries = new List<MenuEntry>();
            var visibleGroupCount = 0;

            if (root.TryGetProperty("Groups", out var groups) && groups.ValueKind == JsonValueKind.Array)
            {
                foreach (var group in groups.EnumerateArray())
                {
                    var groupTitle = String(group, "Label") ?? "";
                    var groupIcon = String(group, "Icon");
                    var groupId = String(group, "Id");
                    if (!group.TryGetProperty("Functions", out var functions) ||
                        functions.ValueKind != JsonValueKind.Array)
                        continue;

                    var groupActions = new List<MenuAction>();
                    foreach (var function in functions.EnumerateArray())
                    {
                        if (function.TryGetProperty("Enabled", out var enabled) &&
                            enabled.ValueKind is JsonValueKind.False)
                            continue;

                        var id = String(function, "Id");
                        var actionTitle = String(function, "Label");
                        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(actionTitle))
                            continue;

                        var icon = ResolveIcon(
                            String(function, "Icon") ?? groupIcon,
                            appDirectory,
                            fallbackIcon);
                        var canonicalName = Guid.TryParseExact(id, "N", out var parsed)
                            ? parsed
                            : Guid.NewGuid();

                        var toolTip = String(function, "Note") ?? groupTitle;
                        groupActions.Add(new MenuAction(id, actionTitle, toolTip, icon, canonicalName));
                    }

                    if (groupActions.Count == 0) continue;

                    if (!string.IsNullOrWhiteSpace(groupTitle))
                    {
                        var headerIcon = ResolveIcon(groupIcon, appDirectory, fallbackIcon);
                        var headerCanonicalName = Guid.TryParseExact(groupId, "N", out var parsedGroupId)
                            ? parsedGroupId
                            : Guid.NewGuid();
                        entries.Add(new GroupHeaderEntry(new MenuGroupHeader(
                            groupTitle,
                            headerIcon,
                            headerCanonicalName,
                            SeparatorBefore: visibleGroupCount > 0)));
                    }

                    entries.AddRange(groupActions.Select(action => new ActionEntry(action)));
                    visibleGroupCount++;
                }
            }

            return new MenuDefinition(rootTitle, rootIcon, appDirectory, entries);
        }
        catch
        {
            // Explorer calls this code on its UI path. A damaged configuration must
            // hide the menu instead of surfacing an exception in the shell process.
            return new MenuDefinition("快捷操作", fallbackIcon, appDirectory, Array.Empty<MenuEntry>());
        }
    }

    private static string ResolveAppDirectory(string componentDirectory)
    {
        var parent = Directory.GetParent(componentDirectory)?.FullName;
        if (!string.IsNullOrEmpty(parent) && File.Exists(Path.Combine(parent, "QuickActions.exe")))
            return parent;
        return componentDirectory;
    }

    private static string? ResolveConfigPath(string appDirectory)
    {
        var portable = Path.Combine(appDirectory, "config.json");
        if (File.Exists(portable)) return portable;

        var roaming = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "QuickActions",
            "config.json");
        return File.Exists(roaming) ? roaming : null;
    }

    private static string? String(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string ResolveIcon(string? configured, string appDirectory, string fallback)
    {
        if (string.IsNullOrWhiteSpace(configured)) return fallback;

        var expanded = Environment.ExpandEnvironmentVariables(configured.Trim());
        var comma = expanded.LastIndexOf(',');
        var pathPart = comma > 1 ? expanded[..comma] : expanded;
        var suffix = comma > 1 ? expanded[comma..] : "";
        pathPart = pathPart.Trim('"');
        if (!Path.IsPathRooted(pathPart))
            pathPart = Path.GetFullPath(Path.Combine(appDirectory, pathPart));
        return pathPart + suffix;
    }
}
