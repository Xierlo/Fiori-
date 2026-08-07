namespace SapExplorer.Services;

/// <summary>
/// MCP (Model Context Protocol) 工具调用服务 - 预留接口
/// 后续可接入 SAP MCP Server 进行 AI 辅助分析
/// </summary>
public class McpService
{
    /// <summary>
    /// 预留：通过 MCP 调用 SAP 工具
    /// </summary>
    public Task<string> CallToolAsync(string toolName, Dictionary<string, object>? parameters = null)
    {
        throw new NotImplementedException("MCP 集成尚未实现");
    }
}
