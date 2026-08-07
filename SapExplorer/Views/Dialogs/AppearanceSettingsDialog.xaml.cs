using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SapExplorer.Models;
using SapExplorer.Services;

namespace SapExplorer.Views.Dialogs;

/// <summary>
/// 外观设置对话框 - 提供背景图片、底色、透明度、模糊、文字颜色等自定义选项
/// 支持实时预览：所有变更立即通过回调应用到主窗口
/// </summary>
public partial class AppearanceSettingsDialog : Window
{
    private readonly AppearanceSettingsService _service;
    private readonly string _currentThemeName;
    private readonly Action<AppearanceSettings>? _previewCallback;

    /// <summary>对话框编辑中的设置（点击"完成"时保存）</summary>
    private AppearanceSettings _settings;

    /// <summary>标记正在程序化设置控件值，避免触发预览回调</summary>
    private bool _isInitializing = true;

    /// <summary>
    /// 创建外观设置对话框
    /// </summary>
    /// <param name="service">外观设置服务</param>
    /// <param name="currentThemeName">当前主题名称（Dark/Light/GreenLight）</param>
    /// <param name="previewCallback">实时预览回调，每次设置变更时调用</param>
    public AppearanceSettingsDialog(
        AppearanceSettingsService service,
        string currentThemeName,
        Action<AppearanceSettings>? previewCallback = null)
    {
        _service = service;
        _currentThemeName = currentThemeName;
        _previewCallback = previewCallback;
        _settings = service.Current;

        InitializeComponent();
        LoadSettingsToControls();
        _isInitializing = false;
    }

    /// <summary>
    /// 将当前设置加载到各控件
    /// </summary>
    private void LoadSettingsToControls()
    {
        // 背景图片
        var imagePath = _settings.BackgroundImagePath;
        BackgroundFileNameText.Text = string.IsNullOrEmpty(imagePath)
            ? "未选择图片"
            : Path.GetFileName(imagePath);

        // 背景底色
        UpdateColorPreview(BackgroundColorPreview, _settings.BackgroundColor);

        // 透明度滑块（值 0-1 → 0-100）
        BackgroundOpacitySlider.Value = _settings.BackgroundOpacity * 100;
        PanelOpacitySlider.Value = _settings.PanelOpacity * 100;
        CodeBlockOpacitySlider.Value = _settings.CodeBlockOpacity * 100;
        UpdateOpacityLabels();

        // 开关
        AutoInvertToggle.IsChecked = _settings.AutoInvertTextColor;
        PanelBlurToggle.IsChecked = _settings.PanelBackgroundBlur;

        // 文字颜色
        UpdateColorPreview(ButtonTextColorPreview, _settings.ButtonTextColor);
        UpdateColorPreview(EditorFontColorPreview, _settings.EditorFontColor);
    }

    /// <summary>
    /// 更新颜色预览 Border 的背景色
    /// </summary>
    private void UpdateColorPreview(Border preview, string hex)
    {
        try
        {
            var color = AppearanceSettingsService.ParseColor(hex);
            preview.Background = new SolidColorBrush(color);
        }
        catch
        {
            preview.Background = Brushes.Transparent;
        }
    }

    /// <summary>
    /// 更新三个透明度百分比标签
    /// </summary>
    private void UpdateOpacityLabels()
    {
        BackgroundOpacityValue.Text = $"{(int)BackgroundOpacitySlider.Value}%";
        PanelOpacityValue.Text = $"{(int)PanelOpacitySlider.Value}%";
        CodeBlockOpacityValue.Text = $"{(int)CodeBlockOpacitySlider.Value}%";
    }

    /// <summary>
    /// 将当前控件值同步到 _settings 并触发实时预览
    /// </summary>
    private void SyncToSettings()
    {
        _settings.BackgroundOpacity = BackgroundOpacitySlider.Value / 100.0;
        _settings.PanelOpacity = PanelOpacitySlider.Value / 100.0;
        _settings.CodeBlockOpacity = CodeBlockOpacitySlider.Value / 100.0;
        _settings.AutoInvertTextColor = AutoInvertToggle.IsChecked == true;
        _settings.PanelBackgroundBlur = PanelBlurToggle.IsChecked == true;

        // 自动反色时覆盖文字颜色（使用解析后的实际路径计算亮度）
        if (_settings.AutoInvertTextColor)
        {
            var resolvedImagePath = AppearanceSettingsService.ResolveBackgroundImagePath(_settings.BackgroundImagePath);
            var (btnColor, editorColor) = AppearanceSettingsService.ComputeAutoInvertColors(
                resolvedImagePath, _settings.BackgroundColor);
            _settings.ButtonTextColor = btnColor;
            _settings.EditorFontColor = editorColor;
            UpdateColorPreview(ButtonTextColorPreview, btnColor);
            UpdateColorPreview(EditorFontColorPreview, editorColor);
        }

        if (!_isInitializing)
            _previewCallback?.Invoke(_settings);
    }

