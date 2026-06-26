using System.Diagnostics;
using System.IO;
using System.Windows;
using QuickActions.Models;

namespace QuickActions.Services;

/// <summary>Executes a configured function against the right-clicked folder.</summary>
public static class ActionRunner
{
    public static void Run(FunctionConfig fn, string folder)
    {
        try
        {
            if (fn.ConfirmBeforeRun)
            {
                var msg = $"确定执行“{fn.Label}”？";
                if (!string.IsNullOrWhiteSpace(fn.Note)) msg += "\n\n" + fn.Note;
                if (MessageBox.Show(msg, "快捷操作", MessageBoxButton.YesNo, MessageBoxImage.Question)
                    != MessageBoxResult.Yes)
                    return;
            }

            // NewFile pops up an editor instead of launching a process.
            if (fn.ActionType == ActionType.NewFile)
            {
                RunNewFile(fn, folder);
                return;
            }

            var workingDir = Placeholders.ResolveWorkingDir(fn.WorkingDir, folder);

            // MSYS2 is launched directly (mintty + bash) and needs environment
            // variables, which require UseShellExecute = false.
            if (fn.ActionType == ActionType.Terminal && fn.Terminal == TerminalKind.Msys2)
            {
                RunMsys2(fn, folder, workingDir);
                return;
            }

            ProcessStartInfo psi = fn.ActionType switch
            {
                ActionType.Terminal => BuildTerminal(fn, folder, workingDir),
                ActionType.Command => BuildCommand(fn, folder, workingDir),
                ActionType.OpenFolder => new ProcessStartInfo("explorer.exe", $"\"{workingDir}\""),
                _ => throw new InvalidOperationException("未知的操作类型")
            };

            if (!string.IsNullOrWhiteSpace(workingDir) && Directory.Exists(workingDir))
                psi.WorkingDirectory = workingDir;
            psi.WindowStyle = MapWindow(fn.WindowMode);

            var hasEnv = !string.IsNullOrWhiteSpace(fn.EnvVars);
            if (hasEnv)
            {
                // Environment variables require UseShellExecute = false (so they can't
                // be combined with the "runas" elevation verb — env wins here).
                psi.UseShellExecute = false;
                ApplyEnvVars(psi, fn, folder);
                if (fn.WindowMode == WindowMode.Hidden) psi.CreateNoWindow = true;
            }
            else
            {
                psi.UseShellExecute = true;
                if (fn.RunAsAdmin) psi.Verb = "runas";
            }

            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"执行“{fn.Label}”失败：\n{ex.Message}", "快捷操作",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void RunNewFile(FunctionConfig fn, string folder)
    {
        folder = folder.Trim().Trim('"');
        var name = Placeholders.Apply(fn.NewFileName, folder);
        var content = Placeholders.Apply(fn.FileTemplate, folder);
        var win = new NewFileWindow(fn.Label, folder, name, content, fn.UseLf);
        win.ShowDialog();
    }

    private static ProcessWindowStyle MapWindow(WindowMode m) => m switch
    {
        WindowMode.Minimized => ProcessWindowStyle.Minimized,
        WindowMode.Maximized => ProcessWindowStyle.Maximized,
        WindowMode.Hidden => ProcessWindowStyle.Hidden,
        _ => ProcessWindowStyle.Normal
    };

    private static void ApplyEnvVars(ProcessStartInfo psi, FunctionConfig fn, string folder)
    {
        foreach (var raw in fn.EnvVars.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            var i = line.IndexOf('=');
            if (i <= 0) continue;
            var key = line[..i].Trim();
            var val = Placeholders.Apply(line[(i + 1)..].Trim(), folder);
            psi.EnvironmentVariables[key] = val;
        }
    }

    private static ProcessStartInfo BuildTerminal(FunctionConfig fn, string folder, string workingDir)
    {
        var command = Placeholders.Apply(fn.Command, folder);

        switch (fn.Terminal)
        {
            case TerminalKind.Cmd:
            {
                var flag = fn.KeepOpen ? "/K" : "/C";
                var args = string.IsNullOrWhiteSpace(command) ? "/K" : $"{flag} {command}";
                return new ProcessStartInfo("cmd.exe", args);
            }
            case TerminalKind.PowerShell:
                return PowerShell("powershell.exe", fn, command);
            case TerminalKind.Pwsh:
                return PowerShell("pwsh.exe", fn, command);
            case TerminalKind.WindowsTerminal:
            {
                var inner = string.IsNullOrWhiteSpace(command)
                    ? ""
                    : $" cmd /{(fn.KeepOpen ? "k" : "c")} {command}";
                return new ProcessStartInfo("wt.exe", $"-d \"{workingDir}\"{inner}");
            }
            case TerminalKind.GitBash:
            {
                var exe = FindGitBash();
                var args = $"--cd=\"{workingDir}\"";
                if (!string.IsNullOrWhiteSpace(command))
                    args += $" -c \"{command.Replace("\"", "\\\"")}; exec bash\"";
                return new ProcessStartInfo(exe, args);
            }
            default:
                throw new InvalidOperationException("未知的终端类型");
        }
    }

