using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using SapExplorer.Services;
using SapExplorer.ViewModels;

namespace SapExplorer;

/// <summary>
/// 应用入口 - 配置 DI 容器并启动主窗口
/// </summary>
public partial class App : Application
{
    private IServiceProvider _serviceProvider = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 全局异常处理：捕获 UI 线程未处理异常
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        var services = new ServiceCollection();

        // 服务注册
        services.AddSingleton<ISapAdtService, SapAdtService>();
        services.AddSingleton<ILocalCacheService, LocalCacheService>();
        services.AddSingleton<McpService>();
        services.AddSingleton<CredentialStore>();
        services.AddSingleton<PreviewService>();
        services.AddSingleton<WorkspaceStateService>();
        services.AddSingleton<AppearanceSettingsService>();

        // ViewModel 注册
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<FioriAppsViewModel>();
        services.AddSingleton<ODataServicesViewModel>();
        services.AddSingleton<FioriEditorViewModel>();

        // 窗口注册
        services.AddSingleton<MainWindow>();

        _serviceProvider = services.BuildServiceProvider();

        // 在显示主窗口前应用上次保存的主题，避免启动闪烁
        ApplySavedTheme();

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog("UNHANDLED", e.Exception);
        MessageBox.Show(
            $"应用发生未处理异常，已记录到 crash_log.txt:\n\n{e.Exception.Message}",
            "SAP Explorer 错误",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            WriteCrashLog("APPDOMAIN", ex);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteCrashLog("TASK", e.Exception);
        e.SetObserved();
    }

