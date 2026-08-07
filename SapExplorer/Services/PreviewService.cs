using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;

namespace SapExplorer.Services;

/// <summary>
/// 本地 HTTP 预览服务 - 托管本地缓存的 UI5 应用文件，支持 OData 代理和 UI5 资源代理
/// </summary>
public class PreviewService : IDisposable
{
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _serverTask;
    private string _localAppPath = string.Empty;
    private int _port;

    private PreviewContentAdapter? _contentAdapter;
    private PreviewProxyHandler? _proxyHandler;

    public bool IsRunning => _listener?.IsListening ?? false;
    public string? PreviewUrl => IsRunning ? $"http://localhost:{_port}/" : null;

    /// <summary>
    /// 启动预览服务器
    /// </summary>
    /// <param name="localAppPath">本地应用源码目录（优先读取 edited，回退 source）</param>
    /// <param name="preferredPort">首选端口号</param>
    /// <param name="adtService">可选的 ADT 服务，用于代理 OData 和 UI5 资源请求</param>
    /// <returns>实际监听的 URL</returns>
    public Task<string> StartAsync(string localAppPath, int preferredPort = 8088, ISapAdtService? adtService = null)
    {
        // 如果已在运行，先停止
        Stop();

        _localAppPath = localAppPath;
        _port = preferredPort;
        _cts = new CancellationTokenSource();

        // 始终初始化内容适配器（HTML bootstrap CDN 适配不依赖 SAP 连接）
        var localProxyUrl = $"http://localhost:{_port}";
        _contentAdapter = new PreviewContentAdapter(localProxyUrl);

        // 代理处理器仅在有 SAP 连接时启用（用于 OData 和 UI5 资源代理）
        if (adtService?.IsConfigured == true && adtService.CurrentSystem is not null)
        {
            var system = adtService.CurrentSystem;
            _proxyHandler = new PreviewProxyHandler(
                system.Url,
                adtService.CurrentUsername,
                adtService.CurrentPassword);
        }

        // 尝试绑定端口，如失败则递增
        while (_port < preferredPort + 10)
        {
            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add($"http://localhost:{_port}/");
                _listener.Start();
                break;
            }
            catch (HttpListenerException)
            {
                _port++;
                _listener?.Close();
                _listener = null;
            }
        }

        if (_listener is null || !_listener.IsListening)
            throw new InvalidOperationException("无法启动预览服务器：所有端口均被占用");

        // 后台处理请求
        _serverTask = Task.Run(() => ProcessRequestsAsync(_cts.Token));

