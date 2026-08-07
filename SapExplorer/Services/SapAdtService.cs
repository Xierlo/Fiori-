using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using SapExplorer.Models;

namespace SapExplorer.Services;

/// <summary>
/// SAP ADT REST API 实现
/// </summary>
public class SapAdtService : ISapAdtService, IDisposable
{
    private HttpClient? _httpClient;
    private SapSystem? _system;
    private string _username = string.Empty;
    private string _password = string.Empty;

    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace AtomApp = "http://purl.org/atom/app#";
    private static readonly XNamespace AtomAppW3C = "http://www.w3.org/2007/app";
    private static readonly XNamespace Edmx = "http://schemas.microsoft.com/ado/2007/06/edmx";
    private static readonly XNamespace Edm = "http://schemas.microsoft.com/ado/2008/09/edm";
    private static readonly XNamespace SapMdata = "http://www.sap.com/Protocols/SAPData";

    public bool IsConfigured => _httpClient is not null && _system is not null;
    public string CurrentSystemId => _system?.Id ?? string.Empty;
    public SapSystem? CurrentSystem => _system;
    public string CurrentUsername => _username ?? string.Empty;
    public string CurrentPassword => _password ?? string.Empty;

    public void Configure(SapSystem system, string username, string password)
    {
        _system = system;
        _username = username;
        _password = password;

        _httpClient?.Dispose();

        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
            UseProxy = false
        };

