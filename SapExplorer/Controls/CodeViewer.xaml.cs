using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit.Highlighting;
using SapExplorer.Services;

namespace SapExplorer.Controls;

/// <summary>
/// 只读代码视图控件。封装 AvalonEdit TextEditor，按文件名自动应用语法高亮，
/// 并在深浅主题切换时自动刷新 token 配色与重绘。用于各只读代码预览面板。
/// </summary>
public partial class CodeViewer : UserControl
{
    /// <summary>显示的代码文本（OneWay 绑定）</summary>
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(
            nameof(Text),
            typeof(string),
            typeof(CodeViewer),
            new FrameworkPropertyMetadata(
                string.Empty,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsMeasure,
                OnTextChanged));

    /// <summary>用于判定语法高亮类型的文件名（如 metadata.xml、xxx.clas.abap）</summary>
    public static readonly DependencyProperty FileNameProperty =
        DependencyProperty.Register(
            nameof(FileName),
            typeof(string),
            typeof(CodeViewer),
            new FrameworkPropertyMetadata(null, OnFileNameChanged));

    /// <summary>是否显示行号</summary>
    public static readonly DependencyProperty ShowLineNumbersProperty =
        DependencyProperty.Register(
            nameof(ShowLineNumbers),
            typeof(bool),
            typeof(CodeViewer),
            new FrameworkPropertyMetadata(false, OnShowLineNumbersChanged));

    private bool _suppressTextChanged;

    public CodeViewer()
    {
        InitializeComponent();

        // 通过 Loaded/Unloaded 配对订阅，避免页面复用（DataTemplate）时
        // 重新进入后丢失主题刷新。静态事件需确保取消订阅，防止实例泄漏。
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

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string? FileName
    {
        get => (string?)GetValue(FileNameProperty);
        set => SetValue(FileNameProperty, value);
    }

    public bool ShowLineNumbers
    {
        get => (bool)GetValue(ShowLineNumbersProperty);
        set => SetValue(ShowLineNumbersProperty, value);
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CodeViewer viewer && !viewer._suppressTextChanged)
        {
            var text = e.NewValue as string ?? string.Empty;
            if (viewer.Editor.Text != text)
            {
                viewer._suppressTextChanged = true;
                viewer.Editor.Text = text;
                viewer._suppressTextChanged = false;
            }
        }
    }

    private static void OnFileNameChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CodeViewer viewer)
            viewer.ApplyHighlighting();
    }

    private static void OnShowLineNumbersChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CodeViewer viewer)
            viewer.Editor.ShowLineNumbers = (bool)e.NewValue;
    }

    private void ApplyHighlighting()
    {
        Editor.SyntaxHighlighting = HighlightingThemeService.GetDefinition(FileName);
    }

    private void OnThemeChanged()
    {
        // 重新应用高亮（已缓存的定义颜色已被服务原地改色）并强制重绘
        ApplyHighlighting();
        Editor.TextArea.TextView.Redraw();
    }
}
