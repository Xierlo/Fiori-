namespace SapExplorer.Models;

/// <summary>
/// Fiori / UI5 BSP 应用模型
/// </summary>
public class FioriApp
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string PackageName { get; set; } = string.Empty;
    public string Transport { get; set; } = string.Empty;
    public DateTime? ChangedAt { get; set; }
    public string ChangedBy { get; set; } = string.Empty;
}
