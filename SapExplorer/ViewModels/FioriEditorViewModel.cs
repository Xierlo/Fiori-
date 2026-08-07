using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SapExplorer.Models;
using SapExplorer.Services;

namespace SapExplorer.ViewModels;

/// <summary>
/// Fiori 应用编辑器 ViewModel - 管理文件树、代码编辑、保存与部署
/// </summary>
public partial class FioriEditorViewModel : ObservableObject
{
    private readonly ISapAdtService _adtService;
    private readonly ILocalCacheService _cacheService;
    private readonly PreviewService _previewService;
    private readonly WorkspaceStateService _stateService;

    [ObservableProperty]
    private FioriApp? _currentApp;

    [ObservableProperty]
    private ObservableCollection<AppFile> _fileTree = [];

    [ObservableProperty]
    private AppFile? _selectedFile;

    [ObservableProperty]
    private string _fileContent = string.Empty;

    [ObservableProperty]
    private string _originalContent = string.Empty; // 用于对比修改

    [ObservableProperty]
    private bool _isDirty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = "就绪";

    [ObservableProperty]
    private string _transportNumber = string.Empty;

    [ObservableProperty]
    private bool _isPreviewRunning;

    [ObservableProperty]
    private string _currentFilePath = string.Empty;

    /// <summary>
    /// 当前文件的编程语言类型（用于状态栏显示）
    /// </summary>
    [ObservableProperty]
    private string _fileLanguage = string.Empty;

    /// <summary>
    /// 拉取源码时的进度百分比 (0-100)
    /// </summary>
    [ObservableProperty]
    private int _pullProgress;

    /// <summary>
    /// 文件是否为只读模式（大文件保护，超过 5MB 时启用）
    /// </summary>
    [ObservableProperty]
    private bool _isFileReadOnly;

    [ObservableProperty]
    private string _relatedODataServiceName = string.Empty;

    [ObservableProperty]
    private string _relatedDpcExtClassName = string.Empty;

    [ObservableProperty]
    private bool _isODataPanelVisible;

    [ObservableProperty]
    private bool _isFunctionsPanelVisible;

    [ObservableProperty]
    private bool _isStructuresPanelVisible;

    [ObservableProperty]
    private ObservableCollection<string> _dpcExtMethods = [];

    [ObservableProperty]
    private ObservableCollection<ODataEntity> _relatedEntities = [];

    [ObservableProperty]
    private ODataEntity? _selectedRelatedEntity;

    /// <summary>
    /// 请求导航到 OData 服务页面并选中指定服务
    /// </summary>
    public event Action<string>? RequestNavigateToODataService;

    public FioriEditorViewModel(ISapAdtService adtService, ILocalCacheService cacheService,
        PreviewService previewService, WorkspaceStateService stateService)
    {
        _adtService = adtService;
        _cacheService = cacheService;
        _previewService = previewService;
        _stateService = stateService;
    }

    /// <summary>
    /// 当 FileContent 变化时检测 IsDirty
    /// </summary>
    partial void OnFileContentChanged(string value)
    {
        IsDirty = value != OriginalContent;
    }

    /// <summary>
    /// 当 SelectedFile 变化时加载文件内容（从本地缓存读取）
    /// </summary>
    partial void OnSelectedFileChanged(AppFile? value)
    {
        if (value is not null && !value.IsDirectory)
        {
            UpdateFileLanguage(value.Name);
            _ = LoadFileContentAsync(value);

            // 保存工作区状态：记录当前选中的文件路径
            _stateService.UpdateState(s =>
            {
                s.LastFilePath = value.FullPath;
            });
        }
        else
        {
            FileLanguage = string.Empty;
        }
    }

