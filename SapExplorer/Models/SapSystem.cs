namespace SapExplorer.Models;

/// <summary>
/// SAP系统连接配置模型
/// </summary>
public class SapSystem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Client { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;

    public override string ToString() => Name;
}

/// <summary>
/// appsettings.json 根配置
/// </summary>
public class AppConfiguration
{
    public List<SapSystem> SapSystems { get; set; } = [];
}
