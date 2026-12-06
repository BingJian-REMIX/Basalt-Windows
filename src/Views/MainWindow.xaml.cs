using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Basalt.Models;
using Basalt.ViewModels;

namespace Basalt;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();

    // TDesign Icons 路径：sunny / moon / fullscreen / fullscreen-exit。
    private static readonly Geometry SunGeometry = Geometry.Parse(
        "M17 12C17 14.7614 14.7614 17 12 17C9.23858 17 7 14.7614 7 12C7 9.23858 9.23858 7 12 7C14.7614 7 17 9.23858 17 12Z " +
        "M12 21V22M12 2V3M3 12H2M22 12H21M5.63603 18.3635L4.92892 19.0706M19.0711 4.92848L18.364 5.63559M5.63601 5.63563L4.9289 4.92852M19.071 19.0707L18.3639 18.3636");
    private static readonly Geometry MoonGeometry = Geometry.Parse(
        "M20.5387 14.8522C20.0408 14.9492 19.5263 15 19 15C14.5817 15 11 11.4183 11 7C11 5.54296 11.3194 4.17663 12 3C7.02944 3 3 7.02944 3 12C3 16.9706 7.02944 21 12 21C15.9737 21 19.3459 18.4248 20.5387 14.8522Z");
    private static readonly Geometry MaximizeGeometry = Geometry.Parse(
        "M6.34315 17.6569L17.6569 6.34314M18.5 11V5.5H13M5.5 13V18.5H11");
    private static readonly Geometry RestoreGeometry = Geometry.Parse(
        "M10.5 19V13.5H5.00001M5 19L9.66655 14.3335M14.3335 9.66655L19 5M13.5 5.00001V10.5H19");

    /// <summary>最近一次右键命中的行（右键目标未必是当前选中行）。</summary>
    private FileItem? _contextItem;

    public MainWindow()
    {
        DataContext = _vm;
        InitializeComponent();
        ThemeIcon.Data = ((App)Application.Current).IsDarkTheme ? SunGeometry : MoonGeometry;
        MaximizeIcon.Data = WindowState == WindowState.Maximized ? RestoreGeometry : MaximizeGeometry;
        // ContextMenu 不在窗口视觉树里，绑定源不会自动继承；显式给一次 DataContext，
        // 菜单内的 Command 绑定（刷新 / 返回上级 / 深度清理）才会生效。
        if (FileGrid.ContextMenu != null) FileGrid.ContextMenu.DataContext = _vm;
        _vm.PropertyChanged += Vm_PropertyChanged;
    }

    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentPath))
            Title = string.IsNullOrEmpty(_vm.CurrentPath) || _vm.CurrentPath == "未挂载"
                ? "Basalt — 虚拟磁盘管理器"
                : $"Basalt — {_vm.CurrentPath}";
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        else if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Maximize_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    protected override void OnStateChanged(EventArgs e)
    {
        MaximizeIcon.Data = WindowState == WindowState.Maximized ? RestoreGeometry : MaximizeGeometry;
        base.OnStateChanged(e);
    }

    // 窗口关闭时安全卸载 VHD，确保盘符消失
    protected override void OnClosing(CancelEventArgs e)
    {
        _vm.UnmountOnExit();
        base.OnClosing(e);
    }

    private void ThemeToggle_Click(object sender, RoutedEventArgs e)
    {
        var app = (App)Application.Current;
        app.ToggleTheme();
        ThemeIcon.Data = app.IsDarkTheme ? SunGeometry : MoonGeometry;
    }

    // ==================== 左侧目录树 ====================

    private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is FolderNode node)
        {
            node.IsExpanded = true; // 点击节点即展开
            _vm.SelectedFolder = node;
        }
    }

    // ==================== 右侧文件列表 ====================

    /// <summary>双击：目录 → 进入；文件 → 内部预览分发器（容器 → 展开浏览）。</summary>
    private void FileGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var item = ResolveItemUnderMouse(e.OriginalSource) ?? _vm.SelectedFile;
        if (item == null) return;
        _vm.OpenItem(item);
    }

    private void FileGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = e.AddedItems.OfType<FileItem>().ToList();
        _vm.UpdateSelectionSummary(selected);
    }

    /// <summary>Enter 键：目录进入；文件打开。</summary>
    private void FileGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _vm.SelectedFile == null) return;
        _vm.OpenItem(_vm.SelectedFile);
        e.Handled = true;
    }

    /// <summary>从鼠标位置的视觉树回溯到 DataGridRow，取出其绑定的数据项。</summary>
    private static FileItem? ResolveItemUnderMouse(object? originalSource)
    {
        if (originalSource is not DependencyObject obj) return null;
        while (obj != null && obj is not DataGridRow)
            obj = VisualTreeHelper.GetParent(obj);
        return (obj as DataGridRow)?.Item as FileItem;
    }

    // ==================== 面包屑 ====================

    private void Breadcrumb_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string path })
            _vm.NavigateTo(path);
    }

    // ==================== 右键菜单 ====================

    private void OpenContext_Click(object sender, RoutedEventArgs e)
    {
        var item = ContextItem();
        if (item != null) _vm.OpenItem(item);
    }

    /// <summary>右键"预览"：跳过容器展开，强制内部预览窗口。</summary>
    private void PreviewContext_Click(object sender, RoutedEventArgs e)
        => _vm.PreviewItem(ContextItem());

    /// <summary>右键"导出到 Chert 工作目录"。</summary>
    private void ExportChertContext_Click(object sender, RoutedEventArgs e)
        => _vm.ExportToChert(ContextItem());

    /// <summary>右键"生成虚拟磁盘"。</summary>
    private void GenerateVhdxContext_Click(object sender, RoutedEventArgs e)
    {
        var item = ContextItem();
        if (item != null && !item.IsDirectory) _vm.GenerateVhdx(item);
    }

    /// <summary>右键"展开为容器"：把选中的归档文件在 Basalt 内直接展开浏览。</summary>
    private void ExpandContext_Click(object sender, RoutedEventArgs e)
    {
        var item = ContextItem();
        if (item == null || item.IsDirectory) return;
        _vm.ExpandAsContainer(item);
    }

    private void ExtractContext_Click(object sender, RoutedEventArgs e)
    {
        var item = ContextItem();
        if (item == null || item.IsParentEntry) return;
        _vm.SelectedFile = item;
        _vm.ExtractCommand.Execute(null);   // ViewModel 内按文件 / 文件夹分流
    }

    private void PropertiesContext_Click(object sender, RoutedEventArgs e)
    {
        var item = ContextItem();
        if (item != null) ShowProperties(item);
    }

    /// <summary>取右键点击的那一行（优先于当前选中行）。</summary>
    private FileItem? ContextItem() => _contextItem ?? _vm.SelectedFile;

    /// <summary>右键时记录被右击的行 —— 右键目标未必是选中行。</summary>
    private void FileGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _contextItem = ResolveItemUnderMouse(e.OriginalSource);
    }

    // ==================== 属性窗口 ====================

    private void ShowProperties(FileItem item)
    {
        var meta = _vm.GetMetadata(item);
        if (meta == null) return;

        var win = new PropertiesWindow(meta, item.IconSource) { Owner = this };
        win.ShowDialog();
    }
}
