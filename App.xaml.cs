using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using QuickActions.Services;

namespace QuickActions;

public partial class App : Application
{
    private Mutex? _singleInstance;

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    private const int SW_RESTORE = 9;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;

        // CLI modes invoked from the context menu / scripts — do their job and exit
        // without ever showing the editor window.
        if (args.Length > 0)
        {
            switch (args[0].ToLowerInvariant())
            {
                case "--run":
                    HandleRun(args);
                    Shutdown();
                    return;
                case "--apply":
                    HandleApply();
                    Shutdown();
                    return;
                case "--remove":
                    RegistryInstaller.Remove();
                    Shutdown();
                    return;
            }
        }

        // GUI mode: enforce a single instance so a second window can't overwrite
        // config.json with stale in-memory state.
        _singleInstance = new Mutex(initiallyOwned: true, @"Global\QuickActions.SingleInstance.Mutex", out var isNew);
        if (!isNew)
        {
            ActivateExistingWindow();
            Shutdown();
            return;
        }

        new MainWindow().Show();
    }

    private static void ActivateExistingWindow()
    {
        var me = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName(me.ProcessName))
        {
            if (p.Id == me.Id) continue;
            if (p.MainWindowHandle != IntPtr.Zero)
            {
                ShowWindow(p.MainWindowHandle, SW_RESTORE);
                SetForegroundWindow(p.MainWindowHandle);
                break;
            }
        }
    }

    private static void HandleRun(string[] args)
    {
        // --run <functionId> <folder>
        if (args.Length < 3)
        {
            MessageBox.Show("用法: QuickActions --run <功能ID> <文件夹路径>", "快捷操作");
            return;
        }

        var id = args[1];
        // Folder may have been split if it contained spaces and wasn't quoted by the
        // shell; rejoin everything after the id just in case.
        var folder = string.Join(' ', args.Skip(2));

        var config = ConfigStore.Load();
        var fn = ConfigStore.FindFunction(config, id);
        if (fn == null)
        {
            MessageBox.Show($"未找到功能 (ID={id})，可能配置已更改。请重新打开“快捷操作”并应用菜单。",
                "快捷操作", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ActionRunner.Run(fn, folder);
    }

    private static void HandleApply()
    {
        var config = ConfigStore.Load();
        var exe = Process.GetCurrentProcess().MainModule?.FileName
                  ?? Environment.ProcessPath
                  ?? "QuickActions.exe";
        RegistryInstaller.Apply(config, exe);
    }
}
