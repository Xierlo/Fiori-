using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Wpf.Ui.Controls;
using SapExplorer.ViewModels;
using SapExplorer.Views.Dialogs;
using SapExplorer.Services;
using SapExplorer.Models;

namespace SapExplorer;

/// <summary>
/// 主窗口 - SAP Explorer 入口
/// </summary>
public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private readonly AppearanceSettingsService _appearanceService;

    public MainWindow(MainViewModel viewModel, AppearanceSettingsService appearanceService)
    {
        _viewModel = viewModel;
        _appearanceService = appearanceService;
        DataContext = viewModel;

        InitializeComponent();

        // 注册登录事件
        _viewModel.RequestLogin += OnRequestLogin;

        // 注册系统配置对话框事件
        _viewModel.RequestSystemConfigDialog += OnRequestSystemConfigDialog;

        // 注册外观设置对话框事件
        _viewModel.RequestAppearanceSettingsDialog += OnRequestAppearanceSettingsDialog;

        // 工作区状态持久化：启动恢复 + 关闭保存
        Loaded += OnWindowLoaded;
        Closing += OnWindowClosing;
    }

    /// <summary>
    /// 窗口加载完成后恢复上次工作区状态，并应用外观设置
    /// </summary>
    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.RestoreStateAsync();

        // 加载并应用外观设置
        ApplyAppearanceSettings(_appearanceService.Load(App.CurrentThemeName));
    }

    /// <summary>
    /// 窗口关闭时保存当前工作区状态
    /// </summary>
    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        _viewModel.SaveCurrentState();
    }

    /// <summary>
    /// 弹出登录对话框（带已保存凭据预填充）
    /// </summary>
    private Task<(string username, string password, bool rememberPassword, bool confirmed)> OnRequestLogin(
        Models.SapSystem system, string savedUsername, string savedPassword, bool savedRemember)
    {
        var dialog = new LoginDialog(system, savedUsername, savedPassword, savedRemember)
        {
            Owner = this
        };

        var result = dialog.ShowDialog();
        if (result == true)
        {
            return Task.FromResult((dialog.Username, dialog.Password, dialog.RememberPassword, true));
        }

        return Task.FromResult((string.Empty, string.Empty, false, false));
    }

    /// <summary>
    /// 弹出 SAP 系统配置对话框
    /// </summary>
    private Task<bool> OnRequestSystemConfigDialog()
    {
        var dialog = new SystemConfigDialog(_viewModel.Systems)
        {
            Owner = this
        };

        var result = dialog.ShowDialog();
        return Task.FromResult(result == true);
    }

    /// <summary>
    /// 弹出外观设置对话框（支持实时预览回调）
    /// </summary>
    private Task<bool> OnRequestAppearanceSettingsDialog()
    {
        var dialog = new AppearanceSettingsDialog(
            _appearanceService,
            App.CurrentThemeName,
            settings => ApplyAppearanceSettings(settings))
        {
            Owner = this
        };

        var result = dialog.ShowDialog();
        return Task.FromResult(result == true);
    }

    /// <summary>
    /// 导航到 Fiori 应用
    /// </summary>
    private void NavFioriApps_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.NavigateToFioriAppsCommand.Execute(null);
    }

    /// <summary>
    /// 导航到 OData 服务
    /// </summary>
    private void NavODataServices_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.NavigateToODataServicesCommand.Execute(null);
    }

    /// <summary>
    /// 登出按钮
    /// </summary>
    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.LogoutCommand.Execute(null);
    }

    // ========================================================================
    // 外观设置应用：将 AppearanceSettings 应用到窗口及全局资源
    // ========================================================================

    /// <summary>
    /// 应用外观设置到主窗口及全局资源
    /// 由启动加载、对话框实时预览回调、恢复默认共同调用
    /// </summary>
    public void ApplyAppearanceSettings(AppearanceSettings settings)
    {
        var resources = Application.Current.Resources;

        // 1. 透明度资源（CardStyle/NestedCardStyle 和 TextEditor 通过 DynamicResource 绑定）
        resources["AppearancePanelOpacity"] = settings.PanelOpacity;
        resources["AppearanceCodeBlockOpacity"] = settings.CodeBlockOpacity;

        // 2. 背景底色层
        var bgColor = AppearanceSettingsService.ParseColor(settings.BackgroundColor);
        BackgroundColorLayer.Background = new SolidColorBrush(bgColor);
        BackgroundColorLayer.Opacity = settings.BackgroundOpacity;

        // 3. 背景图片层（支持相对路径，自动回退到随应用打包的背景图）
        var resolvedImagePath = AppearanceSettingsService.ResolveBackgroundImagePath(settings.BackgroundImagePath);
        if (!string.IsNullOrEmpty(resolvedImagePath))
        {
            try
            {
                var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(resolvedImagePath);
                bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.EndInit();

                var brush = new ImageBrush(bitmap)
                {
                    Stretch = Stretch.UniformToFill,
                    Opacity = settings.BackgroundOpacity
                };
                BackgroundImageLayer.Background = brush;

                // 面板背景模糊：为背景图片层添加模糊效果（Acrylic 风格）
                if (settings.PanelBackgroundBlur)
                {
                    BackgroundImageLayer.Effect = new BlurEffect
                    {
                        Radius = 20,
                        KernelType = KernelType.Gaussian
                    };
                }
                else
                {
                    BackgroundImageLayer.Effect = null;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainWindow] 背景图片加载失败: {ex.Message}");
                BackgroundImageLayer.Background = null;
                BackgroundImageLayer.Effect = null;
            }
        }
        else
        {
            BackgroundImageLayer.Background = null;
            BackgroundImageLayer.Effect = null;
        }

        // 4. 自动反色：根据背景亮度计算文字颜色并覆盖资源
        if (settings.AutoInvertTextColor)
        {
            var (btnHex, editorHex) = AppearanceSettingsService.ComputeAutoInvertColors(
                resolvedImagePath, settings.BackgroundColor);

            resources["AppearanceButtonTextColor"] = new SolidColorBrush(
                AppearanceSettingsService.ParseColor(btnHex));
            resources["AppearanceEditorFontColor"] = new SolidColorBrush(
                AppearanceSettingsService.ParseColor(editorHex));
        }
        else
        {
            // 使用用户设置的文字颜色
            resources["AppearanceButtonTextColor"] = new SolidColorBrush(
                AppearanceSettingsService.ParseColor(settings.ButtonTextColor));
            resources["AppearanceEditorFontColor"] = new SolidColorBrush(
                AppearanceSettingsService.ParseColor(settings.EditorFontColor));
        }
    }
}
