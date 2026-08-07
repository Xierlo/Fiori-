using System.IO;
using System.Text;
using SapExplorer.Models;

namespace SapExplorer.Services;

/// <summary>
/// 本地源码缓存服务实现 - 将SAP应用源码缓存到本地磁盘
/// </summary>
public class LocalCacheService : ILocalCacheService
{
    private readonly ISapAdtService _adtService;

    /// <summary>
    /// 本地缓存根路径，使用 EXE 所在目录下的 data\cache 子文件夹。
    /// 目录结构：<exe-dir>\data\cache\{SystemId}\{AppName}\source\ 和 …\edited\
    /// 支持自包含单文件发布
    /// </summary>
    private static readonly string CacheRoot = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "data", "cache");

    /// <summary>
    /// UTF-8 无 BOM 编码
    /// </summary>
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    public LocalCacheService(ISapAdtService adtService)
    {
        _adtService = adtService;

        // 确保缓存根目录存在
        Directory.CreateDirectory(CacheRoot);
    }

    // ── 路径计算 ──────────────────────────────────────────────

    /// <inheritdoc/>
    public string GetAppCachePath(string systemId, string appName)
    {
        return Path.Combine(CacheRoot, systemId, appName);
    }

    private string GetSourceDir(string systemId, string appName)
        => Path.Combine(GetAppCachePath(systemId, appName), "source");

    private string GetEditedDir(string systemId, string appName)
        => Path.Combine(GetAppCachePath(systemId, appName), "edited");

    /// <summary>
    /// 将 SAP 文件路径（以 / 分隔）转换为本地磁盘路径
    /// </summary>
    private static string ToLocalPath(string baseDir, string filePath)
    {
        var relative = filePath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        return Path.Combine(baseDir, relative);
    }

    /// <summary>
    /// 将本地磁盘相对路径转换为 SAP 文件路径（以 / 分隔）
    /// </summary>
    private static string ToSapPath(string localRelativePath)
        => localRelativePath.Replace(Path.DirectorySeparatorChar, '/').TrimStart('/');

    // ── 缓存检查 ──────────────────────────────────────────────

    /// <inheritdoc/>
    public bool HasCache(string systemId, string appName)
    {
        var sourceDir = GetSourceDir(systemId, appName);
        return Directory.Exists(sourceDir) && Directory.EnumerateFileSystemEntries(sourceDir).Any();
    }

    // ── 拉取源码 ──────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task PullAppAsync(string systemId, string appName, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var sourceDir = GetSourceDir(systemId, appName);

        // 清空旧的 source 目录
        if (Directory.Exists(sourceDir))
            Directory.Delete(sourceDir, recursive: true);
        Directory.CreateDirectory(sourceDir);

        // 收集所有文件（递归遍历 SAP 文件树）
        var allFiles = new List<(string FullPath, long Size)>();
        await CollectFilesRecursiveAsync(appName, null, allFiles, ct);

        if (allFiles.Count == 0)
        {
            progress?.Report(100);
            return;
        }

        // 逐个下载并写入本地
        for (var i = 0; i < allFiles.Count; i++)
        {
            ct.ThrowIfCancellationRequested();

            var (filePath, _) = allFiles[i];
            try
            {
                var content = await _adtService.GetFileContentAsync(appName, filePath, ct);
                var localPath = ToLocalPath(sourceDir, filePath);

                // 确保目录存在
                var dir = Path.GetDirectoryName(localPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                await File.WriteAllTextAsync(localPath, content, Utf8NoBom, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 单个文件拉取失败不中断整体流程，但记录到 stderr（后续可加日志）
                System.Diagnostics.Debug.WriteLine($"拉取文件失败 {filePath}: {ex.Message}");
            }

            // 报告进度
            var percent = (int)((i + 1) * 100.0 / allFiles.Count);
            progress?.Report(percent);
        }
    }

    /// <summary>
    /// 递归收集 SAP 文件树中的所有非目录文件
    /// </summary>
    private async Task CollectFilesRecursiveAsync(
        string appName, string? folderPath,
        List<(string FullPath, long Size)> result,
        CancellationToken ct)
    {
        var files = await _adtService.GetAppFilesAsync(appName, folderPath, ct);

        foreach (var file in files)
        {
            if (file.IsDirectory)
            {
                // 递归获取子目录内容
                await CollectFilesRecursiveAsync(appName, file.FullPath, result, ct);
            }
            else
            {
                result.Add((file.FullPath, file.FileSize));
            }
        }
    }

    // ── 保存文件 ──────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task SaveFileAsync(string systemId, string appName, string filePath, string content)
    {
        var editedDir = GetEditedDir(systemId, appName);
        var localPath = ToLocalPath(editedDir, filePath);

        var dir = Path.GetDirectoryName(localPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        await File.WriteAllTextAsync(localPath, content, Utf8NoBom);
    }

    // ── 读取文件 ──────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<string> ReadFileAsync(string systemId, string appName, string filePath)
    {
        // 优先从 edited 目录读取
        var editedPath = ToLocalPath(GetEditedDir(systemId, appName), filePath);
        if (File.Exists(editedPath))
            return await File.ReadAllTextAsync(editedPath, Utf8NoBom);

        // 回退到 source 目录
        var sourcePath = ToLocalPath(GetSourceDir(systemId, appName), filePath);
        if (File.Exists(sourcePath))
            return await File.ReadAllTextAsync(sourcePath, Utf8NoBom);

        throw new FileNotFoundException(
            $"文件在本地缓存中不存在: {filePath}", filePath);
    }

    // ── 文件树 ────────────────────────────────────────────────

    /// <inheritdoc/>
    public Task<List<AppFile>> GetLocalFileTreeAsync(string systemId, string appName)
    {
        var sourceDir = GetSourceDir(systemId, appName);
        var result = new List<AppFile>();

        if (!Directory.Exists(sourceDir))
            return Task.FromResult(result);

        BuildTreeFromDirectory(sourceDir, sourceDir, result);

        return Task.FromResult(result);
    }

    /// <summary>
    /// 递归扫描目录构建 AppFile 树
    /// </summary>
    private void BuildTreeFromDirectory(string rootDir, string currentDir, IList<AppFile> result)
    {
        // 目录
        foreach (var dir in Directory.GetDirectories(currentDir))
        {
            var relativePath = Path.GetRelativePath(rootDir, dir);
            var appFile = new AppFile
            {
                Name = Path.GetFileName(dir),
                FullPath = ToSapPath(relativePath),
                IsDirectory = true,
                IsLoaded = true
            };

            // 递归填充子节点
            BuildTreeFromDirectory(rootDir, dir, appFile.Children);

            result.Add(appFile);
        }

        // 文件
        foreach (var file in Directory.GetFiles(currentDir))
        {
            var relativePath = Path.GetRelativePath(rootDir, file);
            var fileInfo = new FileInfo(file);
            result.Add(new AppFile
            {
                Name = Path.GetFileName(file),
                FullPath = ToSapPath(relativePath),
                IsDirectory = false,
                FileSize = fileInfo.Length,
                IsLoaded = true
            });
        }
    }

    // ── 清空缓存 ──────────────────────────────────────────────

    /// <inheritdoc/>
    public Task ClearCacheAsync(string systemId, string appName)
    {
        var cachePath = GetAppCachePath(systemId, appName);
        if (Directory.Exists(cachePath))
            Directory.Delete(cachePath, recursive: true);
        return Task.CompletedTask;
    }

    // ── 已修改文件 ────────────────────────────────────────────

    /// <inheritdoc/>
    public Task<List<string>> GetModifiedFilesAsync(string systemId, string appName)
    {
        var sourceDir = GetSourceDir(systemId, appName);
        var editedDir = GetEditedDir(systemId, appName);
        var modified = new List<string>();

        if (!Directory.Exists(editedDir))
            return Task.FromResult(modified);

        // 遍历 edited 目录中的所有文件
        foreach (var editedFile in Directory.GetFiles(editedDir, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(editedDir, editedFile);
            var sapPath = ToSapPath(relativePath);
            var sourceFile = ToLocalPath(sourceDir, sapPath);

            if (!File.Exists(sourceFile))
            {
                // source 中不存在 → 新增文件，视为已修改
                modified.Add(sapPath);
                continue;
            }

            // 对比内容
            var editedContent = File.ReadAllText(editedFile, Utf8NoBom);
            var sourceContent = File.ReadAllText(sourceFile, Utf8NoBom);

            if (!string.Equals(editedContent, sourceContent, StringComparison.Ordinal))
                modified.Add(sapPath);
        }

        return Task.FromResult(modified);
    }
}
