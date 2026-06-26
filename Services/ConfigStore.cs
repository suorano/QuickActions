using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using QuickActions.Models;

namespace QuickActions.Services;

public static class ConfigStore
{
    // Store config NEXT TO THE EXE (portable, deterministic): every launch — GUI,
    // --apply, or --run from the menu — reads the exact same physical file, with no
    // %APPDATA% roaming/redirection/caching in the picture. Falls back to %APPDATA%
    // only if the exe directory can't be determined or isn't writable.
    public static string Dir { get; } = ResolveDir();

    public static string ConfigPath { get; } = Path.Combine(Dir, "config.json");

    private static string ResolveDir()
    {
        try
        {
            var exe = Environment.ProcessPath;
            var d = string.IsNullOrEmpty(exe) ? null : Path.GetDirectoryName(exe);
            if (!string.IsNullOrEmpty(d) && IsWritable(d))
                return d;
        }
        catch { /* fall through */ }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickActions");
    }

    private static bool IsWritable(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".qa_write_test");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    private static JsonSerializerOptions Options => new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static AppConfig Load()
    {
        if (File.Exists(ConfigPath))
        {
            try
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json, Options);
                if (cfg != null) return cfg;
            }
            catch
            {
                // fall through
            }

            // File exists but is unreadable/invalid: NEVER overwrite it (that would
            // destroy the user's data). Back it up and return an in-memory default
            // WITHOUT saving, so a later save is an explicit user choice.
            try { File.Copy(ConfigPath, ConfigPath + ".bad", overwrite: true); } catch { }
            return CreateDefault();
        }

        // Genuine first run: no file yet. Create and persist the default so function
        // IDs are stable across entry points (--apply writes IDs that --run matches).
        var def = CreateDefault();
        try { Save(def); } catch { /* best effort */ }
        return def;
    }

    /// <summary>Deep-copy a function (independent object) with a fresh ID.</summary>
    public static FunctionConfig Duplicate(FunctionConfig f)
    {
        var copy = JsonSerializer.Deserialize<FunctionConfig>(JsonSerializer.Serialize(f, Options), Options)!;
        copy.Id = Guid.NewGuid().ToString("N");
        return copy;
    }

    /// <summary>Deep-copy a group with fresh IDs for itself and all its functions.</summary>
    public static GroupConfig Duplicate(GroupConfig g)
    {
        var copy = JsonSerializer.Deserialize<GroupConfig>(JsonSerializer.Serialize(g, Options), Options)!;
        copy.Id = Guid.NewGuid().ToString("N");
        foreach (var fn in copy.Functions) fn.Id = Guid.NewGuid().ToString("N");
        return copy;
    }

    public static void Save(AppConfig config)
    {
        Directory.CreateDirectory(Dir);
        var json = JsonSerializer.Serialize(config, Options);
        File.WriteAllText(ConfigPath, json);
    }

    /// <summary>Load a config from an arbitrary path (for Import).</summary>
    public static AppConfig LoadFrom(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<AppConfig>(json, Options)
               ?? throw new InvalidOperationException("配置文件为空或格式不正确");
    }

    /// <summary>Write a config to an arbitrary path (for Export).</summary>
    public static void SaveTo(AppConfig config, string path)
        => File.WriteAllText(path, JsonSerializer.Serialize(config, Options));

    public static FunctionConfig? FindFunction(AppConfig config, string id)
    {
        foreach (var g in config.Groups)
            foreach (var f in g.Functions)
                if (f.Id == id) return f;
        return null;
    }

    private static AppConfig CreateDefault()
    {
        var cfg = new AppConfig { RootLabel = "快捷操作" };
        var build = new GroupConfig { Label = "编译" };
        build.Functions.Add(new FunctionConfig
        {
            Label = "在 PowerShell 中打开",
            ActionType = ActionType.Terminal,
            Terminal = TerminalKind.PowerShell,
            Command = "",
            KeepOpen = true
        });
        build.Functions.Add(new FunctionConfig
        {
            Label = "示例：make all (cmd)",
            ActionType = ActionType.Terminal,
            Terminal = TerminalKind.Cmd,
            Command = "make all",
            KeepOpen = true
        });
        var tools = new GroupConfig { Label = "工具" };
        tools.Functions.Add(new FunctionConfig
        {
            Label = "用 VS Code 打开",
            ActionType = ActionType.Command,
            ExePath = "code",
            Arguments = "\"{folder}\""
        });

        var newFile = new GroupConfig { Label = "新建文件" };
        newFile.Functions.Add(new FunctionConfig
        {
            Label = "新建文本文件…",
            ActionType = ActionType.NewFile,
            NewFileName = "新建文本.txt"
        });
        newFile.Functions.Add(new FunctionConfig
        {
            Label = "新建 Shell 脚本…",
            ActionType = ActionType.NewFile,
            NewFileName = "script.sh",
            FileTemplate = "#!/bin/bash\nset -e\n\n",
            UseLf = true
        });

        cfg.Groups.Add(build);
        cfg.Groups.Add(tools);
        cfg.Groups.Add(newFile);
        return cfg;
    }
}