        var url = $"http://localhost:{_port}/";
        return Task.FromResult(url);
    }

    private async Task ProcessRequestsAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener?.IsListening == true)
        {
            try
            {
                var context = await _listener.GetContextAsync();
                _ = HandleRequestAsync(context);
            }
            catch (HttpListenerException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        var path = context.Request.Url?.LocalPath?.TrimStart('/') ?? "index.html";
        if (string.IsNullOrEmpty(path)) path = "index.html";

        // 添加 CORS 支持（包括 OPTIONS preflight）
        context.Response.Headers.Add("Access-Control-Allow-Origin", "*");
        context.Response.Headers.Add("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS");
        context.Response.Headers.Add("Access-Control-Allow-Headers", "*");

        if (context.Request.HttpMethod == "OPTIONS")
        {
            context.Response.StatusCode = 204;
            context.Response.Close();
            return;
        }

        // Route 1: OData/SAP 代理
        if (path.StartsWith("proxy/sap/") && _proxyHandler != null)
        {
            var sapPath = "/" + path.Substring("proxy".Length); // → /sap/opu/odata/...
            var query = context.Request.Url?.Query?.TrimStart('?');
            var (status, contentType, content) = await _proxyHandler.ProxyRequestAsync(sapPath, query);

            context.Response.StatusCode = status;
            context.Response.ContentType = contentType;
            context.Response.ContentLength64 = content.Length;
            await context.Response.OutputStream.WriteAsync(content);
            context.Response.Close();
            return;
        }

        // Route 2: UI5 resources 代理（当本地没有时从 SAP 后端获取）
        if (path.StartsWith("resources/") && _proxyHandler != null)
        {
            var resourcePath = "/" + path; // → /resources/sap-ui-core.js
            var query = context.Request.Url?.Query?.TrimStart('?');
            var (status, contentType, content) = await _proxyHandler.ProxyRequestAsync(resourcePath, query);

            context.Response.StatusCode = status;
            context.Response.ContentType = contentType;
            context.Response.ContentLength64 = content.Length;
            await context.Response.OutputStream.WriteAsync(content);
            context.Response.Close();
            return;
        }

        // Route 3: 本地文件（带内容适配）
        var editedFile = Path.Combine(_localAppPath, "edited", path.Replace('/', Path.DirectorySeparatorChar));
        var sourceFile = Path.Combine(_localAppPath, "source", path.Replace('/', Path.DirectorySeparatorChar));
        var filePath = File.Exists(editedFile) ? editedFile : sourceFile;

        if (File.Exists(filePath))
        {
            var fileContent = await File.ReadAllBytesAsync(filePath);

            // 对 HTML 进行 UI5 bootstrap 适配
            if (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase) && _contentAdapter != null)
            {
                var html = Encoding.UTF8.GetString(fileContent);
                html = _contentAdapter.AdaptHtml(html);
                fileContent = Encoding.UTF8.GetBytes(html);
            }
            // 对 manifest.json 进行 OData URI 适配
            else if (path.EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase) && _contentAdapter != null)
            {
                var manifest = Encoding.UTF8.GetString(fileContent);
                manifest = _contentAdapter.AdaptManifest(manifest);
                fileContent = Encoding.UTF8.GetBytes(manifest);
            }

            context.Response.StatusCode = 200;
            context.Response.ContentType = GetMimeType(filePath);
            context.Response.ContentLength64 = fileContent.Length;
            await context.Response.OutputStream.WriteAsync(fileContent);
        }
        else if (path == "index.html" && _contentAdapter != null)
        {
            // index.html 不存在时，尝试从 manifest.json 动态生成
            var sourceDir = Path.Combine(_localAppPath, "source");
            var generated = _contentAdapter.GenerateIndexHtml(sourceDir);
            if (generated != null)
            {
                var fileContent = Encoding.UTF8.GetBytes(generated);
                context.Response.StatusCode = 200;
                context.Response.ContentType = "text/html; charset=utf-8";
                context.Response.ContentLength64 = fileContent.Length;
                await context.Response.OutputStream.WriteAsync(fileContent);
            }
            else
            {
                context.Response.StatusCode = 404;
                var notFound = Encoding.UTF8.GetBytes("index.html not found and cannot be generated (missing manifest.json)");
                await context.Response.OutputStream.WriteAsync(notFound);
            }
        }
        else
        {
            context.Response.StatusCode = 404;
            var notFound = Encoding.UTF8.GetBytes($"File not found: {path}");
            await context.Response.OutputStream.WriteAsync(notFound);
        }

        context.Response.Close();
    }

    private static string GetMimeType(string filePath)
    {
        return Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".js" => "application/javascript; charset=utf-8",
            ".json" => "application/json; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".xml" => "application/xml; charset=utf-8",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".woff" => "font/woff",
            ".woff2" => "font/woff2",
            ".ttf" => "font/ttf",
            ".ico" => "image/x-icon",
            _ => "application/octet-stream"
        };
    }

    /// <summary>
    /// 在默认浏览器中打开预览
    /// </summary>
    public void OpenInBrowser()
    {
        if (PreviewUrl is null) return;
        Process.Start(new ProcessStartInfo(PreviewUrl) { UseShellExecute = true });
    }

    /// <summary>
    /// 停止预览服务器
    /// </summary>
    public void Stop()
    {
        _cts?.Cancel();
        _listener?.Stop();
        _listener?.Close();
        _listener = null;
        _cts?.Dispose();
        _cts = null;

        // 释放代理处理器
        _proxyHandler?.Dispose();
        _proxyHandler = null;
        _contentAdapter = null;
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }
}
