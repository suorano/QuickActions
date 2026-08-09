using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using QuickActions.Models;
using QuickActions.Services;

namespace QuickActions;

public partial class MainWindow : Window
{
    private readonly AppConfig _config;
    private object? _selected;

    public static readonly DependencyProperty ShowHelpProperty =
        DependencyProperty.Register(nameof(ShowHelp), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    /// <summary>Toggles the per-field help text in the editor (bound to the toolbar toggle).</summary>
    public bool ShowHelp
    {
        get => (bool)GetValue(ShowHelpProperty);
        set => SetValue(ShowHelpProperty, value);
    }

    private FunctionConfig? CurrentFunction => _selected as FunctionConfig;

    public MainWindow()
    {
        InitializeComponent();
        _config = ConfigStore.Load();
        DataContext = _config;
        Tree.ItemsSource = _config.Groups;
        ConfigPathText.Text = "配置文件：" + ConfigStore.ConfigPath;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            BtnApply.Content = "✓ 应用到 Win11 一级右键菜单";
        ShowEmptyEditor();
        UpdateInstallStatus();
    }

    // ----- selection -----

    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        _selected = e.NewValue;
        if (_selected == null) { ShowEmptyEditor(); return; }
        Editor.ContentTemplate = null;     // fall back to implicit DataType templates
        Editor.Content = _selected;
    }

    private void ShowEmptyEditor()
    {
        Editor.ContentTemplate = (DataTemplate)Editor.Resources["Empty"];
        Editor.Content = new object();
    }

    // ----- structural edits -----

    private void OnAddGroup(object sender, RoutedEventArgs e)
    {
        var g = new GroupConfig();
        _config.Groups.Add(g);
        SelectInTree(g);
    }

    private void OnAddFunction(object sender, RoutedEventArgs e)
    {
        var group = TargetGroup();
        if (group == null)
        {
            MessageBox.Show("请先创建一个分组。", "快捷操作");
            return;
        }
        var f = new FunctionConfig();
        group.Functions.Add(f);
        SelectInTree(f);
    }

