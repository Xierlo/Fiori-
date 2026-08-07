using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SapExplorer.Models;
using SapExplorer.Services;

namespace SapExplorer.ViewModels;

/// <summary>
/// Fiori 应用浏览 ViewModel
/// </summary>
public partial class FioriAppsViewModel : ObservableObject
{
    private readonly ISapAdtService _adtService;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private ObservableCollection<FioriApp> _allApps = [];

    [ObservableProperty]
    private ObservableCollection<FioriApp> _filteredApps = [];

    [ObservableProperty]
    private FioriApp? _selectedApp;

    [ObservableProperty]
    private ObservableCollection<AppFile> _fileTree = [];

    [ObservableProperty]
    private AppFile? _selectedFile;

    [ObservableProperty]
    private string _fileContent = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isFileLoading;

    [ObservableProperty]
    private string _statusMessage = "选择环境并连接后，点击[加载]获取应用列表";

    public FioriAppsViewModel(ISapAdtService adtService)
    {
        _adtService = adtService;
    }

    /// <summary>
    /// 当系统切换时清空数据
    /// </summary>
    public void OnSystemChanged()
    {
        AllApps.Clear();
        FilteredApps.Clear();
        SelectedApp = null;
        FileTree.Clear();
        FileContent = string.Empty;
        StatusMessage = "系统已切换，请重新加载应用列表";
    }

    /// <summary>
    /// 搜索文本变化时过滤列表
    /// </summary>
    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }

    /// <summary>
    /// 选中应用变化时加载文件树
    /// </summary>
    partial void OnSelectedAppChanged(FioriApp? value)
    {
        if (value is not null)
            _ = LoadFilesAsync();
    }

    /// <summary>
    /// 选中文件变化时加载文件内容
    /// </summary>
    partial void OnSelectedFileChanged(AppFile? value)
    {
        if (value is not null && !value.IsDirectory)
            _ = LoadFileContentAsync(value);
    }

    private void ApplyFilter()
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            FilteredApps = new ObservableCollection<FioriApp>(AllApps);
        }
        else
        {
            var filtered = AllApps.Where(a =>
                a.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                a.Description.Contains(SearchText, StringComparison.OrdinalIgnoreCase));
            FilteredApps = new ObservableCollection<FioriApp>(filtered);
        }
    }

    /// <summary>
    /// 加载 Fiori 应用列表
    /// </summary>
    [RelayCommand]
    private async Task LoadAppsAsync()
    {
        if (!_adtService.IsConfigured)
        {
            StatusMessage = "请先连接 SAP 系统";
            return;
        }

        IsLoading = true;
        StatusMessage = "正在加载 Fiori 应用列表...";

        try
        {
            var apps = await _adtService.GetFioriAppsAsync();
            AllApps = new ObservableCollection<FioriApp>(apps);
            ApplyFilter();
            StatusMessage = $"已加载 {apps.Count} 个应用";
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
    /// 加载选中应用的文件树
    /// </summary>
    private async Task LoadFilesAsync()
    {
        if (SelectedApp is null) return;

        IsFileLoading = true;
        FileTree.Clear();
        FileContent = string.Empty;
        StatusMessage = $"正在加载 {SelectedApp.Name} 的文件...";

        try
        {
            var files = await _adtService.GetAppFilesAsync(SelectedApp.Name);
            var tree = SapAdtService.BuildFileTree(files);
            FileTree = new ObservableCollection<AppFile>(tree);
            var fileCount = CountFiles(tree);
            StatusMessage = fileCount > 0
                ? $"已加载 {fileCount} 个文件"
                : $"已加载 {tree.Count} 个顶层节点（如为空可能是 API 响应格式不匹配）";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载文件失败: {ex.Message}";
        }
        finally
        {
            IsFileLoading = false;
        }
    }

    /// <summary>
    /// 展开目录时懒加载子文件
    /// </summary>
    public async Task ExpandFolderAsync(AppFile folder)
    {
        if (SelectedApp is null || folder is null || !folder.IsDirectory) return;
        if (folder.IsLoaded) return;

        IsFileLoading = true;
        StatusMessage = $"正在加载 {folder.FullPath}...";

        try
        {
            var children = await _adtService.GetAppFilesAsync(SelectedApp.Name, folder.FullPath);
            folder.Children.Clear();
            foreach (var child in children.OrderBy(c => c.IsDirectory ? 0 : 1).ThenBy(c => c.Name))
            {
                folder.Children.Add(child);
            }
            folder.IsLoaded = true;
            folder.IsExpanded = true;
            StatusMessage = $"已加载 {folder.FullPath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载目录失败: {ex.Message}";
        }
        finally
        {
            IsFileLoading = false;
        }
    }

    /// <summary>
    /// 加载文件内容
    /// </summary>
    private async Task LoadFileContentAsync(AppFile file)
    {
        if (SelectedApp is null) return;

        IsFileLoading = true;
        StatusMessage = $"正在加载 {file.FullPath}...";

        try
        {
            FileContent = await _adtService.GetFileContentAsync(SelectedApp.Name, file.FullPath);
            StatusMessage = $"文件: {file.FullPath}";
        }
        catch (Exception ex)
        {
            FileContent = $"// 加载失败: {ex.Message}";
            StatusMessage = $"加载文件内容失败: {ex.Message}";
        }
        finally
        {
            IsFileLoading = false;
        }
    }

    private static int CountFiles(List<AppFile> files)
    {
        int count = 0;
        foreach (var f in files)
        {
            if (!f.IsDirectory) count++;
            count += CountFilesObservable(f.Children);
        }
        return count;
    }

    private static int CountFilesObservable(ObservableCollection<AppFile> files)
    {
        int count = 0;
        foreach (var f in files)
        {
            if (!f.IsDirectory) count++;
            count += CountFilesObservable(f.Children);
        }
        return count;
    }
}