    private static void WriteCrashLog(string source, Exception ex)
    {
        try
        {
            var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash_log.txt");
            var content = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}: {ex.GetType().Name}: {ex.Message}\n" +
                          $"Stack: {ex.StackTrace}\n";
            if (ex.InnerException is not null)
                content += $"Inner: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}\n" +
                           $"InnerStack: {ex.InnerException.StackTrace}\n";
            content += new string('=', 80) + "\n";
            File.AppendAllText(logPath, content);
        }
        catch
        {
            // 日志写入失败时不再抛出
        }
    }

    // ========================================================================
    // 主题颜色管理：按主题名称更新自定义 ResourceDictionary 颜色
    // ========================================================================

    public static readonly string[] ThemeNames = ["Dark", "Light", "GreenLight"];

    public static string CurrentThemeName { get; private set; } = "Dark";

    /// <summary>
    /// 需要以 <see cref="Color"/> 形式写入 Application.Resources 的键（其余写入为 Brush）。
    /// </summary>
    private static readonly HashSet<string> ColorOnlyKeys = new(StringComparer.Ordinal)
    {
        "PrimaryColorValue",
        "PrimaryHoverColorValue",
        "PrimaryPressedColorValue",
        "AccentColorValue",
        "BrandGradientStartColor",
        "BrandGradientEndColor",
        "SystemAccentColor",
        "SystemAccentColorLight1",
        "SystemAccentColorLight2",
        "SystemAccentColorLight3",
        "SystemAccentColorDark1",
        "SystemAccentColorDark2",
        "SystemAccentColorDark3",
        "ShadowColor"
    };

    private static readonly Dictionary<string, string> LightThemeColors = new()
    {
        // 表面色（GitHub Light 风格）
        ["MainBackgroundColor"]         = "#FFFFFF",
        ["CardBackgroundColor"]         = "#F6F8FA",
        ["CardHoverBackgroundColor"]    = "#EFF2F5",
        ["CardBorderColor"]             = "#14000000",
        ["CardHoverBorderColor"]        = "#1F000000",
        ["SurfaceColor"]                = "#FFFFFF",
        ["ElevatedSurfaceColor"]        = "#EEF1F4",
        ["InputBackgroundColor"]        = "#FFFFFF",
        // 侧边栏和活动栏
        ["SidebarBackgroundColor"]      = "#F6F8FA",
        ["SidebarHoverBackgroundColor"] = "#EFF2F5",
        ["ActivityBarBackgroundColor"]  = "#EBEDF0",
        ["TitleBarBackgroundColor"]     = "#F6F8FA",
        ["StatusBarBackgroundColor"]    = "#0070F2",
        ["NavSelectedBackgroundColor"]  = "#E6EFFD",
        // 文本
        ["HeadingTextColor"]            = "#1F2328",
        ["PrimaryTextColor"]            = "#1F2328",
        ["SecondaryTextColor"]          = "#57606A",
        ["TertiaryTextColor"]           = "#818B98",
        // 语义色
        ["SuccessColor"]                = "#1A7F37",
        ["WarningColor"]                = "#9A6700",
        ["ErrorColor"]                  = "#CF222E",
        ["InfoColor"]                   = "#0969DA",
        // 品牌色（SAP 蓝）
        ["PrimaryColorValue"]           = "#0070F2",
        ["PrimaryHoverColorValue"]      = "#2D7EF5",
        ["PrimaryPressedColorValue"]    = "#005FCC",
        ["AccentColorValue"]            = "#0070F2",
        ["BrandGradientStartColor"]     = "#0070F2",
        ["BrandGradientEndColor"]       = "#00A1E4",
        ["SystemAccentColor"]           = "#0070F2",
        ["SystemAccentColorLight1"]     = "#2D7EF5",
        ["SystemAccentColorLight2"]     = "#5A98F8",
        ["SystemAccentColorLight3"]     = "#88B5FA",
        ["SystemAccentColorDark1"]      = "#005FCC",
        ["SystemAccentColorDark2"]      = "#004FA8",
        ["SystemAccentColorDark3"]      = "#003F85",
        ["BrandPrimaryColor"]           = "#0070F2",
        ["BrandSecondaryColor"]         = "#00A1E4",
        ["AccentColor"]                 = "#0070F2",
        // 交互状态
        ["HoverBackgroundColor"]        = "#EFF2F5",
        ["SelectedBackgroundColor"]     = "#E6EFFD",
        ["ScrollBarColor"]              = "#818B98",
        ["BadgeBackgroundColor"]        = "#0070F2",
        ["BadgeTextColor"]              = "#FFFFFF",
        ["InputBorderColor"]            = "#D0D7DE",
        ["TagBackgroundColor"]          = "#EEF1F4",
        ["TagTextColor"]                = "#0969DA",
        ["VersionTagBackground"]        = "#F6F8FA",
        // 其他
        ["DividerColor"]                = "#1F000000",
        ["ShadowColor"]                 = "#000000",
    };

    private static readonly Dictionary<string, string> DarkThemeColors = new()
    {
        // 表面色（深邃哑光分层）
        ["MainBackgroundColor"]         = "#0D1117",
        ["CardBackgroundColor"]         = "#161B22",
        ["CardHoverBackgroundColor"]    = "#1C2128",
        ["CardBorderColor"]             = "#0FFFFFFF",
        ["CardHoverBorderColor"]        = "#1AFFFFFF",
        ["SurfaceColor"]                = "#0D1117",
        ["ElevatedSurfaceColor"]        = "#21262D",
        ["InputBackgroundColor"]        = "#0D1117",
        // 侧边栏和活动栏
        ["SidebarBackgroundColor"]      = "#0D1117",
        ["SidebarHoverBackgroundColor"] = "#1C2128",
        ["ActivityBarBackgroundColor"]  = "#010409",
        ["TitleBarBackgroundColor"]     = "#0D1117",
        ["StatusBarBackgroundColor"]    = "#0070F2",
        ["NavSelectedBackgroundColor"]  = "#1A2733",
        // 文本（三级层级）
        ["HeadingTextColor"]            = "#FFFFFF",
        ["PrimaryTextColor"]            = "#E6EDF3",
        ["SecondaryTextColor"]          = "#8B949E",
        ["TertiaryTextColor"]           = "#6E7681",
        // 语义色
        ["SuccessColor"]                = "#00C48C",
        ["WarningColor"]                = "#FFB020",
        ["ErrorColor"]                  = "#FF3B30",
        ["InfoColor"]                   = "#58A6FF",
        // 品牌色（SAP 蓝）
        ["PrimaryColorValue"]           = "#0070F2",
        ["PrimaryHoverColorValue"]      = "#2D7EF5",
        ["PrimaryPressedColorValue"]    = "#005FCC",
        ["AccentColorValue"]            = "#0070F2",
        ["BrandGradientStartColor"]     = "#0070F2",
        ["BrandGradientEndColor"]       = "#00A1E4",
        ["SystemAccentColor"]           = "#0070F2",
        ["SystemAccentColorLight1"]     = "#2D7EF5",
        ["SystemAccentColorLight2"]     = "#5A98F8",
        ["SystemAccentColorLight3"]     = "#88B5FA",
        ["SystemAccentColorDark1"]      = "#005FCC",
        ["SystemAccentColorDark2"]      = "#004FA8",
        ["SystemAccentColorDark3"]      = "#003F85",
        ["BrandPrimaryColor"]           = "#0070F2",
        ["BrandSecondaryColor"]         = "#00A1E4",
        ["AccentColor"]                 = "#0070F2",
        // 交互状态
        ["HoverBackgroundColor"]        = "#1C2128",
        ["SelectedBackgroundColor"]     = "#1A2733",
        ["ScrollBarColor"]              = "#6E7681",
        ["BadgeBackgroundColor"]        = "#0070F2",
        ["BadgeTextColor"]              = "#FFFFFF",
        ["InputBorderColor"]            = "#30363D",
        ["TagBackgroundColor"]          = "#21262D",
        ["TagTextColor"]                = "#58A6FF",
        ["VersionTagBackground"]        = "#161B22",
        // 其他
        ["DividerColor"]                = "#14FFFFFF",
        ["ShadowColor"]                 = "#000000",
    };

    private static readonly Dictionary<string, string> GreenLightThemeColors = new()
    {
        // 表面色（清新浅绿）
        ["MainBackgroundColor"]         = "#F0F7F0",
        ["CardBackgroundColor"]         = "#FFFFFF",
        ["CardHoverBackgroundColor"]    = "#E8F5E9",
        ["CardBorderColor"]             = "#14006400",
        ["CardHoverBorderColor"]        = "#1F006400",
        ["SurfaceColor"]                = "#FFFFFF",
        ["ElevatedSurfaceColor"]        = "#E0F2E0",
        ["InputBackgroundColor"]        = "#FFFFFF",
        // 侧边栏和活动栏
        ["SidebarBackgroundColor"]      = "#E8F5E9",
        ["SidebarHoverBackgroundColor"] = "#C8E6C9",
        ["ActivityBarBackgroundColor"]  = "#C8E6C9",
        ["TitleBarBackgroundColor"]     = "#E8F5E9",
        ["StatusBarBackgroundColor"]    = "#2E7D32",
        ["NavSelectedBackgroundColor"]  = "#C8E6C9",
        // 文本
        ["HeadingTextColor"]            = "#1B5E20",
        ["PrimaryTextColor"]            = "#2E3B2E",
        ["SecondaryTextColor"]          = "#5F7A5F",
        ["TertiaryTextColor"]           = "#81A081",
        // 语义色
        ["SuccessColor"]                = "#388E3C",
        ["WarningColor"]                = "#F9A825",
        ["ErrorColor"]                  = "#D32F2F",
        ["InfoColor"]                   = "#00897B",
        // 品牌色（自然绿）
        ["PrimaryColorValue"]           = "#2E7D32",
        ["PrimaryHoverColorValue"]      = "#43A047",
        ["PrimaryPressedColorValue"]    = "#1B5E20",
        ["AccentColorValue"]            = "#00897B",
        ["BrandGradientStartColor"]     = "#2E7D32",
        ["BrandGradientEndColor"]       = "#66BB6A",
        ["SystemAccentColor"]           = "#2E7D32",
        ["SystemAccentColorLight1"]     = "#43A047",
        ["SystemAccentColorLight2"]     = "#66BB6A",
        ["SystemAccentColorLight3"]     = "#A5D6A7",
        ["SystemAccentColorDark1"]      = "#1B5E20",
        ["SystemAccentColorDark2"]      = "#145A14",
        ["SystemAccentColorDark3"]      = "#0D3D0D",
        ["BrandPrimaryColor"]           = "#2E7D32",
        ["BrandSecondaryColor"]         = "#43A047",
        ["AccentColor"]                 = "#00897B",
        // 交互状态
        ["HoverBackgroundColor"]        = "#C8E6C9",
        ["SelectedBackgroundColor"]     = "#A5D6A7",
        ["ScrollBarColor"]              = "#A5D6A7",
        ["BadgeBackgroundColor"]        = "#2E7D32",
        ["BadgeTextColor"]              = "#FFFFFF",
        ["InputBorderColor"]            = "#A5D6A7",
        ["TagBackgroundColor"]          = "#C8E6C9",
        ["TagTextColor"]                = "#2E7D32",
        ["VersionTagBackground"]        = "#E8F5E9",
        // 其他
        ["DividerColor"]                = "#C8E6C9",
        ["ShadowColor"]                 = "#000000",
    };

    /// <summary>
    /// 更新 Application.Resources 中的自定义颜色画刷，并重新加载 CustomStyles.xaml
    /// 以刷新 ControlTemplate 中的 StaticResource 缓存值。
    /// 由 MainViewModel.CycleTheme 及启动恢复逻辑调用。
    /// </summary>
    public static void UpdateCustomThemeColors(string themeName)
    {
        CurrentThemeName = ThemeNames.Contains(themeName) ? themeName : "Dark";
        var colorMap = CurrentThemeName switch
        {
            "Light" => LightThemeColors,
            "GreenLight" => GreenLightThemeColors,
            _ => DarkThemeColors
        };
        var resources = Current.Resources;

        foreach (var (key, hex) in colorMap)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            resources[key] = ColorOnlyKeys.Contains(key) ? color : new SolidColorBrush(color);
        }

        // 动态更新 BrandGradientBrush（GradientStop.Color 不支持 DynamicResource，需用代码重建）
        var brandStart = (Color)resources["BrandGradientStartColor"];
        var brandEnd = (Color)resources["BrandGradientEndColor"];
        var brandGradientBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(brandStart, 0),
                new GradientStop(brandEnd, 1)
            }
        };
        resources["BrandGradientBrush"] = brandGradientBrush;

        // 动态更新 GridTextureBrush
        var gridPenHex = CurrentThemeName switch
        {
            "Dark" => "#08FFFFFF",
            "GreenLight" => "#06006400",
            _ => "#08000000"
        };
        var gridPenColor = (Color)ColorConverter.ConvertFromString(gridPenHex);
        var gridTextureBrush = new DrawingBrush
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            Viewport = new Rect(0, 0, 24, 24),
            ViewportUnits = BrushMappingMode.Absolute,
            Drawing = new GeometryDrawing
            {
                Geometry = Geometry.Parse("M0,0 L24,0 M0,0 L0,24"),
                Pen = new Pen(new SolidColorBrush(gridPenColor), 1)
            }
        };
        resources["GridTextureBrush"] = gridTextureBrush;

        // WPF-UI 仅区分深/浅两种基础主题；自定义颜色叠加在其上
        var isDark = CurrentThemeName == "Dark";
        Wpf.Ui.Appearance.ApplicationThemeManager.Apply(
            isDark ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light,
            Wpf.Ui.Controls.WindowBackdropType.Mica,
            updateAccent: false);

        // 同步代码高亮主题
        HighlightingThemeService.ApplyTheme(isDark);

        // 重新加载 CustomStyles.xaml：
        // ControlTemplate 中的 StaticResource 值在首次编译时被冻结，
        // 通过移除并重新添加字典，强制所有样式重新捕获最新的颜色值。
        var customStylesUri = new Uri("pack://application:,,,/Styles/CustomStyles.xaml");
        ResourceDictionary? existingDict = null;
        foreach (var dict in resources.MergedDictionaries)
        {
            if (dict.Source == customStylesUri)
            {
                existingDict = dict;
                break;
            }
        }

        if (existingDict != null)
        {
            resources.MergedDictionaries.Remove(existingDict);
            resources.MergedDictionaries.Add(new ResourceDictionary { Source = customStylesUri });
        }
    }

    /// <summary>
    /// 启动时从持久化状态加载并应用主题，避免窗口显示后闪烁。
    /// </summary>
    private void ApplySavedTheme()
    {
        try
        {
            var stateService = _serviceProvider.GetRequiredService<WorkspaceStateService>();
            var state = stateService.LoadState();
            var themeName = state?.ThemeName;

            if (!string.IsNullOrEmpty(themeName) && ThemeNames.Contains(themeName))
            {
                UpdateCustomThemeColors(themeName);
            }
            else
            {
                UpdateCustomThemeColors("Dark");
            }

            // 同步 ViewModel 当前主题名称
            var mainVm = _serviceProvider.GetRequiredService<MainViewModel>();
            mainVm.SetThemeName(CurrentThemeName);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[App] 应用保存主题失败: {ex.Message}");
            UpdateCustomThemeColors("Dark");
        }
    }
}