    /// <summary>
    /// 根据文件扩展名更新语言类型显示
    /// </summary>
    private void UpdateFileLanguage(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            FileLanguage = string.Empty;
            return;
        }
        var ext = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
        FileLanguage = ext switch
        {
            ".js" => "JavaScript",
            ".json" => "JSON",
            ".xml" => "XML",
            ".html" => "HTML",
            ".css" => "CSS",
            ".properties" => "Properties",
            _ => ext.TrimStart('.')
        };
    }

    private async Task LoadFileContentAsync(AppFile file)
    {
        if (CurrentApp is null) return;

        try
        {
            IsLoading = true;
            CurrentFilePath = file.FullPath ?? file.Name;

            var systemId = _adtService.CurrentSystemId;
            var content = await _cacheService.ReadFileAsync(systemId, CurrentApp.Name, CurrentFilePath);
            OriginalContent = content;
            FileContent = content;

            // 大文件保护：超过 5MB 设为只读
            const int MaxEditableSize = 5 * 1024 * 1024;
            IsFileReadOnly = content.Length > MaxEditableSize;

            StatusMessage = IsFileReadOnly
                ? $"已加载: {file.Name} (只读 - 文件过大)"
                : $"已加载: {file.Name}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载失败: {ex.Message}";
            FileContent = string.Empty;
            OriginalContent = string.Empty;
            IsFileReadOnly = false;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// 打开应用 - 由 MainViewModel 调用。
    /// 如果本地已有缓存则直接加载；否则从 SAP 拉取全部源码。
    /// </summary>
    public async Task OpenAppAsync(FioriApp app)
    {
        // 如果已经加载了同一个应用且文件树已有数据，直接返回，保持工作区状态
        // 避免进出编辑器时反复重置文件内容、传输号等状态
        if (CurrentApp is not null && CurrentApp.Name == app.Name && FileTree.Count > 0)
        {
            return;
        }

        CurrentApp = app;
        FileContent = string.Empty;
        OriginalContent = string.Empty;
        IsDirty = false;
        IsFileReadOnly = false;
        TransportNumber = string.Empty;
        PullProgress = 0;
        IsLoading = true;

        var systemId = _adtService.CurrentSystemId;

        try
        {
            // 如果本地已有缓存，直接加载文件树
            if (_cacheService.HasCache(systemId, app.Name))
            {
                StatusMessage = $"从本地缓存加载 {app.Name}...";
                var tree = await _cacheService.GetLocalFileTreeAsync(systemId, app.Name);
                FileTree = new ObservableCollection<AppFile>(tree);
                StatusMessage = $"{app.Name} - 本地缓存已就绪";
            }
            else
            {
                // 拉取全部源码到本地
                StatusMessage = $"正在从 SAP 拉取 {app.Name} 源码...";

                var progress = new Progress<int>(percent =>
                {
                    PullProgress = percent;
                    StatusMessage = $"拉取中... {percent}%";
                });

                await _cacheService.PullAppAsync(systemId, app.Name, progress);
                PullProgress = 100;

                // 从本地缓存构建文件树
                var tree = await _cacheService.GetLocalFileTreeAsync(systemId, app.Name);
                FileTree = new ObservableCollection<AppFile>(tree);
                StatusMessage = $"{app.Name} - 拉取完成，{tree.Count} 个根项";
            }

            // 解析 manifest.json 中关联的 OData 服务
            await LoadRelatedODataServiceAsync(app);

            // 保存工作区状态：记录当前打开的应用
            _stateService.UpdateState(s =>
            {
                s.LastAppName = app.Name;
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载失败: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// 从 manifest.json 解析当前应用关联的 OData 服务
    /// </summary>
    private async Task LoadRelatedODataServiceAsync(FioriApp app)
    {
        try
        {
            var systemId = _adtService.CurrentSystemId;
            var json = await _cacheService.ReadFileAsync(systemId, app.Name, "manifest.json");
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("sap.app", out var sapApp) &&
                sapApp.TryGetProperty("dataSources", out var dataSources))
            {
                foreach (var property in dataSources.EnumerateObject())
                {
                    var ds = property.Value;
                    if (ds.TryGetProperty("type", out var typeEl) &&
                        string.Equals(typeEl.GetString(), "OData", StringComparison.OrdinalIgnoreCase) &&
                        ds.TryGetProperty("uri", out var uriEl))
                    {
                        var uri = uriEl.GetString();
                        var serviceName = ExtractServiceNameFromUri(uri);
                        if (!string.IsNullOrEmpty(serviceName))
                        {
                            RelatedODataServiceName = serviceName;
                            RelatedDpcExtClassName = DeriveDpcExtClassName(serviceName);
                            StatusMessage = $"已关联 OData 服务: {serviceName}";
                            return;
                        }
                    }
                }
            }
        }
        catch
        {
            // manifest 不存在或解析失败，静默忽略
        }

        RelatedODataServiceName = string.Empty;
        RelatedDpcExtClassName = string.Empty;
    }

    private static string? ExtractServiceNameFromUri(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri)) return null;
        var trimmed = uri.TrimEnd('/');
        var lastSlash = trimmed.LastIndexOf('/');
        return lastSlash >= 0 ? trimmed[(lastSlash + 1)..] : trimmed;
    }

    private static string DeriveDpcExtClassName(string serviceName)
    {
        var baseName = serviceName
            .Replace("_SRV", "", StringComparison.OrdinalIgnoreCase)
            .Replace("_SRQ", "", StringComparison.OrdinalIgnoreCase);
        return $"{baseName}_DPC_EXT".ToUpperInvariant();
    }

    [RelayCommand]
    private void NavigateToODataService()
    {
        if (string.IsNullOrEmpty(RelatedODataServiceName))
        {
            StatusMessage = "未找到关联的 OData 服务";
            return;
        }

        RequestNavigateToODataService?.Invoke(RelatedODataServiceName);
    }

    [RelayCommand]
    private async Task ShowFunctionsAsync()
    {
        if (string.IsNullOrEmpty(RelatedDpcExtClassName))
        {
            StatusMessage = "未找到关联的 DPC_EXT 类";
            return;
        }

        if (IsFunctionsPanelVisible)
        {
            IsFunctionsPanelVisible = false;
            IsODataPanelVisible = false;
            return;
        }

        IsLoading = true;
        try
        {
            var methods = await _adtService.GetClassMethodsAsync(RelatedDpcExtClassName);
            DpcExtMethods = new ObservableCollection<string>(methods);
            StatusMessage = $"已加载 {methods.Count} 个取数函数";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载取数函数失败: {ex.Message}";
            DpcExtMethods = [];
        }
        finally
        {
            IsLoading = false;
        }

        IsStructuresPanelVisible = false;
        IsFunctionsPanelVisible = true;
        IsODataPanelVisible = true;
    }

    [RelayCommand]
    private async Task ShowStructuresAsync()
    {
        if (string.IsNullOrEmpty(RelatedODataServiceName))
        {
            StatusMessage = "未找到关联的 OData 服务";
            return;
        }

        if (IsStructuresPanelVisible)
        {
            IsStructuresPanelVisible = false;
            IsODataPanelVisible = false;
            return;
        }

        IsLoading = true;
        try
        {
            var entities = await _adtService.GetODataEntitiesAsync(RelatedODataServiceName);
            RelatedEntities = new ObservableCollection<ODataEntity>(entities);
            SelectedRelatedEntity = entities.FirstOrDefault();
            StatusMessage = $"已加载 {entities.Count} 个 Entity Type";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载数据结构失败: {ex.Message}";
            RelatedEntities = [];
        }
        finally
        {
            IsLoading = false;
        }

        IsFunctionsPanelVisible = false;
        IsStructuresPanelVisible = true;
        IsODataPanelVisible = true;
    }

    [RelayCommand]
    private async Task SaveFileAsync()
    {
        if (CurrentApp is null || string.IsNullOrEmpty(CurrentFilePath))
        {
            StatusMessage = "没有打开的文件";
            return;
        }

        try
        {
            var systemId = _adtService.CurrentSystemId;
            await _cacheService.SaveFileAsync(systemId, CurrentApp.Name, CurrentFilePath, FileContent);
            OriginalContent = FileContent;
            IsDirty = false;
            StatusMessage = $"已保存到本地缓存: {CurrentFilePath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeployAsync()
    {
        if (CurrentApp is null) return;

        var systemId = _adtService.CurrentSystemId;

        // 1. 获取已修改文件列表
        var modifiedFiles = await _cacheService.GetModifiedFilesAsync(systemId, CurrentApp.Name);
        if (modifiedFiles.Count == 0)
        {
            StatusMessage = "没有修改的文件需要部署";
            return;
        }

        IsLoading = true;
        StatusMessage = $"正在部署 {modifiedFiles.Count} 个文件...";

        try
        {
            // 2. 如果没有传输号，创建一个
            if (string.IsNullOrEmpty(TransportNumber))
            {
                TransportNumber = await _adtService.CreateTransportRequestAsync($"Deploy {CurrentApp.Name}");
                StatusMessage = $"已创建传输请求: {TransportNumber}";
            }

            // 3. 逐个上传修改的文件
            var deployedFiles = new List<string>();
            foreach (var filePath in modifiedFiles)
            {
                var content = await _cacheService.ReadFileAsync(systemId, CurrentApp.Name, filePath);
                var success = await _adtService.UploadFileContentAsync(CurrentApp.Name, filePath, content, TransportNumber);
                if (success)
                    deployedFiles.Add(filePath);
            }

            StatusMessage = $"部署完成: {deployedFiles.Count}/{modifiedFiles.Count} 个文件，传输请求号: {TransportNumber}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"部署失败: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task PreviewAsync()
    {
        if (CurrentApp is null) return;

        try
        {
            var systemId = _adtService.CurrentSystemId;
            var cachePath = _cacheService.GetAppCachePath(systemId, CurrentApp.Name);

            // 先保存当前文件
            if (IsDirty && SelectedFile is not null)
            {
                await _cacheService.SaveFileAsync(systemId, CurrentApp.Name,
                    SelectedFile.FullPath ?? SelectedFile.Name, FileContent);
                IsDirty = false;
            }

            if (_previewService.IsRunning)
            {
                // 已在运行，直接打开浏览器
                _previewService.OpenInBrowser();
                StatusMessage = $"预览已打开: {_previewService.PreviewUrl}";
            }
            else
            {
                // 启动预览服务器
                var url = await _previewService.StartAsync(cachePath, 8088, _adtService);
                IsPreviewRunning = true;
                _previewService.OpenInBrowser();
                StatusMessage = $"预览运行中: {url}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"预览启动失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private void StopPreview()
    {
        _previewService.Stop();
        IsPreviewRunning = false;
        StatusMessage = "预览已停止";
    }

    /// <summary>
    /// 文件夹展开懒加载。
    /// 本地缓存模式下文件树已完整加载（IsLoaded=true），此方法仅在未加载时触发。
    /// </summary>
    public async Task ExpandFolderAsync(AppFile folder)
    {
        if (folder.IsLoaded || CurrentApp is null) return;

        try
        {
            var subFiles = await _adtService.GetAppFilesAsync(CurrentApp.Name, folder.FullPath);
            folder.Children.Clear();
            foreach (var file in subFiles)
            {
                if (file.IsDirectory)
                    file.Children.Add(new AppFile { Name = "加载中...", IsDirectory = false });
                folder.Children.Add(file);
            }
            folder.IsLoaded = true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"展开文件夹失败: {ex.Message}";
        }
    }
}
