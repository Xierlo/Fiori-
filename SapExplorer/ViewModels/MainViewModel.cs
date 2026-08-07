using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SapExplorer.Models;
using SapExplorer.Services;

namespace SapExplorer.ViewModels;

/// <summary>
/// 主窗口 ViewModel - 管理环境切换、导航、登录流程
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly ISapAdtService _adtService;
    private readonly CredentialStore _credentialStore;
    private readonly FioriAppsViewModel _fioriVm;
    private readonly ODataServicesViewModel _odataVm;
    private readonly FioriEditorViewModel _editorVm;
    private readonly WorkspaceStateService _stateService;
    private readonly AppearanceSettingsService _appearanceService;

    [ObservableProperty]
    private ObservableCollection<SapSystem> _systems = [];

    [ObservableProperty]
    private SapSystem? _selectedSystem;

    [ObservableProperty]
    private object? _currentPage;

    [ObservableProperty]
    private string _statusText = "就绪";

    [ObservableProperty]
    private string _currentSystemName = "未连接";

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private string _currentThemeName = "Dark";

    [ObservableProperty]
    private bool _isSidebarCollapsed = false;

    /// <summary>
    /// 请求登录事件 - View 层监听此事件弹出登录对话框
    /// 参数: SapSystem, savedUsername, savedPassword, savedRemember
    /// 返回: username, password, rememberPassword, confirmed
    /// </summary>
    public event Func<SapSystem, string, string, bool, Task<(string username, string password, bool rememberPassword, bool confirmed)>>? RequestLogin;

    /// <summary>
    /// 请求打开系统配置对话框事件 - View 层监听并弹出 SystemConfigDialog
    /// 返回：是否保存了新的配置
    /// </summary>
    public event Func<Task<bool>>? RequestSystemConfigDialog;

    /// <summary>
    /// 请求打开外观设置对话框事件 - View 层监听并弹出 AppearanceSettingsDialog
    /// 返回：是否点击了"完成"（true = 已保存设置）
    /// </summary>
    public event Func<Task<bool>>? RequestAppearanceSettingsDialog;

    public MainViewModel(ISapAdtService adtService, CredentialStore credentialStore,
        FioriAppsViewModel fioriVm, ODataServicesViewModel odataVm, FioriEditorViewModel editorVm,
        WorkspaceStateService stateService, AppearanceSettingsService appearanceService)
    {
        _adtService = adtService;
        _credentialStore = credentialStore;
        _fioriVm = fioriVm;
        _odataVm = odataVm;
        _editorVm = editorVm;
        _stateService = stateService;
        _appearanceService = appearanceService;

        // 订阅编辑器内的 OData 导航请求
        _editorVm.RequestNavigateToODataService += async serviceName =>
            await NavigateToODataServiceAsync(serviceName);

        LoadSystems();
    }

    public FioriAppsViewModel FioriAppsVm => _fioriVm;
    public ODataServicesViewModel ODataServicesVm => _odataVm;
    public FioriEditorViewModel EditorVm => _editorVm;

    /// <summary>
    /// 从 appsettings.json 加载 SAP 系统配置
    /// </summary>
    private void LoadSystems()
    {
        try
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
            if (!File.Exists(path))
            {
                StatusText = "未找到 appsettings.json 配置文件";
                return;
            }

            var json = File.ReadAllText(path);
            var config = JsonSerializer.Deserialize<AppConfiguration>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (config?.SapSystems is not null)
                Systems = new ObservableCollection<SapSystem>(config.SapSystems);
        }
        catch (Exception ex)
        {
            StatusText = $"加载配置失败: {ex.Message}";
        }
    }

    /// <summary>
    /// 连接到选定的 SAP 系统（触发登录）
    /// </summary>
    [RelayCommand]
    private async Task ConnectAsync()
    {
        // 未配置任何系统时弹出配置对话框
        if (Systems is null || Systems.Count == 0)
        {
            if (RequestSystemConfigDialog is null)
            {
                StatusText = "未配置 SAP 系统，且配置对话框未注册";
                return;
            }

            var configured = await RequestSystemConfigDialog.Invoke();
            LoadSystems();

            if (Systems is null || Systems.Count == 0)
            {
                StatusText = "连接已取消：未配置 SAP 系统";
                return;
            }

            if (SelectedSystem is null)
            {
                SelectedSystem = Systems[0];
            }
        }

        if (SelectedSystem is null)
        {
            StatusText = "请先选择一个 SAP 系统环境";
            return;
        }

        if (RequestLogin is null)
        {
            StatusText = "登录对话框未注册";
            return;
        }

        try
        {
            StatusText = $"正在连接 {SelectedSystem.Name}...";

            // 读取已保存的凭据用于预填充
            var saved = _credentialStore.GetCredential(SelectedSystem.Id);
            var savedUsername = saved?.Username ?? "";
            var savedPassword = saved?.Password ?? "";
            var savedRemember = saved?.RememberPassword ?? false;

            var (username, password, rememberPassword, confirmed) =
                await RequestLogin.Invoke(SelectedSystem, savedUsername, savedPassword, savedRemember);

            if (!confirmed || string.IsNullOrWhiteSpace(username))
            {
                StatusText = "连接已取消";
                return;
            }

            _adtService.Configure(SelectedSystem, username, password);

            // 登录成功后保存凭据（密码经 DPAPI 加密）
            _credentialStore.SaveCredential(
                SelectedSystem.Id, username, SelectedSystem.Client, password, rememberPassword);

            IsConnected = true;
            CurrentSystemName = SelectedSystem.Name;
            StatusText = $"已连接: {SelectedSystem.Name}";

            // 保存工作区状态
            _stateService.UpdateState(s =>
            {
                s.SystemId = SelectedSystem.Id;
                s.Username = username;
                s.WasConnected = true;
            });

            // 通知子 VM 系统已切换
            _fioriVm.OnSystemChanged();
            _odataVm.OnSystemChanged();
        }
        catch (Exception ex)
        {
            StatusText = $"连接失败: {ex.Message}";
            IsConnected = false;
        }
    }

    /// <summary>
    /// 打开系统配置对话框，允许用户随时修改 SAP 系统配置
    /// </summary>
    [RelayCommand]
    private async Task OpenSystemConfigAsync()
    {
        if (RequestSystemConfigDialog is null)
        {
            StatusText = "系统配置对话框未注册";
            return;
        }

        var saved = await RequestSystemConfigDialog.Invoke();
        if (saved)
        {
            LoadSystems();
            if (SelectedSystem is null && Systems is not null && Systems.Count > 0)
            {
                SelectedSystem = Systems[0];
            }

            StatusText = "系统配置已保存";
        }
    }

    /// <summary>
    /// 打开外观设置对话框
    /// </summary>
    [RelayCommand]
    private async Task OpenAppearanceSettingsAsync()
    {
        if (RequestAppearanceSettingsDialog is null)
        {
            StatusText = "外观设置对话框未注册";
            return;
        }

        var saved = await RequestAppearanceSettingsDialog.Invoke();
        if (saved)
        {
            StatusText = "外观设置已保存";
        }
    }

    /// <summary>
    /// 登出当前系统，回到未连接状态
    /// </summary>
    [RelayCommand]
    private void Logout()
    {
        _adtService.Disconnect();
        IsConnected = false;
        CurrentSystemName = "未连接";
        StatusText = "已断开连接，请重新选择系统并登录";
        CurrentPage = null;

        // 清空子 VM 数据
        _fioriVm.OnSystemChanged();
        _odataVm.OnSystemChanged();

        // 更新工作区状态：标记为未连接
        _stateService.UpdateState(s =>
        {
            s.WasConnected = false;
            s.LastAppName = null;
            s.LastFilePath = null;
        });
    }

    /// <summary>
    /// 导航到 Fiori 应用页面
    /// </summary>
    [RelayCommand]
    private void NavigateToFioriApps()
    {
        CurrentPage = _fioriVm;
    }

    /// <summary>
    /// 导航到 OData 服务页面
    /// </summary>
    [RelayCommand]
    private void NavigateToODataServices()
    {
        CurrentPage = _odataVm;
    }

    /// <summary>
    /// 循环切换主题：深色 → 浅色 → 浅绿 → 深色
    /// </summary>
    [RelayCommand]
    private void CycleTheme()
    {
        var currentIndex = Array.IndexOf(App.ThemeNames, CurrentThemeName);
        var nextIndex = (currentIndex + 1) % App.ThemeNames.Length;
        var nextTheme = App.ThemeNames[nextIndex];

        CurrentThemeName = nextTheme;

        // 更新自定义颜色资源、WPF-UI 基础主题、代码高亮
        App.UpdateCustomThemeColors(nextTheme);

        // 持久化主题偏好
        _stateService.UpdateState(s => s.ThemeName = nextTheme);
    }

    /// <summary>
    /// 由 App 启动恢复逻辑调用，同步 ViewModel 主题名称而不触发保存。
    /// </summary>
    public void SetThemeName(string themeName)
    {
        CurrentThemeName = App.ThemeNames.Contains(themeName) ? themeName : "Dark";
    }

    /// <summary>
    /// 切换侧边栏折叠/展开状态
    /// </summary>
    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarCollapsed = !IsSidebarCollapsed;
    }

    /// <summary>
    /// 导航到 Fiori 编辑器页面
    /// </summary>
    [RelayCommand]
    private async Task NavigateToEditor(FioriApp? app)
    {
        if (app is null) return;
        await _editorVm.OpenAppAsync(app);
        CurrentPage = _editorVm;

        // 保存工作区状态：记录当前打开的应用
        _stateService.UpdateState(s =>
        {
            s.LastAppName = app.Name;
        });
    }

    /// <summary>
    /// 从编辑器返回应用列表
    /// </summary>
    [RelayCommand]
    private void NavigateBack()
    {
        CurrentPage = _fioriVm;

        // 返回应用列表时清除编辑器应用记录
        _stateService.UpdateState(s =>
        {
            s.LastAppName = null;
            s.LastFilePath = null;
        });
    }

    /// <summary>
    /// 导航到 OData 服务页面并自动选中指定服务
    /// </summary>
    private async Task NavigateToODataServiceAsync(string serviceName)
    {
        CurrentPage = _odataVm;
        await _odataVm.SelectServiceAsync(serviceName);
    }

    // ========================================================================
    // 工作区状态持久化：启动恢复 + 关闭保存
    // ========================================================================

    /// <summary>
    /// 应用启动时恢复上次工作区状态
    /// 由 MainWindow.Loaded 事件调用
    /// </summary>
    public async Task RestoreStateAsync()
    {
        var state = _stateService.LoadState();
        if (state is null || string.IsNullOrEmpty(state.SystemId))
            return;

        // 恢复选中的 SAP 系统
        var system = Systems.FirstOrDefault(s =>
            s.Id.Equals(state.SystemId, StringComparison.OrdinalIgnoreCase));
        if (system is null)
            return;

        SelectedSystem = system;

        // 仅在上次已连接时尝试自动恢复连接
        if (!state.WasConnected)
        {
            StatusText = $"已恢复系统选择: {system.Name}，请点击连接";
            return;
        }

        // 读取已保存的凭据
        var saved = _credentialStore.GetCredential(system.Id);
        if (saved is null)
        {
            // 没有保存凭据，仅预选系统，等待用户手动连接
            StatusText = $"已恢复系统选择: {system.Name}，请点击连接";
            return;
        }

        var (savedUsername, savedPassword, savedRemember) = saved.Value;
        if (!savedRemember || string.IsNullOrEmpty(savedPassword))
        {
            // 没有记住密码，仅预选系统，等待用户手动连接
            StatusText = $"已恢复系统选择: {system.Name}，请点击连接";
            return;
        }

        // 静默连接（使用已保存的凭据，不弹出登录对话框）
        try
        {
            StatusText = $"正在恢复连接 {system.Name}...";
            _adtService.Configure(system, savedUsername, savedPassword);

            IsConnected = true;
            CurrentSystemName = system.Name;
            StatusText = $"已连接: {system.Name}";

            // 恢复工作区状态
            _stateService.UpdateState(s =>
            {
                s.SystemId = system.Id;
                s.Username = savedUsername;
                s.WasConnected = true;
            });

            // 通知子 VM 系统已就绪
            _fioriVm.OnSystemChanged();
            _odataVm.OnSystemChanged();

            // 恢复上次打开的 Fiori 应用
            if (!string.IsNullOrEmpty(state.LastAppName))
            {
                await RestoreLastAppAsync(state.LastAppName, state.LastFilePath);
            }
        }
        catch (Exception ex)
        {
            StatusText = $"恢复连接失败: {ex.Message}";
            IsConnected = false;
        }
    }

    /// <summary>
    /// 恢复上次打开的 Fiori 应用和文件
    /// </summary>
    private async Task RestoreLastAppAsync(string appName, string? filePath)
    {
        try
        {
            // 构造 FioriApp 对象（仅需名称，OpenAppAsync 从缓存加载）
            var app = new FioriApp { Name = appName };
            await _editorVm.OpenAppAsync(app);
            CurrentPage = _editorVm;

            // 恢复上次选中的文件
            if (!string.IsNullOrEmpty(filePath) && _editorVm.FileTree.Count > 0)
            {
                // 在文件树中查找并选中目标文件，同时展开父目录
                var found = FindAndExpandToFile(_editorVm.FileTree, filePath);
                if (found is not null)
                {
                    _editorVm.SelectedFile = found;
                }
            }
        }
        catch (Exception ex)
        {
            StatusText = $"恢复应用失败: {ex.Message}";
        }
    }

    /// <summary>
    /// 在文件树中递归查找指定路径的文件，并展开所有父目录
    /// </summary>
    private static AppFile? FindAndExpandToFile(
        System.Collections.IEnumerable tree, string targetPath)
    {
        foreach (var item in tree)
        {
            if (item is not AppFile node)
                continue;

            // 当前节点即目标
            if (node.FullPath == targetPath && !node.IsDirectory)
                return node;

            // 递归搜索子节点
            if (node.IsDirectory)
            {
                var found = FindAndExpandToFile(node.Children, targetPath);
                if (found is not null)
                {
                    node.IsExpanded = true;
                    return found;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// 收集当前工作区状态并保存到磁盘
    /// 由 MainWindow.Closing 事件调用
    /// </summary>
    public void SaveCurrentState()
    {
        var state = new WorkspaceState
        {
            SystemId = SelectedSystem?.Id,
            WasConnected = IsConnected,
            LastAppName = _editorVm.CurrentApp?.Name,
            LastFilePath = string.IsNullOrEmpty(_editorVm.CurrentFilePath)
                ? null
                : _editorVm.CurrentFilePath,
            ThemeName = CurrentThemeName
        };

        // 读取已保存的用户名
        if (SelectedSystem is not null)
        {
            var saved = _credentialStore.GetCredential(SelectedSystem.Id);
            state.Username = saved?.Username;
        }

        _stateService.SaveState(state);
    }
}
