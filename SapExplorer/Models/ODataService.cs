namespace SapExplorer.Models;

/// <summary>
/// OData 服务模型 (来自 Gateway CatalogService)
/// </summary>
public class ODataService
{
    public string Title { get; set; } = string.Empty;
    public string TechnicalServiceName { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string ServiceUrl { get; set; } = string.Empty;
    public string DpcExtClassName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

/// <summary>
/// OData EntityType 简要模型
/// </summary>
public class ODataEntity
{
    public string Name { get; set; } = string.Empty;
    public string Namespace { get; set; } = string.Empty;
    public List<ODataProperty> Properties { get; set; } = [];
}

/// <summary>
/// OData Entity 属性
/// </summary>
public class ODataProperty
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public bool IsKey { get; set; }
    public int? MaxLength { get; set; }
}