    // Right-click selects the item under the cursor first, so context-menu/duplicate
    // acts on what was clicked (WPF TreeView doesn't select on right-click by default).
    private void OnTreeRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var dep = e.OriginalSource as DependencyObject;
        while (dep != null && dep is not TreeViewItem)
            dep = System.Windows.Media.VisualTreeHelper.GetParent(dep);
        if (dep is TreeViewItem tvi)
            tvi.IsSelected = true;
    }

    private void OnDuplicate(object sender, RoutedEventArgs e)
    {
        switch (_selected)
        {
            case FunctionConfig f:
                var parent = FindParentGroup(f);
                if (parent == null) return;
                var cf = ConfigStore.Duplicate(f);
                cf.Label = f.Label + " - 副本";
                parent.Functions.Insert(parent.Functions.IndexOf(f) + 1, cf);
                SelectInTree(cf);
                break;
            case GroupConfig g:
                var cg = ConfigStore.Duplicate(g);
                cg.Label = g.Label + " - 副本";
                _config.Groups.Insert(_config.Groups.IndexOf(g) + 1, cg);
                SelectInTree(cg);
                break;
            default:
                MessageBox.Show("请先选择要复制的分组或功能。", "快捷操作");
                break;
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        switch (_selected)
        {
            case GroupConfig g:
                if (Confirm($"删除分组“{g.Label}”及其下所有功能？"))
                {
                    _config.Groups.Remove(g);
                    ShowEmptyEditor();
                }
                break;
            case FunctionConfig f:
                var parent = FindParentGroup(f);
                if (parent != null && Confirm($"删除功能“{f.Label}”？"))
                {
                    parent.Functions.Remove(f);
                    ShowEmptyEditor();
                }
                break;
            default:
                MessageBox.Show("请先选择要删除的分组或功能。", "快捷操作");
                break;
        }
    }

    private void OnMoveUp(object sender, RoutedEventArgs e) => Move(-1);
    private void OnMoveDown(object sender, RoutedEventArgs e) => Move(+1);

    private void Move(int delta)
    {
        switch (_selected)
        {
            case GroupConfig g:
                MoveIn(_config.Groups, g, delta);
                break;
            case FunctionConfig f:
                var parent = FindParentGroup(f);
                if (parent != null) MoveIn(parent.Functions, f, delta);
                break;
        }
        if (_selected != null) SelectInTree(_selected);
    }

    private static void MoveIn<T>(ObservableCollection<T> list, T item, int delta)
    {
        var i = list.IndexOf(item);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= list.Count) return;
        list.Move(i, j);
    }

    // ----- browse / test / import-export -----

    private static string? PickFile(string filter)
    {
        var d = new OpenFileDialog { Filter = filter, CheckFileExists = true };
        return d.ShowDialog() == true ? d.FileName : null;
    }

    private static string? PickFolder()
    {
        using var d = new System.Windows.Forms.FolderBrowserDialog { UseDescriptionForTitle = true, Description = "选择文件夹" };
        return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null;
    }

    private const string ExeFilter = "可执行文件|*.exe;*.bat;*.cmd|所有文件|*.*";
    private const string IconFilter = "图标/程序|*.ico;*.exe;*.dll|所有文件|*.*";

    private void OnBrowseExe(object sender, RoutedEventArgs e)
    { if (CurrentFunction is { } f && PickFile(ExeFilter) is { } p) f.ExePath = p; }

    private void OnBrowseLauncher(object sender, RoutedEventArgs e)
    { if (CurrentFunction is { } f && PickFile(ExeFilter) is { } p) f.LauncherExe = p; }

    private void OnBrowseMsysRoot(object sender, RoutedEventArgs e)
    { if (CurrentFunction is { } f && PickFolder() is { } p) f.MsysRoot = p; }

    private void OnBrowseWorkingDir(object sender, RoutedEventArgs e)
    { if (CurrentFunction is { } f && PickFolder() is { } p) f.WorkingDir = p; }

    private void OnBrowseIconFunc(object sender, RoutedEventArgs e)
    { if (CurrentFunction is { } f && PickFile(IconFilter) is { } p) f.Icon = p; }

    private void OnBrowseIconGroup(object sender, RoutedEventArgs e)
    { if (_selected is GroupConfig g && PickFile(IconFilter) is { } p) g.Icon = p; }

    private void OnTestRun(object sender, RoutedEventArgs e)
    {
        if (CurrentFunction is not { } f) return;
        var folder = PickFolder();
        if (folder == null) return;
        ActionRunner.Run(f, folder);
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var d = new SaveFileDialog { Filter = "JSON 配置|*.json", FileName = "quickactions-config.json" };
        if (d.ShowDialog() != true) return;
        try { ConfigStore.SaveTo(_config, d.FileName); Flash("已导出配置"); }
        catch (Exception ex) { MessageBox.Show("导出失败：\n" + ex.Message, "快捷操作", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "JSON 配置|*.json|所有文件|*.*", CheckFileExists = true };
        if (d.ShowDialog() != true) return;
        if (!Confirm("导入将替换当前所有分组和功能，确定继续？")) return;
        try
        {
            var imported = ConfigStore.LoadFrom(d.FileName);
            _config.RootLabel = imported.RootLabel;
            _config.RootIcon = imported.RootIcon;
            _config.Groups.Clear();
            foreach (var g in imported.Groups) _config.Groups.Add(g);
            ShowEmptyEditor();
            Flash("已导入（记得点“保存配置”再“应用到右键菜单”）");
        }
        catch (Exception ex)
        {
            MessageBox.Show("导入失败：\n" + ex.Message, "快捷操作", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ----- toolbar actions -----

    private void OnSave(object sender, RoutedEventArgs e)
    {
        try
        {
            ConfigStore.Save(_config);
            Flash("已保存配置");
        }
        catch (Exception ex)
        {
            MessageBox.Show("保存失败：\n" + ex.Message, "快捷操作", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        try
        {
            ConfigStore.Save(_config);
            var exe = Environment.ProcessPath ?? "QuickActions.exe";
            var result = RegistryInstaller.Apply(_config, exe);
            UpdateInstallStatus();
            if (result.Mode == ContextMenuInstallMode.Windows11Native)
                Flash("已应用到 Windows 11 一级右键菜单");
            else
                Flash("已应用兼容右键菜单");

            if (!string.IsNullOrWhiteSpace(result.Warning))
                MessageBox.Show(result.Warning, "快捷操作", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show("应用失败：\n" + ex.Message, "快捷操作", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        try
        {
            RegistryInstaller.Remove();
            UpdateInstallStatus();
            Flash("已从右键菜单移除");
        }
        catch (Exception ex)
        {
            MessageBox.Show("移除失败：\n" + ex.Message, "快捷操作", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void UpdateInstallStatus()
    {
        BtnRemove.IsEnabled = RegistryInstaller.IsInstalled();
    }

    private void Flash(string msg)
    {
        StatusText.Text = msg;
    }

    private static bool Confirm(string msg)
        => MessageBox.Show(msg, "快捷操作", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    // ----- helpers -----

    private GroupConfig? TargetGroup()
    {
        return _selected switch
        {
            GroupConfig g => g,
            FunctionConfig f => FindParentGroup(f),
            _ => _config.Groups.LastOrDefault()
        };
    }

    private GroupConfig? FindParentGroup(FunctionConfig f)
        => _config.Groups.FirstOrDefault(g => g.Functions.Contains(f));

    private void SelectInTree(object item)
    {
        Tree.UpdateLayout();
        if (item is FunctionConfig f)
        {
            var group = FindParentGroup(f);
            if (group != null &&
                Tree.ItemContainerGenerator.ContainerFromItem(group) is TreeViewItem gc)
            {
                gc.IsExpanded = true;
                gc.UpdateLayout();
                if (gc.ItemContainerGenerator.ContainerFromItem(f) is TreeViewItem fc)
                {
                    fc.IsSelected = true;
                    fc.BringIntoView();
                    return;
                }
            }
        }
        else if (Tree.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem gc)
        {
            gc.IsSelected = true;
            gc.BringIntoView();
            return;
        }

        // Fallback: container not realized — at least show it in the editor.
        _selected = item;
        Editor.ContentTemplate = null;
        Editor.Content = item;
    }
}
