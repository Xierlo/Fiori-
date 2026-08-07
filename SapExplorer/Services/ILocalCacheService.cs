using SapExplorer.Models;

namespace SapExplorer.Services;

/// <summary>
/// 本地源码缓存服务 - 将SAP应用源码缓存到本地磁盘
/// </summary>
public interface ILocalCacheService
{
    /// <summary>
    /// 从SAP拉取应用全部源码到本地缓存
    /// </summary>
    Task PullAppAsync(string systemId, string appName, IProgress<int>? progress = null, CancellationToken ct = default);

    /// <summary>
    /// 保存编辑后的文件到本地缓存
    /// </summary>
    Task SaveFileAsync(string systemId, string appName, string filePath, string content);

    /// <summary>
    /// 从本地缓存读取文件内容
    /// </summary>
    Task<string> ReadFileAsync(string systemId, string appName, string filePath);

    /// <summary>
    /// 获取应用的本地缓存根目录路径
    /// </summary>
    string GetAppCachePath(string systemId, string appName);

    /// <summary>
    /// 从本地缓存目录构建文件树
    /// </summary>
    Task<List<AppFile>> GetLocalFileTreeAsync(string systemId, string appName);

    /// <summary>
    /// 检查应用是否已有本地缓存
    /// </summary>
    bool HasCache(string systemId, string appName);

    /// <summary>
    /// 清空应用的本地缓存
    /// </summary>
    Task ClearCacheAsync(string systemId, string appName);

    /// <summary>
    /// 获取已修改文件列表（对比原始内容）
    /// </summary>
    Task<List<string>> GetModifiedFilesAsync(string systemId, string appName);
}