    private static void RunMsys2(FunctionConfig fn, string folder, string workingDir)
    {
        var command = Placeholders.Apply(fn.Command, folder);

        // If a launcher (mingw64.exe etc.) is configured, drive it directly: the
        // launcher only forwards a *script path* to its login shell (inline -c is
        // ignored), so we write the command to a temp .sh and pass that.
        var launcher = Placeholders.Apply(fn.LauncherExe, folder).Trim();
        if (!string.IsNullOrWhiteSpace(launcher))
        {
            RunViaLauncher(launcher, fn, command, workingDir);
            return;
        }

        var root = Placeholders.Apply(fn.MsysRoot, folder).TrimEnd('\\', '/');
        if (string.IsNullOrWhiteSpace(root))
            throw new InvalidOperationException("未设置 MSYS2 根目录（包含 usr\\bin\\mintty.exe 的文件夹）");

        var mintty = Path.Combine(root, @"usr\bin\mintty.exe");
        if (!File.Exists(mintty))
            throw new InvalidOperationException($"找不到 mintty：{mintty}");

        var system = string.IsNullOrWhiteSpace(fn.MsysSystem) ? "MINGW64" : fn.MsysSystem.Trim().ToUpperInvariant();
        var (icon, title) = system switch
        {
            "MINGW32" => ("mingw32.ico", "MinGW x32"),
            "UCRT64" => ("ucrt64.ico", "MinGW UCRT x64"),
            "CLANG64" => ("clang64.ico", "MinGW Clang x64"),
            "MSYS" => ("msys2.ico", "MSYS2 MSYS"),
            _ => ("mingw64.ico", "MinGW x64"),
        };

        // mintty -i /icon -t title  /usr/bin/bash -l [-c "command; exec bash"]
        var bashPart = "/usr/bin/bash -l";
        if (!string.IsNullOrWhiteSpace(command))
        {
            var c = fn.KeepOpen ? $"{command}; exec bash" : command;
            bashPart += $" -c \"{c.Replace("\"", "\\\"")}\"";
        }
        var args = $"-i \"/{icon}\" -t \"{title}\" {bashPart}";

        var psi = new ProcessStartInfo(mintty, args)
        {
            UseShellExecute = false, // required to pass environment variables
        };
        // The bash login shell reads these: MSYSTEM selects MINGW64 etc.;
        // CHERE_INVOKING keeps the shell in the launch directory (no cd to $HOME).
        psi.EnvironmentVariables["MSYSTEM"] = system;
        psi.EnvironmentVariables["CHERE_INVOKING"] = "1";
        ApplyEnvVars(psi, fn, folder);
        if (!string.IsNullOrWhiteSpace(workingDir) && Directory.Exists(workingDir))
            psi.WorkingDirectory = workingDir; // bash inherits this cwd

        Process.Start(psi);
    }

    private static void RunViaLauncher(string launcher, FunctionConfig fn, string command, string workingDir)
    {
        if (!File.Exists(launcher))
            throw new InvalidOperationException($"找不到启动器：{launcher}");

        // Write the command to a per-function temp script (the launcher honors the
        // working directory we set, so no cd is needed inside the script).
        var dir = Path.Combine(Path.GetTempPath(), "QuickActions");
        Directory.CreateDirectory(dir);
        var script = Path.Combine(dir, $"run_{fn.Id}.sh");

        var body = command.Replace("\r", "");
        if (fn.KeepOpen) body += "\nexec bash";
        File.WriteAllText(script, body + "\n");

        var psi = new ProcessStartInfo(launcher, $"\"{WinToMsysPath(script)}\"")
        {
            UseShellExecute = true
        };
        if (!string.IsNullOrWhiteSpace(workingDir) && Directory.Exists(workingDir))
            psi.WorkingDirectory = workingDir;
        if (fn.RunAsAdmin)
            psi.Verb = "runas";

        Process.Start(psi);
    }

    /// <summary>C:\a\b -> /c/a/b (MSYS-style path the launcher's shell understands).</summary>
    private static string WinToMsysPath(string p)
    {
        if (p.Length >= 2 && p[1] == ':')
            return $"/{char.ToLowerInvariant(p[0])}{p.Substring(2).Replace('\\', '/')}";
        return p.Replace('\\', '/');
    }

    private static ProcessStartInfo PowerShell(string exe, FunctionConfig fn, string command)
    {
        var noExit = fn.KeepOpen ? "-NoExit " : "";
        if (string.IsNullOrWhiteSpace(command))
            return new ProcessStartInfo(exe, noExit.Trim());
        var escaped = command.Replace("\"", "\\\"");
        return new ProcessStartInfo(exe, $"{noExit}-Command \"{escaped}\"");
    }

    private static ProcessStartInfo BuildCommand(FunctionConfig fn, string folder, string workingDir)
    {
        var exe = Placeholders.Apply(fn.ExePath, folder);
        var args = Placeholders.Apply(fn.Arguments, folder);
        if (string.IsNullOrWhiteSpace(exe))
            throw new InvalidOperationException("未设置可执行文件路径");
        return new ProcessStartInfo(exe, args);
    }

    private static string FindGitBash()
    {
        string[] candidates =
        {
            @"C:\Program Files\Git\git-bash.exe",
            @"C:\Program Files (x86)\Git\git-bash.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\Git\git-bash.exe")
        };
        foreach (var c in candidates)
            if (File.Exists(c)) return c;
        return "git-bash.exe"; // hope it's on PATH
    }
}
