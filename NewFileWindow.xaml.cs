using System.IO;
using System.Text;
using System.Windows;

namespace QuickActions;

/// <summary>Editor popup for creating a new (text/script) file in the target folder.</summary>
public partial class NewFileWindow : Window
{
    private readonly string _folder;

    public NewFileWindow(string title, string folder, string defaultName, string defaultContent, bool useLf)
    {
        InitializeComponent();
        _folder = folder;
        Title = string.IsNullOrWhiteSpace(title) ? "新建文件" : title;
        NameBox.Text = defaultName;
        ContentBox.Text = defaultContent;
        LfCheck.IsChecked = useLf;
        TargetText.Text = "将创建到：" + folder;

        Loaded += (_, _) =>
        {
            NameBox.Focus();
            // Pre-select the name part (before the extension) for quick renaming.
            var dot = NameBox.Text.LastIndexOf('.');
            if (dot > 0) NameBox.Select(0, dot);
            else NameBox.SelectAll();
        };
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show("请输入文件名。", "新建文件", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageBox.Show("文件名包含非法字符。", "新建文件", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var path = Path.Combine(_folder, name);
        if (File.Exists(path) &&
            MessageBox.Show($"“{name}”已存在，是否覆盖？", "新建文件",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        try
        {
            var text = ContentBox.Text;
            text = LfCheck.IsChecked == true
                ? text.Replace("\r\n", "\n").Replace("\r", "\n")   // LF
                : text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n"); // normalize to CRLF
            File.WriteAllText(path, text, new UTF8Encoding(false)); // UTF-8 without BOM
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show("保存失败：\n" + ex.Message, "新建文件", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
