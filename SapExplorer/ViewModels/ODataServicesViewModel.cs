using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SapExplorer.Models;
using SapExplorer.Services;

namespace SapExplorer.ViewModels;

/// <summary>
/// OData 服务浏览 ViewModel
/// </summary>
public partial class ODataServicesViewModel : ObservableObject
{
    private readonly ISapAdtService _adtService;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private ObservableCollection<ODataService> _allServices = [];

    [ObservableProperty]
    private ObservableCollection<ODataService> _filteredServices = [];

    [ObservableProperty]
    private ODataService? _selectedService;

    [ObservableProperty]
    private string _metadataXml = string.Empty;

    [ObservableProperty]
    private ObservableCollection<ODataEntity> _entities = [];

    [ObservableProperty]
    private ODataEntity? _selectedEntity;

    [ObservableProperty]
    private string _classSource = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = "选择环境并连接后，点击[加载]获取 OData 服务列表";

    public ODataServicesViewModel(ISapAdtService adtService)
    {
        _adtService = adtService;
    }

    /// <summary>
    /// 系统切换时清空
    /// </summary>
    public void OnSystemChanged()
    {
        AllServices.Clear();
        FilteredServices.Clear();
        SelectedService = null;
        MetadataXml = string.Empty;
        Entities.Clear();
        ClassSource = string.Empty;
        StatusMessage = "系统已切换，请重新加载服务列表";
    }

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }

    partial void OnSelectedServiceChanged(ODataService? value)
    {
        if (value is not null)
            _ = LoadServiceDetailsAsync(value);
    }

    private void ApplyFilter()
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            FilteredServices = new ObservableCollection<ODataService>(AllServices);
        }
        else
        {
            var filtered = AllServices.Where(s =>
                s.Title.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                s.TechnicalServiceName.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                s.Description.Contains(SearchText, StringComparison.OrdinalIgnoreCase));
            FilteredServices = new ObservableCollection<ODataService>(filtered);
        }
    }

    /// <summary>
    /// 加载 OData 服务列表
    /// </summary>
    [RelayCommand]
    private async Task LoadServicesAsync()
    {
        if (!_adtService.IsConfigured)
        {
            StatusMessage = "请先连接 SAP 系统";
            return;
        }

        IsLoading = true;
        StatusMessage = "正在加载 OData 服务列表...";

        try
        {
            var services = await _adtService.GetODataServicesAsync();
            AllServices = new ObservableCollection<ODataService>(services);
            ApplyFilter();
            StatusMessage = $"已加载 {services.Count} 个 OData 服务";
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
    /// 加载选中服务的详情 (metadata + entities)
    /// </summary>
    private async Task LoadServiceDetailsAsync(ODataService service)
    {
        IsLoading = true;
        MetadataXml = string.Empty;
        Entities.Clear();
        ClassSource = string.Empty;
        StatusMessage = $"正在加载 {service.TechnicalServiceName} 的详情...";

        try
        {
            // 加载 metadata
            var metadata = await _adtService.GetODataMetadataAsync(service.TechnicalServiceName);
            MetadataXml = metadata;

            // 解析 entities
            var entityList = await _adtService.GetODataEntitiesAsync(service.TechnicalServiceName);
            Entities = new ObservableCollection<ODataEntity>(entityList);

            StatusMessage = $"已加载 metadata，共 {entityList.Count} 个 EntityType";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载详情失败: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// 选中指定技术名的 OData 服务（服务列表为空时会自动加载）
    /// </summary>
    public async Task SelectServiceAsync(string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return;

        if (!_adtService.IsConfigured)
        {
            StatusMessage = "请先连接 SAP 系统";
            return;
        }

        if (AllServices.Count == 0)
        {
            await LoadServicesAsync();
        }

        SearchText = string.Empty;
        var service = AllServices.FirstOrDefault(s =>
            s.TechnicalServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase));

        if (service is null)
        {
            StatusMessage = $"未找到 OData 服务: {serviceName}";
            return;
        }

        SelectedService = service;
    }

    /// <summary>
    /// 加载 DPC_EXT 类源码
    /// </summary>
    [RelayCommand]
    private async Task LoadDpcExtSourceAsync()
    {
        if (SelectedService is null || string.IsNullOrEmpty(SelectedService.DpcExtClassName))
        {
            StatusMessage = "无可用的 DPC_EXT 类名";
            return;
        }

        IsLoading = true;
        StatusMessage = $"正在加载 {SelectedService.DpcExtClassName} 源码...";

        try
        {
            var (source, actualClassName) = await _adtService.GetAbapClassSourceAsync(SelectedService.DpcExtClassName);
            ClassSource = source;

            // 如果实际命中的类名与推导的不同，更新模型并通知 UI 刷新
            if (!string.Equals(SelectedService.DpcExtClassName, actualClassName, StringComparison.OrdinalIgnoreCase))
            {
                SelectedService.DpcExtClassName = actualClassName;
                OnPropertyChanged(nameof(SelectedService));
            }

            StatusMessage = $"已加载: {actualClassName}";
        }
        catch (Exception ex)
        {
            ClassSource = $"// 加载失败: {ex.Message}";
            StatusMessage = $"加载源码失败: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }
}
