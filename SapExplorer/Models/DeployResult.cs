namespace SapExplorer.Models;

/// <summary>
/// 部署结果
/// </summary>
public record DeployResult(bool Success, string? TransportNo, string Message, List<string> DeployedFiles);
