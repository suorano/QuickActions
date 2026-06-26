using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace QuickActions.Models;

/// <summary>What a function does when clicked.</summary>
public enum ActionType
{
    /// <summary>Open a terminal at the folder and (optionally) run a command.</summary>
    Terminal,
    /// <summary>Run an arbitrary executable with arguments.</summary>
    Command,
    /// <summary>Open the folder (or a path) in Explorer.</summary>
    OpenFolder,
    /// <summary>Pop up an editor to create a new (text/script) file in the folder.</summary>
    NewFile
}

/// <summary>How the launched process window is shown.</summary>
public enum WindowMode
{
    Normal,
    Minimized,
    Maximized,
    Hidden
}

/// <summary>Predefined terminals for <see cref="ActionType.Terminal"/>.</summary>
public enum TerminalKind
{
    Cmd,
    PowerShell,
    Pwsh,
    WindowsTerminal,
    GitBash,
    /// <summary>MSYS2 / MinGW (mintty + bash with MSYSTEM set).</summary>
    Msys2
}

public class AppConfig : ObservableObject
{
    private string _rootLabel = "快捷操作";
    private string? _rootIcon;

    /// <summary>Top-level label shown in the right-click menu.</summary>
    public string RootLabel { get => _rootLabel; set => SetField(ref _rootLabel, value); }

    /// <summary>Optional .ico/.exe path for the top-level menu icon.</summary>
    public string? RootIcon { get => _rootIcon; set => SetField(ref _rootIcon, value); }

    public ObservableCollection<GroupConfig> Groups { get; set; } = new();
}

public class GroupConfig : ObservableObject
{
    private string _label = "新分组";
    private string? _icon;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Label { get => _label; set => SetField(ref _label, value); }
    public string? Icon { get => _icon; set => SetField(ref _icon, value); }

    public ObservableCollection<FunctionConfig> Functions { get; set; } = new();
}

public class FunctionConfig : ObservableObject
{
    private string _label = "新功能";
    private string? _icon;
    private ActionType _actionType = ActionType.Terminal;
    private TerminalKind _terminal = TerminalKind.Cmd;
    private string _command = "";
    private string _workingDir = "{folder}";
    private bool _keepOpen = true;
    private bool _runAsAdmin;
    private string _exePath = "";
    private string _arguments = "";
    private string _msysRoot = "";
    private string _msysSystem = "MINGW64";
    private string _launcherExe = "";
    private bool _enabled = true;
    private string _note = "";
    private bool _confirmBeforeRun;
    private WindowMode _windowMode = WindowMode.Normal;
    private string _envVars = "";
    private string _newFileName = "";
    private string _fileTemplate = "";
    private bool _useLf;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Label { get => _label; set => SetField(ref _label, value); }
    public string? Icon { get => _icon; set => SetField(ref _icon, value); }

    public ActionType ActionType { get => _actionType; set => SetField(ref _actionType, value); }

    // --- Terminal ---
    public TerminalKind Terminal { get => _terminal; set => SetField(ref _terminal, value); }
    /// <summary>Command to run inside the terminal. Supports placeholders.</summary>
    public string Command { get => _command; set => SetField(ref _command, value); }
    /// <summary>Keep the terminal window open after the command finishes.</summary>
    public bool KeepOpen { get => _keepOpen; set => SetField(ref _keepOpen, value); }

    // --- MSYS2 / MinGW (TerminalKind.Msys2) ---
    /// <summary>MSYS2 install root, i.e. the folder containing usr\bin\mintty.exe.</summary>
    public string MsysRoot { get => _msysRoot; set => SetField(ref _msysRoot, value); }
    /// <summary>MSYSTEM value: MINGW64 / MINGW32 / UCRT64 / CLANG64 / MSYS.</summary>
    public string MsysSystem { get => _msysSystem; set => SetField(ref _msysSystem, value); }

    /// <summary>
    /// Optional MSYS2 launcher exe (e.g. mingw64.exe). When set, the command is
    /// written to a temp .sh and run via that launcher (uses its own .ini/MSYSTEM);
    /// when empty, the tool launches mintty + bash directly.
    /// </summary>
    public string LauncherExe { get => _launcherExe; set => SetField(ref _launcherExe, value); }

    // --- Command ---
    /// <summary>Executable path for ActionType.Command. Supports placeholders.</summary>
    public string ExePath { get => _exePath; set => SetField(ref _exePath, value); }
    /// <summary>Arguments for ActionType.Command. Supports placeholders.</summary>
    public string Arguments { get => _arguments; set => SetField(ref _arguments, value); }

    // --- Common ---
    /// <summary>Working directory. Empty means the clicked folder. Supports placeholders.</summary>
    public string WorkingDir { get => _workingDir; set => SetField(ref _workingDir, value); }
    public bool RunAsAdmin { get => _runAsAdmin; set => SetField(ref _runAsAdmin, value); }

    /// <summary>Disabled functions are hidden from the right-click menu (kept in config).</summary>
    public bool Enabled { get => _enabled; set => SetField(ref _enabled, value); }

    /// <summary>Free-text note describing what this function does.</summary>
    public string Note { get => _note; set => SetField(ref _note, value); }

    /// <summary>Show a Yes/No confirmation before executing (for risky commands).</summary>
    public bool ConfirmBeforeRun { get => _confirmBeforeRun; set => SetField(ref _confirmBeforeRun, value); }

    /// <summary>How the launched window is shown.</summary>
    public WindowMode WindowMode { get => _windowMode; set => SetField(ref _windowMode, value); }

    /// <summary>Extra environment variables, one KEY=VALUE per line. Supports placeholders.</summary>
    public string EnvVars { get => _envVars; set => SetField(ref _envVars, value); }

    // --- NewFile ---
    /// <summary>Default file name (with extension) pre-filled in the New File dialog. Supports placeholders.</summary>
    public string NewFileName { get => _newFileName; set => SetField(ref _newFileName, value); }

    /// <summary>Default content pre-filled in the New File editor. Supports placeholders.</summary>
    public string FileTemplate { get => _fileTemplate; set => SetField(ref _fileTemplate, value); }

    /// <summary>Save new files with LF line endings (useful for shell scripts).</summary>
    public bool UseLf { get => _useLf; set => SetField(ref _useLf, value); }

    /// <summary>Convenience flag for binding visibility in the editor.</summary>
    [JsonIgnore]
    public bool IsTerminal => ActionType == ActionType.Terminal;
}