    // ========================================================================
    // 背景素材
    // ========================================================================

    private void SelectImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择背景图片",
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp|所有文件|*.*",
            FilterIndex = 1
        };

        if (dialog.ShowDialog() == true)
        {
            _settings.BackgroundImagePath = dialog.FileName;
            BackgroundFileNameText.Text = Path.GetFileName(dialog.FileName);
            SyncToSettings();
        }
    }

    private void ClearImage_Click(object sender, RoutedEventArgs e)
    {
        _settings.BackgroundImagePath = null;
        BackgroundFileNameText.Text = "未选择图片";
        SyncToSettings();
    }

    // ========================================================================
    // 背景底色
    // ========================================================================

    private void SelectBackgroundColor_Click(object sender, RoutedEventArgs e)
    {
        var color = ShowColorDialog(_settings.BackgroundColor);
        if (color.HasValue)
        {
            var hex = AppearanceSettingsService.ColorToHex(color.Value);
            _settings.BackgroundColor = hex;
            UpdateColorPreview(BackgroundColorPreview, hex);
            SyncToSettings();
        }
    }

    // ========================================================================
    // 透明度滑块
    // ========================================================================

    private void BackgroundOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        UpdateOpacityLabels();
        SyncToSettings();
    }

    private void PanelOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        UpdateOpacityLabels();
        SyncToSettings();
    }

    private void CodeBlockOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        UpdateOpacityLabels();
        SyncToSettings();
    }

    // ========================================================================
    // 开关
    // ========================================================================

    private void AutoInvert_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        SyncToSettings();
    }

    private void PanelBlur_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        SyncToSettings();
    }

    // ========================================================================
    // 文字颜色
    // ========================================================================

    private void SelectButtonTextColor_Click(object sender, RoutedEventArgs e)
    {
        // 自动反色模式下文字颜色由系统计算，不允许手动修改
        if (AutoInvertToggle.IsChecked == true)
        {
            System.Windows.MessageBox.Show(
                "自动反色显示已开启，文字颜色由系统根据背景亮度自动计算。\n请先关闭自动反色再手动设置文字颜色。",
                "提示",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var color = ShowColorDialog(_settings.ButtonTextColor);
        if (color.HasValue)
        {
            var hex = AppearanceSettingsService.ColorToHex(color.Value);
            _settings.ButtonTextColor = hex;
            UpdateColorPreview(ButtonTextColorPreview, hex);
            SyncToSettings();
        }
    }

    private void SelectEditorFontColor_Click(object sender, RoutedEventArgs e)
    {
        if (AutoInvertToggle.IsChecked == true)
        {
            System.Windows.MessageBox.Show(
                "自动反色显示已开启，文字颜色由系统根据背景亮度自动计算。\n请先关闭自动反色再手动设置文字颜色。",
                "提示",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var color = ShowColorDialog(_settings.EditorFontColor);
        if (color.HasValue)
        {
            var hex = AppearanceSettingsService.ColorToHex(color.Value);
            _settings.EditorFontColor = hex;
            UpdateColorPreview(EditorFontColorPreview, hex);
            SyncToSettings();
        }
    }

    // ========================================================================
    // 底部操作区
    // ========================================================================

    private void ResetDefault_Click(object sender, RoutedEventArgs e)
    {
        _settings = _service.GetDefaults(_currentThemeName);
        _isInitializing = true;
        LoadSettingsToControls();
        _isInitializing = false;
        _previewCallback?.Invoke(_settings);
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        _service.Save(_settings);
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    // ========================================================================
    // WinForms ColorDialog 封装（使用完全限定名避免命名空间冲突）
    // ========================================================================

    /// <summary>
    /// 弹出系统颜色选择对话框，返回选中的 Color（取消则返回 null）
    /// </summary>
    private static Color? ShowColorDialog(string currentHex)
    {
        try
        {
            var currentColor = AppearanceSettingsService.ParseColor(currentHex);
            using var dialog = new System.Windows.Forms.ColorDialog
            {
                AllowFullOpen = true,
                AnyColor = true,
                SolidColorOnly = false,
                Color = System.Drawing.Color.FromArgb(currentColor.R, currentColor.G, currentColor.B)
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                var c = dialog.Color;
                return Color.FromRgb(c.R, c.G, c.B);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppearanceSettingsDialog] 颜色选择失败: {ex.Message}");
        }

        return null;
    }
}
