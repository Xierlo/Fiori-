using SapExplorer.Models;

namespace SapExplorer.Services;

/// <summary>
/// SAP ADT (ABAP Development Tools) REST API 服务接口
/// </summary>
public interface ISapAdtService
{
    /// <summary>
    /// 配置当前连接的系统与凭据
    /// </summary>
    void Configure(SapSystem system, string username, string password);

    /// <summary>
    /// 断开当前连接，清除内部状态
    /// </summary>
    void Disconnect();

    /// <summary>
    /// 获取当前是否已配置连接
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// 获取当前连接的系统标识
    /// </summary>
    string CurrentSystemId { get; }

    /// <summary>获取当前连接的 SAP 系统配置</summary>
    SapSystem? CurrentSystem { get; }

    /// <summary>获取当前用户名</summary>
    string CurrentUsername { get; }

    /// <summary>获取当前密码</summary>
    string CurrentPassword { get; }

    // ── Fiori / UI5 BSP ──────────────────────────────────────

    /// <summary>
    /// 列出所有 UI5 BSP 应用
    /// </summary>
    Task<List<FioriApp>> GetFioriAppsAsync(CancellationToken ct = default);

    /// <summary>
    /// 获取应用的文件目录 (Atom Feed)。指定 folderPath 可获取子目录内容；省略时获取应用根目录。
    /// </summary>
    Task<List<AppFile>> GetAppFilesAsync(string appName, string? folderPath = null, CancellationToken ct = default);

    /// <summary>
    /// 获取单个文件的文本内容
    /// </summary>
    Task<string> GetFileContentAsync(string appName, string filePath, CancellationToken ct = default);

    /// <summary>
    /// 上传文件内容到SAP BSP应用（PUT）
    /// </summary>
    Task<bool> UploadFileContentAsync(string appName, string filePath, string content, string? transportNo = null, CancellationToken ct = default);

    /// <summary>
    /// 创建传输请求
    /// </summary>
    Task<string> CreateTransportRequestAsync(string description, CancellationToken ct = default);

    /// <summary>
    /// 获取当前用户的可修改传输请求列表
    /// </summary>
    Task<List<string>> GetUserTransportsAsync(CancellationToken ct = default);

    // ── OData ────────────────────────────────────────────────

    /// <summary>
    /// 列出所有 OData 服务 (Gateway CatalogService)
    /// </summary>
    Task<List<ODataService>> GetODataServicesAsync(CancellationToken ct = default);

    /// <summary>
    /// 获取 OData 服务的 metadata XML
    /// </summary>
    Task<string> GetODataMetadataAsync(string serviceName, CancellationToken ct = default);

    /// <summary>
    /// 从 metadata XML 解析 EntityType 列表
    /// </summary>
    Task<List<ODataEntity>> GetODataEntitiesAsync(string serviceName, CancellationToken ct = default);

    // ── ABAP Source ──────────────────────────────────────────

    /// <summary>
    /// 获取 ABAP 类源码 (DPC_EXT 等)，返回实际命中的类名
    /// </summary>
    Task<(string Source, string ActualClassName)> GetAbapClassSourceAsync(string className, CancellationToken ct = default);

    /// <summary>
    /// 获取 ABAP 类实现中的方法列表（DPC_EXT 的 *_GET_ENTITYSET / *_GET_ENTITY）
    /// </summary>
    Task<List<string>> GetClassMethodsAsync(string className, CancellationToken ct = default);
}
