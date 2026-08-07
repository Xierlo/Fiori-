using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SapExplorer.Models;
using SapExplorer.Services;
using SapExplorer.ViewModels;

namespace SapExplorer.Views.Pages;

/// <summary>
/// Fiori 应用编辑器页面 - VSCode 风格代码编辑与文件树
/// </summary>
public partial class FioriEditorPage : UserControl
{
    private FioriEditorViewModel? _vm;

    public FioriEditorPage()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        CodeEditor.TextChanged += OnCodeEditorTextChanged;

        // 通过 Loaded/Unloaded 配对订阅，避免页面复用（DataTemplate）时
        // 重新进入后丢失主题刷新。
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        HighlightingThemeService.ThemeChanged += OnThemeChanged;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        HighlightingThemeService.ThemeChanged -= OnThemeChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is FioriEditorViewModel vm)
        {
            _vm = vm;
            vm.PropertyChanged += (s, args) =>
            {
                if (args.PropertyName == nameof(vm.FileContent))
                {
                    if (CodeEditor.Text != vm.FileContent)
                    {
                        CodeEditor.Text = vm.FileContent ?? string.Empty;
                        UpdateSyntaxHighlighting(vm.SelectedFile?.Name);
                    }
                }
                if (args.PropertyName == nameof(vm.IsFileReadOnly))
                {
                    CodeEditor.IsReadOnly = vm.IsFileReadOnly;
                }
            };

            // 首次绑定：同步一次编辑器外观与高亮
            ApplyEditorTheme();
            UpdateSyntaxHighlighting(vm.SelectedFile?.Name);
        }
    }

    private void OnCodeEditorTextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null && _vm.FileContent != CodeEditor.Text)
        {
            _vm.FileContent = CodeEditor.Text;
        }
    }

    private void OnThemeChanged()
    {
        UpdateSyntaxHighlighting(_vm?.SelectedFile?.Name);
        ApplyEditorTheme();
    }

    private void UpdateSyntaxHighlighting(string? fileName)
    {
        CodeEditor.SyntaxHighlighting = HighlightingThemeService.GetDefinition(fileName);
    }

    /// <summary>
    /// 应用当前主题到编辑器背景/前景/行号色
    /// Background/Foreground/LineNumbersForeground 已在 XAML 中通过 DynamicResource 绑定，
    /// 此处仅需触发 TextArea 重绘以刷新缓存的画笔引用。
    /// </summary>
    private void ApplyEditorTheme()
    {
        CodeEditor.TextArea.TextView.Redraw();
    }

    /// <summary>
    /// TreeView 选中项变化 - 更新 ViewModel 中的 SelectedFile
    /// </summary>
    private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is FioriEditorViewModel vm)
        {
            vm.SelectedFile = e.NewValue as AppFile;
        }
    }

    /// <summary>
    /// TreeView 节点展开事件 - 触发目录懒加载
    /// </summary>
    private void TreeViewItem_Expanded(object sender, RoutedEventArgs e)
    {
        if (sender is TreeViewItem { DataContext: AppFile folder } && DataContext is FioriEditorViewModel vm)
        {
            _ = vm.ExpandFolderAsync(folder);
        }
    }
}
