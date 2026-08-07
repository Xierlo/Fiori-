using System.Text.Json.Serialization;

namespace SapExplorer.Models;

/// <summary>
/// 工作区持久化状态 - 应用关闭时保存，重启时恢复
/// </summary>
public class WorkspaceState
{
    [JsonPropertyName("systemId")]
    public string? SystemId { get; set; }

    [JsonPropertyName("username")]
    public string? Username { get; set; }

    [JsonPropertyName("lastAppName")]
    public string? LastAppName { get; set; }

    [JsonPropertyName("lastFilePath")]
    public string? LastFilePath { get; set; }

    [JsonPropertyName("wasConnected")]
    public bool WasConnected { get; set; }

    [JsonPropertyName("themeName")]
    public string ThemeName { get; set; } = "Dark";
}