        _httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri(system.Url.TrimEnd('/')),
            Timeout = TimeSpan.FromSeconds(60)
        };

        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
    }

    public void Dispose()
    {
        _httpClient?.Dispose();
        _httpClient = null;
    }

    /// <summary>
    /// 断开当前连接，清除内部状态
    /// </summary>
    public void Disconnect()
    {
        _httpClient?.Dispose();
        _httpClient = null;
        _system = null;
        _username = string.Empty;
        _password = string.Empty;
    }

    // ── Helpers ───────────────────────────────────────────────

    private HttpClient Client => _httpClient ?? throw new InvalidOperationException("服务未配置，请先调用 Configure");

    private string BuildUrl(string path, Dictionary<string, string>? extraParams = null)
    {
        var separator = path.Contains('?') ? '&' : '?';
        var url = $"{path}{separator}sap-client={_system!.Client}&sap-language={_system.Language}";
        if (extraParams is not null)
        {
            foreach (var (key, value) in extraParams)
                url += $"&{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}";
        }
        return url;
    }

    private async Task<string> GetStringAsync(string url, string accept, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        using var response = await Client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    private async Task<byte[]> GetBytesAsync(string url, string accept, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        using var response = await Client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    // ── Fiori / UI5 BSP ──────────────────────────────────────

    public async Task<List<FioriApp>> GetFioriAppsAsync(CancellationToken ct = default)
    {
        var url = BuildUrl("/sap/bc/adt/filestore/ui5-bsp/objects",
            new Dictionary<string, string> { ["$filter"] = "name eq '*'" });

        var xml = await GetStringAsync(url, "application/atom+xml", ct);
        var doc = XDocument.Parse(xml);
        var apps = new List<FioriApp>();

        foreach (var entry in doc.Descendants(Atom + "entry"))
        {
            var app = new FioriApp
            {
                Name = entry.Element(Atom + "title")?.Value ?? string.Empty,
                Description = entry.Element(Atom + "summary")?.Value ?? string.Empty,
            };

            // 解析 ADT 扩展属性
            foreach (var content in entry.Elements(Atom + "content"))
            {
                var src = content.Attribute("src")?.Value;
                if (src is not null) break;
            }

            // 尝试从 category / id 提取额外信息
            var categories = entry.Elements(Atom + "category").ToList();
            foreach (var cat in categories)
            {
                var term = cat.Attribute("term")?.Value;
                var scheme = cat.Attribute("scheme")?.Value;
                if (term is not null && scheme?.Contains("package") == true)
                    app.PackageName = term;
            }

            var updated = entry.Element(Atom + "updated")?.Value;
            if (DateTime.TryParse(updated, out var dt))
                app.ChangedAt = dt;

            var author = entry.Element(Atom + "author")?.Element(Atom + "name")?.Value;
            if (author is not null)
                app.ChangedBy = author;

            apps.Add(app);
        }

        return apps.OrderBy(a => a.Name).ToList();
    }

    public async Task<List<AppFile>> GetAppFilesAsync(string appName, string? folderPath = null, CancellationToken ct = default)
    {
        // ADT filestore 对象名：appName 或 appName/folderPath，'/' 需要编码为 %2F
        var objectPath = string.IsNullOrEmpty(folderPath)
            ? appName
            : $"{appName}/{folderPath.Trim('/').Replace("\\", "/")}";
        var encodedObject = Uri.EscapeDataString(objectPath);
        var url = BuildUrl($"/sap/bc/adt/filestore/ui5-bsp/objects/{encodedObject}/content");

        // 使用更宽泛的 Accept 头，兼容 Atom Feed 和 AtomPub Service Document
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/atom+xml"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/atomsvc+xml"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xml"));

        using var response = await Client.SendAsync(request, ct);

        // 不静默吞掉 HTTP 错误，抛出含状态码和响应预览的异常
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            var errPreview = errorBody.Length > 500 ? errorBody[..500] : errorBody;
            throw new InvalidOperationException(
                $"获取文件列表失败: HTTP {(int)response.StatusCode} {response.StatusCode}\n{errPreview}");
        }

        var xml = await response.Content.ReadAsStringAsync(ct);

        XDocument doc;
        try
        {
            doc = XDocument.Parse(xml);
        }
        catch (Exception ex)
        {
            var previewLog = xml.Length > 500 ? xml[..500] : xml;
            throw new InvalidOperationException(
                $"解析文件列表 XML 失败: {ex.Message}\n响应前500字符:\n{previewLog}", ex);
        }

        var files = new List<AppFile>();

        // SAP ADT filestore 返回 AtomPub Service Document 格式
        // 兼容两种命名空间: W3C标准 (http://www.w3.org/2007/app) 和 旧版 (http://purl.org/atom/app#)
        var appNamespaces = new[] { AtomAppW3C, AtomApp };

        // 方式 1: 解析 app:collection (目录和文件)
        var collections = FindByNamespacesOrLocalName(doc, "collection", appNamespaces);
        foreach (var collection in collections)
        {
            var href = collection.Attribute("href")?.Value ?? string.Empty;
            if (string.IsNullOrEmpty(href)) continue;

            var fullPath = ResolveAppRelativePath(href, appName, folderPath);
            if (string.IsNullOrEmpty(fullPath)) continue;

            // 从 accept 子元素判断类型（W3C AtomPub 标准）
            var acceptValues = collection.Elements()
                .Where(e => e.Name.LocalName == "accept")
                .Select(e => e.Value)
                .ToList();

            // 从 category 子元素获取 term 属性
            var categoryTerms = collection.Elements()
                .Where(e => e.Name.LocalName == "category")
                .Select(c => c.Attribute("term")?.Value ?? "")
                .ToList();

            // 判断文件/目录: accept 含 atom/feed/xml → 目录; category 含 folder/dir → 目录; href 无扩展名 → 目录
            var lastSegment = fullPath.Contains('/')
                ? fullPath[(fullPath.LastIndexOf('/') + 1)..]
                : fullPath;
            var hasExtension = lastSegment.Contains('.');
            var isDir = acceptValues.Any(a => a.Contains("atom") || a.Contains("feed") || a.Contains("xml")) ||
                        categoryTerms.Any(c => c.Contains("folder") || c.Contains("collection") || c.Contains("dir")) ||
                        !hasExtension;

            // 提取文件大小
            long size = 0;
            var sizeAttr = collection.Elements()
                .FirstOrDefault(e => e.Name.LocalName == "content")?.Attribute("length")?.Value
                ?? collection.Attribute("length")?.Value;
            if (sizeAttr is not null) long.TryParse(sizeAttr, out size);

            files.Add(new AppFile
            {
                Name = GetFileName(fullPath),
                FullPath = fullPath,
                IsDirectory = isDir,
                FileSize = size
            });
        }

        // 方法 2: 查找 app:resource (文件)
        var resources = FindByNamespacesOrLocalName(doc, "resource", appNamespaces);
        foreach (var resource in resources)
        {
            var href = resource.Attribute("href")?.Value ?? string.Empty;
            if (string.IsNullOrEmpty(href)) continue;

            var fullPath = ResolveAppRelativePath(href, appName, folderPath);
            if (string.IsNullOrEmpty(fullPath)) continue;

            // 从 media type 或 category 判断是否是目录
            var mediaType = resource.Attribute("mediaType")?.Value ?? string.Empty;
            var categories = resource.Elements(Atom + "category")
                .Select(c => c.Attribute("term")?.Value ?? "").ToList();
            var isDir = mediaType.Contains("feed") || mediaType.Contains("folder") ||
                        categories.Any(c => c.Contains("folder") || c.Contains("collection"));

            // 提取文件大小
            long size = 0;
            var sizeAttr = resource.Element(Atom + "content")?.Attribute("length")?.Value
                        ?? resource.Attribute("length")?.Value;
            if (sizeAttr is not null) long.TryParse(sizeAttr, out size);

            files.Add(new AppFile
            {
                Name = GetFileName(fullPath),
                FullPath = fullPath,
                IsDirectory = isDir,
                FileSize = size
            });
        }

        // 方法 3: 兼容 atom:entry 格式 (某些 SAP 版本可能返回)
        if (files.Count == 0)
        {
            foreach (var entry in doc.Descendants(Atom + "entry"))
            {
                var title = entry.Element(Atom + "title")?.Value ?? string.Empty;
                var contentEl = entry.Element(Atom + "content");
                var contentType = contentEl?.Attribute("type")?.Value ?? string.Empty;
                var src = contentEl?.Attribute("src")?.Value ?? string.Empty;
                var linkHref = entry.Element(Atom + "link")?.Attribute("href")?.Value ?? string.Empty;

                var rawPath = ExtractPath(src) ?? ExtractPath(linkHref) ?? title;
                if (string.IsNullOrEmpty(rawPath)) continue; // 无法从 src/link/title 提取路径，跳过
                var fullPath = ResolveAppRelativePath(rawPath, appName, folderPath);
                if (string.IsNullOrEmpty(fullPath)) continue;

                // 从 category 判断是否是目录
                var categories = entry.Elements(Atom + "category")
                    .Select(c => c.Attribute("term")?.Value ?? "").ToList();
                var isDirectory = contentType.Contains("feed") || contentType.Contains("folder") ||
                                  categories.Any(c => c.Contains("folder") || c.Contains("collection"));

                long size = 0;
                var lengthAttr = contentEl?.Attribute("length")?.Value;
                if (lengthAttr is not null) long.TryParse(lengthAttr, out size);

                files.Add(new AppFile
                {
                    Name = GetFileName(fullPath),
                    FullPath = fullPath,
                    IsDirectory = isDirectory,
                    FileSize = size
                });
            }
        }

        return files;
    }

    /// <summary>
    /// 按多个命名空间查找元素，若均无匹配则回退到 LocalName 匹配（忽略命名空间）
    /// </summary>
    private static List<XElement> FindByNamespacesOrLocalName(XDocument doc, string localName, XNamespace[] namespaces)
    {
        foreach (var ns in namespaces)
        {
            var elements = doc.Descendants(ns + localName).ToList();
            if (elements.Count > 0)
                return elements;
        }

        // 回退：按 LocalName 匹配（忽略命名空间）
        return doc.Descendants().Where(e => e.Name.LocalName == localName).ToList();
    }

    /// <summary>
    /// 从 URL 路径中提取文件名
    /// </summary>
    private static string GetFileName(string path)
    {
        if (string.IsNullOrEmpty(path)) return string.Empty;
        var trimmed = path.TrimEnd('/');
        var lastSlash = trimmed.LastIndexOf('/');
        return lastSlash >= 0 ? trimmed[(lastSlash + 1)..] : trimmed;
    }

    /// <summary>
    /// 从 URL 中提取文件路径部分
    /// </summary>
    internal static string? ExtractPath(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        // URL 格式: /sap/bc/adt/filestore/ui5-bsp/objects/APPNAME/content/path/to/file.ext?sap-client=...
        // 需要提取 content/ 后面的路径部分

        // 先去掉查询字符串
        var queryIdx = url.IndexOf('?');
        var cleanUrl = queryIdx >= 0 ? url[..queryIdx] : url;

        // 情况1: URL 以 /content 结尾（无尾部斜杠），取 /content 之前的最后一段作为文件名
        if (cleanUrl.EndsWith("/content", StringComparison.OrdinalIgnoreCase))
        {
            var beforeContent = cleanUrl[..^"/content".Length];
            var lastSlash = beforeContent.LastIndexOf('/');
            var name = lastSlash >= 0 ? beforeContent[(lastSlash + 1)..] : beforeContent;
            return string.IsNullOrEmpty(name) ? null : Uri.UnescapeDataString(name);
        }

        // 情况2: URL 中有 /content/，取 content/ 后面的部分
        var contentIdx = cleanUrl.IndexOf("/content/", StringComparison.OrdinalIgnoreCase);
        if (contentIdx >= 0)
        {
            var path = cleanUrl[(contentIdx + "/content/".Length)..];
            return string.IsNullOrEmpty(path) ? null : Uri.UnescapeDataString(path);
        }

        return null;
    }

    /// <summary>
    /// 将 API 返回的 href/title 解析为相对于应用根目录的路径。
    /// 支持完整 ADT URL、应用根相对路径以及相对于当前 folderPath 的路径。
    /// </summary>
    private static string ResolveAppRelativePath(string? raw, string appName, string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        // 1. 如果是完整 ADT URL，先提取 content 后的路径，再剥离 appName 前缀
        var extracted = ExtractPath(raw);
        if (!string.IsNullOrEmpty(extracted))
        {
            var prefix = appName + "/";
            if (extracted.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                extracted = extracted[prefix.Length..];
            return extracted.TrimStart('/').Replace("\\", "/");
        }

        // 2. 否则视为相对于当前请求目录的相对路径
        var relative = raw.TrimStart('/').Replace("\\", "/");

        // 某些响应（如 atom:title）会包含 appName 前缀，统一剥离
        var appPrefix = appName + "/";
        if (relative.StartsWith(appPrefix, StringComparison.OrdinalIgnoreCase))
            relative = relative[appPrefix.Length..];

        if (string.IsNullOrEmpty(folderPath))
            return relative;

        var folder = folderPath.Trim('/').Replace("\\", "/");
        if (relative.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))
            return relative;

        return $"{folder}/{relative}";
    }

    public async Task<string> GetFileContentAsync(string appName, string filePath, CancellationToken ct = default)
    {
        // ADT filestore 将 appName + "/" + filePath 整体视为对象名，
        // 因此先拼接完整对象路径，再对整个对象名进行 URL 编码（'/' 编码为 %2F）
        var objectPath = $"{appName}/{filePath.TrimStart('/').Replace("\\", "/")}";
        var encodedObject = Uri.EscapeDataString(objectPath);
        var url = BuildUrl($"/sap/bc/adt/filestore/ui5-bsp/objects/{encodedObject}/content");
        var bytes = await GetBytesAsync(url, "application/octet-stream", ct);

        // 尝试 UTF-8 解码，BOM 检测
        try
        {
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return Encoding.Default.GetString(bytes);
        }
    }

    // ── Deploy / Upload ─────────────────────────────────────

    /// <summary>
    /// 获取 CSRF Token（用于写操作）
    /// </summary>
    private async Task<string> GetCsrfTokenAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BuildUrl("/sap/bc/adt/discovery"));
        request.Headers.Add("x-csrf-token", "Fetch");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xml"));

        using var response = await Client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        if (response.Headers.TryGetValues("x-csrf-token", out var values))
        {
            var token = values.FirstOrDefault();
            if (!string.IsNullOrEmpty(token))
                return token;
        }

        throw new InvalidOperationException("无法获取 CSRF Token：响应头中未包含 x-csrf-token");
    }

    public async Task<bool> UploadFileContentAsync(string appName, string filePath, string content, string? transportNo = null, CancellationToken ct = default)
    {
        // 1. 获取 CSRF token
        var csrfToken = await GetCsrfTokenAsync(ct);

        // 2. 构建 PUT URL
        var objectPath = $"{appName}/{filePath.TrimStart('/').Replace("\\", "/")}";
        var encodedObject = Uri.EscapeDataString(objectPath);
        var putUrl = BuildUrl($"/sap/bc/adt/filestore/ui5-bsp/objects/{encodedObject}/content");

        if (!string.IsNullOrEmpty(transportNo))
            putUrl += $"&corrNr={Uri.EscapeDataString(transportNo)}";

        // 3. 发送 PUT 请求
        using var request = new HttpRequestMessage(HttpMethod.Put, putUrl);
        request.Headers.Add("x-csrf-token", csrfToken);
        request.Content = new StringContent(content, Encoding.UTF8, "application/octet-stream");

        using var response = await Client.SendAsync(request, ct);

        // 4. 检查响应状态码 (200/201/204 = 成功)
        return response.StatusCode is
            System.Net.HttpStatusCode.OK or
            System.Net.HttpStatusCode.Created or
            System.Net.HttpStatusCode.NoContent;
    }

    public async Task<string> CreateTransportRequestAsync(string description, CancellationToken ct = default)
    {
        // 1. 获取 CSRF token
        var csrfToken = await GetCsrfTokenAsync(ct);

        // 2. 构建请求 XML
        var xml = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <tm:root xmlns:tm="http://www.sap.com/cts/adt/tm" tm:useraction="newrequest">
              <tm:request tm:desc="{System.Security.SecurityElement.Escape(description)}" tm:type="K" tm:target="" tm:cts_project="">
                <tm:task tm:owner="{System.Security.SecurityElement.Escape(_username)}" tm:desc="{System.Security.SecurityElement.Escape(description)}"/>
              </tm:request>
            </tm:root>
            """;

        // 3. POST 到 CTS transports
        using var request = new HttpRequestMessage(HttpMethod.Post, BuildUrl("/sap/bc/adt/cts/transports"));
        request.Headers.Add("x-csrf-token", csrfToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.sap.adt.cts.transports.v1+xml"));
        request.Content = new StringContent(xml, Encoding.UTF8, "application/vnd.sap.adt.cts.transports.v1+xml");

        using var response = await Client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        // 4. 从响应中提取传输请求号
        // 优先从 Location header 提取，格式: /sap/bc/adt/cts/transports/{DEVK900001}
        if (response.Headers.Location is { } location)
        {
            var segments = location.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length > 0)
                return Uri.UnescapeDataString(segments[^1]);
        }

        // 回退：从响应 body 解析
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!string.IsNullOrEmpty(body))
        {
            // 尝试从 body 中匹配请求号模式 (如 DEVK900001)
            var match = System.Text.RegularExpressions.Regex.Match(body, @"[A-Z]{3}K\d{6}");
            if (match.Success)
                return match.Value;
        }

        throw new InvalidOperationException("创建传输请求成功但无法解析请求号");
    }

    public async Task<List<string>> GetUserTransportsAsync(CancellationToken ct = default)
    {
        var url = BuildUrl("/sap/bc/adt/cts/transports",
            new Dictionary<string, string>
            {
                ["user"] = _username,
                ["status"] = "modifiable"
            });

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xml"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/atom+xml"));

        using var response = await Client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var xml = await response.Content.ReadAsStringAsync(ct);
        var doc = XDocument.Parse(xml);
        var transports = new List<string>();

        // 匹配传输请求号 (localname: request 或 entry)
        // 方式1: CTS XML 格式 <tm:request tm:number="...">
        var ns = "http://www.sap.com/cts/adt/tm";
        foreach (var el in doc.Descendants(XNamespace.Get(ns) + "request"))
        {
            var number = el.Attribute(XNamespace.Get(ns) + "number")?.Value;
            if (!string.IsNullOrEmpty(number))
                transports.Add(number);
        }

        // 方式2: Atom feed 格式 - 从 id/title 提取
        if (transports.Count == 0)
        {
            foreach (var entry in doc.Descendants(Atom + "entry"))
            {
                var id = entry.Element(Atom + "id")?.Value ?? entry.Element(Atom + "title")?.Value;
                if (!string.IsNullOrEmpty(id))
                {
                    var match = System.Text.RegularExpressions.Regex.Match(id, @"[A-Z]{3}K\d{6}");
                    if (match.Success)
                        transports.Add(match.Value);
                }
            }
        }

        return transports;
    }

    // ── OData ────────────────────────────────────────────────

    /// <summary>
    /// 安全地从 JsonElement 获取字符串值，兼容 Number/Boolean/Null 等非 String 类型
    /// </summary>
    private static string SafeGetString(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? "",
            JsonValueKind.Number => element.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null or JsonValueKind.Undefined => "",
            _ => element.ToString() ?? ""
        };
    }

    public async Task<List<ODataService>> GetODataServicesAsync(CancellationToken ct = default)
    {
        var url = BuildUrl("/sap/opu/odata/IWFND/CATALOGSERVICE;v=2/ServiceCollection",
            new Dictionary<string, string> { ["$format"] = "json" });

        var json = await GetStringAsync(url, "application/json", ct);
        var services = new List<ODataService>();

        // 使用 System.Text.Json 解析
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;

        // 尝试 d.results 结构
        JsonElement results;
        if (root.TryGetProperty("d", out var d) && d.TryGetProperty("results", out var r))
            results = r;
        else if (root.TryGetProperty("value", out var v))
            results = v;
        else
            return services;

        foreach (var item in results.EnumerateArray())
        {
            var svc = new ODataService
            {
                Title = item.TryGetProperty("Title", out var t) ? SafeGetString(t) : "",
                TechnicalServiceName = item.TryGetProperty("TechnicalServiceName", out var ts) ? SafeGetString(ts) : "",
                Version = item.TryGetProperty("TechnicalServiceVersion", out var ver) ? SafeGetString(ver) : "",
                Description = item.TryGetProperty("Description", out var desc) ? SafeGetString(desc) : "",
                ServiceUrl = item.TryGetProperty("ServiceUrl", out var su) ? SafeGetString(su) : "",
            };

            // 尝试从 TechnicalServiceName 推导 DPC_EXT 类名；TechnicalServiceName 为空时回退到 Title
            var baseServiceName = !string.IsNullOrEmpty(svc.TechnicalServiceName)
                ? svc.TechnicalServiceName
                : svc.Title;

            if (!string.IsNullOrEmpty(baseServiceName))
            {
                var svcName = baseServiceName.Replace("_SRV", "", StringComparison.OrdinalIgnoreCase)
                                             .Replace("_SRQ", "", StringComparison.OrdinalIgnoreCase);
                svc.DpcExtClassName = $"{svcName}_DPC_EXT";
            }

            services.Add(svc);
        }

        return services.OrderBy(s => s.Title).ToList();
    }

    public async Task<string> GetODataMetadataAsync(string serviceName, CancellationToken ct = default)
    {
        var url = BuildUrl($"/sap/opu/odata/sap/{Uri.EscapeDataString(serviceName)}/$metadata");
        return await GetStringAsync(url, "application/xml", ct);
    }

    public async Task<List<ODataEntity>> GetODataEntitiesAsync(string serviceName, CancellationToken ct = default)
    {
        var metadataXml = await GetODataMetadataAsync(serviceName, ct);
        var doc = XDocument.Parse(metadataXml);
        var entities = new List<ODataEntity>();

        // 查找所有 Schema
        foreach (var schema in doc.Descendants(Edmx + "DataServices").SelectMany(ds => ds.Elements()))
        {
            if (schema.Name.LocalName != "Schema") continue;

            var ns = schema.Attribute("Namespace")?.Value ?? "";

            foreach (var entityType in schema.Elements().Where(e => e.Name.LocalName == "EntityType"))
            {
                var entity = new ODataEntity
                {
                    Name = entityType.Attribute("Name")?.Value ?? "",
                    Namespace = ns
                };

                // Key 属性名
                var keyNames = new HashSet<string>();
                var keyElement = entityType.Elements().FirstOrDefault(e => e.Name.LocalName == "Key");
                if (keyElement is not null)
                {
                    foreach (var propRef in keyElement.Elements().Where(e => e.Name.LocalName == "PropertyRef"))
                    {
                        var keyName = propRef.Attribute("Name")?.Value;
                        if (keyName is not null) keyNames.Add(keyName);
                    }
                }

                // Properties
                foreach (var prop in entityType.Elements().Where(e => e.Name.LocalName == "Property"))
                {
                    var propModel = new ODataProperty
                    {
                        Name = prop.Attribute("Name")?.Value ?? "",
                        Type = prop.Attribute("Type")?.Value ?? "",
                        IsKey = keyNames.Contains(prop.Attribute("Name")?.Value ?? ""),
                    };

                    var maxLen = prop.Attribute("MaxLength")?.Value;
                    if (int.TryParse(maxLen, out var ml))
                        propModel.MaxLength = ml;

                    entity.Properties.Add(propModel);
                }

                entities.Add(entity);
            }
        }

        return entities;
    }

    // ── ABAP Source ──────────────────────────────────────────

    public async Task<(string Source, string ActualClassName)> GetAbapClassSourceAsync(string className, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(className))
            throw new ArgumentException("类名不能为空", nameof(className));

        var normalized = className.ToUpperInvariant().Trim();
        var candidates = new List<string> { normalized };

        if (normalized.StartsWith("ZCL_", StringComparison.OrdinalIgnoreCase))
            candidates.Add(normalized[4..]);
        else
            candidates.Add($"ZCL_{normalized}");

        if (normalized.StartsWith("CL_", StringComparison.OrdinalIgnoreCase))
            candidates.Add(normalized[3..]);
        else
            candidates.Add($"CL_{normalized}");

        HttpRequestException? lastEx = null;
        foreach (var name in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var url = BuildUrl($"/sap/bc/adt/oo/classes/{Uri.EscapeDataString(name)}/source/main");
            try
            {
                var source = await GetStringAsync(url, "text/plain", ct);
                return (source, name);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                lastEx = ex;
                continue;
            }
        }

        // 所有常见命名约定均未命中，尝试通过 ADT 搜索 API 查找真实类名
        var searchedName = await SearchClassAsync(normalized, ct).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(searchedName))
        {
            var searchUrl = BuildUrl($"/sap/bc/adt/oo/classes/{Uri.EscapeDataString(searchedName)}/source/main");
            try
            {
                var source = await GetStringAsync(searchUrl, "text/plain", ct);
                return (source, searchedName);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                lastEx = ex;
            }
        }

        throw lastEx ?? new HttpRequestException($"未找到 ABAP 类: {className}");
    }

    /// <summary>
    /// 通过 SAP ADT /oo/classes 搜索接口按名称模糊查找 DPC_EXT 类
    /// </summary>
    private async Task<string?> SearchClassAsync(string className, CancellationToken ct)
    {
        // 优先使用去掉 _DPC_EXT 后缀的基础名，扩大搜索命中率
        var baseName = className;
        if (baseName.EndsWith("_DPC_EXT", StringComparison.OrdinalIgnoreCase))
            baseName = baseName[..^"_DPC_EXT".Length];

        var query = $"*{baseName}*DPC_EXT*";
        var url = BuildUrl($"/sap/bc/adt/oo/classes?name={Uri.EscapeDataString(query)}");

        try
        {
            var xml = await GetStringAsync(url, "application/xml", ct);
            var doc = XDocument.Parse(xml);

            // 优先返回明确以 _DPC_EXT 结尾的类名
            foreach (var entry in doc.Descendants(Atom + "entry"))
            {
                var title = entry.Element(Atom + "title")?.Value;
                if (!string.IsNullOrEmpty(title) &&
                    title.EndsWith("_DPC_EXT", StringComparison.OrdinalIgnoreCase))
                {
                    return title.ToUpperInvariant();
                }
            }

            // 回退：返回第一个搜索结果
            return doc.Descendants(Atom + "entry")
                .Select(e => e.Element(Atom + "title")?.Value)
                .FirstOrDefault(t => !string.IsNullOrEmpty(t))
                ?.ToUpperInvariant();
        }
        catch
        {
            return null;
        }
    }

    public async Task<List<string>> GetClassMethodsAsync(string className, CancellationToken ct = default)
    {
        var (source, _) = await GetAbapClassSourceAsync(className, ct);
        var methods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 从类实现区匹配 METHOD <name>.
        var regex = new System.Text.RegularExpressions.Regex(
            @"^\s*METHOD\s+([A-Za-z0-9_]+)",
            System.Text.RegularExpressions.RegexOptions.Multiline);

        foreach (System.Text.RegularExpressions.Match match in regex.Matches(source))
        {
            var name = match.Groups[1].Value;
            if (name.EndsWith("_GET_ENTITYSET", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith("_GET_ENTITY", StringComparison.OrdinalIgnoreCase))
            {
                methods.Add(name.ToUpperInvariant());
            }
        }

        return methods.OrderBy(m => m).ToList();
    }

    // ── File Tree Builder ────────────────────────────────────

    internal static List<AppFile> BuildFileTree(List<AppFile> flatFiles)
    {
        var root = new List<AppFile>();
        var dirMap = new Dictionary<string, AppFile>(StringComparer.OrdinalIgnoreCase);

        // 先对文件按路径排序
        foreach (var file in flatFiles.OrderBy(f => f.FullPath))
        {
            var parts = file.FullPath.Split('/', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 1)
            {
                // 根级文件或目录
                root.Add(file);
                if (file.IsDirectory)
                    dirMap[file.FullPath] = file;
            }
            else
            {
                // 嵌套文件 - 确保父目录存在
                var parentPath = string.Join("/", parts[..^1]);
                if (!dirMap.TryGetValue(parentPath, out var parent))
                {
                    parent = new AppFile
                    {
                        Name = parts[^2],
                        FullPath = parentPath,
                        IsDirectory = true
                    };
                    dirMap[parentPath] = parent;

                    // 递归确保所有祖先目录
                    EnsureAncestors(dirMap, root, parentPath, parts);

                    // 加固：确保顶层虚拟父目录加入 root
                    if (!parentPath.Contains('/') && !root.Contains(parent))
                        root.Add(parent);
                }

                file.Name = parts[^1];
                parent.Children.Add(file);
            }
        }

        return root;
    }

    internal static void EnsureAncestors(Dictionary<string, AppFile> dirMap, List<AppFile> root, string path, string[] originalParts)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

        // 单段路径：顶层根目录，确保存在并加入 root
        if (parts.Length == 1)
        {
            if (!dirMap.TryGetValue(path, out var existing))
            {
                existing = new AppFile
                {
                    Name = parts[0],
                    FullPath = path,
                    IsDirectory = true
                };
                dirMap[path] = existing;
            }
            // 确保顶层目录在 root 中（可能之前被 BuildFileTree 创建但未加入 root）
            if (!root.Contains(existing))
                root.Add(existing);
            return;
        }

        // 多段路径：确保父目录存在并链接到其父
        var parentPath = string.Join("/", parts[..^1]);
        if (!dirMap.ContainsKey(parentPath))
        {
            var parentParts = parentPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var parent = new AppFile
            {
                Name = parentParts[^1],
                FullPath = parentPath,
                IsDirectory = true
            };
            dirMap[parentPath] = parent;

            // 递归确保所有祖先（可能创建并覆盖 parentPath 对应的单段根目录）
            EnsureAncestors(dirMap, root, parentPath, originalParts);

            // 将 parent 添加到其父目录的 Children
            if (parentParts.Length > 1)
            {
                var grandParentPath = string.Join("/", parentParts[..^1]);
                if (dirMap.TryGetValue(grandParentPath, out var grandParent) && !grandParent.Children.Contains(parent))
                    grandParent.Children.Add(parent);
            }
            // parentParts.Length == 1: parent 的父目录是顶层目录，
            // EnsureAncestors 递归中已创建/加入 root，但 parent 本身代表的是 parentPath，
            // 不需要额外链接（它就是顶层目录本身）
        }

        // 将当前 path 对应的目录添加到其父目录（parentPath）的 Children
        if (dirMap.TryGetValue(path, out var current) && dirMap.TryGetValue(parentPath, out var parentDir))
        {
            if (!parentDir.Children.Contains(current))
                parentDir.Children.Add(current);
        }
    }
}
