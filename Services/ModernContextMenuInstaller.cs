using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace QuickActions.Services;

/// <summary>
/// Installs the signed sparse identity package that registers the Windows 11
/// IExplorerCommand COM server. Package registration is per-user. A locally
/// self-signed development certificate may separately require machine trust.
/// </summary>
internal static class ModernContextMenuInstaller
{
    private const string PackageName = "QuickActions.ContextMenu";
    private const string PackageFileName = "QuickActions.ContextMenu.msix";
    private const string PackagePathVariable = "QUICKACTIONS_PACKAGE_PATH";
    private const string ExternalPathVariable = "QUICKACTIONS_EXTERNAL_PATH";
    private const string StateKey = @"Software\QuickActions";
    private const string StatePathValue = "ModernExternalPath";
    private const string StateHashValue = "ModernPackageHash";

    public static bool IsSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    public static bool PayloadExists(string exePath)
    {
        var directory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;
        return File.Exists(Path.Combine(directory, PackageFileName)) &&
               File.Exists(Path.Combine(directory, "ShellExtension", "QuickActions.ShellExtension.comhost.dll")) &&
               File.Exists(Path.Combine(directory, "ShellExtension", "QuickActions.ShellExtension.dll")) &&
               File.Exists(Path.Combine(directory, "ShellExtension", "QuickActions.ShellExtension.runtimeconfig.json"));
    }

    public static void Apply(string exePath)
    {
        var directory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;
        var packagePath = Path.Combine(directory, PackageFileName);
        if (!PayloadExists(exePath))
            throw new FileNotFoundException(
                $"缺少 {PackageFileName} 或 ShellExtension 原生菜单组件。请使用完整的发布目录。",
                packagePath);

        var packageHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(packagePath)));
        if (IsInstalled() && RegistrationMatches(directory, packageHash)) return;
        if (IsInstalled()) RemovePackage();

        const string script = "$ErrorActionPreference='Stop'; " +
                              "Add-AppxPackage -Path $env:QUICKACTIONS_PACKAGE_PATH " +
                              "-ExternalLocation $env:QUICKACTIONS_EXTERNAL_PATH";
        RunPowerShell(script, new Dictionary<string, string>
        {
            [PackagePathVariable] = packagePath,
            [ExternalPathVariable] = directory
        });

        if (!IsInstalled())
            throw new InvalidOperationException("Windows 未报告原生右键菜单包已安装。请检查 AppxDeployment 日志。");

        using var state = Registry.CurrentUser.CreateSubKey(StateKey);
        state.SetValue(StatePathValue, Path.GetFullPath(directory));
        state.SetValue(StateHashValue, packageHash);
    }

    public static void Remove()
    {
        try
        {
            if (IsInstalled()) RemovePackage();
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(StateKey, throwOnMissingSubKey: false); }
            catch { }
        }
    }

    private static void RemovePackage()
    {
        const string script = "$ErrorActionPreference='Stop'; " +
                              "Get-AppxPackage -Name '" + PackageName + "' | " +
                              "Remove-AppxPackage -ErrorAction Stop";
        RunPowerShell(script);
    }

    public static bool IsInstalled()
    {
        if (!IsSupported) return false;
        try
        {
            const string script = "$package=Get-AppxPackage -Name '" + PackageName + "'; " +
                                  "if ($null -eq $package) { exit 1 }";
            return RunPowerShell(script, throwOnFailure: false).ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool RegistrationMatches(string directory, string packageHash)
    {
        try
        {
            using var state = Registry.CurrentUser.OpenSubKey(StateKey);
            var installedPath = state?.GetValue(StatePathValue) as string;
            var installedHash = state?.GetValue(StateHashValue) as string;
            return string.Equals(
                       Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar),
                       Path.GetFullPath(installedPath ?? "").TrimEnd(Path.DirectorySeparatorChar),
                       StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(installedHash, packageHash, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static PowerShellResult RunPowerShell(
        string script,
        IReadOnlyDictionary<string, string>? environment = null,
        bool throwOnFailure = true)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var powerShellPath = Path.Combine(systemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(powerShellPath)) powerShellPath = "powershell.exe";

        var start = new ProcessStartInfo
        {
            FileName = powerShellPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add("-NoLogo");
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-WindowStyle");
        start.ArgumentList.Add("Hidden");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("Bypass");
        start.ArgumentList.Add("-EncodedCommand");
        start.ArgumentList.Add(encoded);
        if (environment is not null)
            foreach (var pair in environment)
                start.Environment[pair.Key] = pair.Value;

        using var process = Process.Start(start)
                            ?? throw new InvalidOperationException("无法启动 Windows PowerShell。");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60_000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException("Windows 原生右键菜单注册超时。");
        }

        Task.WaitAll(outputTask, errorTask);
        var result = new PowerShellResult(process.ExitCode, outputTask.Result.Trim(), errorTask.Result.Trim());
        if (throwOnFailure && result.ExitCode != 0)
        {
            var details = string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error;
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(details)
                    ? $"原生右键菜单注册失败（退出代码 {result.ExitCode}）。"
                    : details);
        }
        return result;
    }

    private sealed record PowerShellResult(int ExitCode, string Output, string Error);
}
