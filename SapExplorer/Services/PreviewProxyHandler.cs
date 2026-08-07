using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

namespace SapExplorer.Services;

/// <summary>
/// 预览服务代理处理器 - 转发请求到 SAP 后端
/// </summary>
public class PreviewProxyHandler : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly string _sapBaseUrl;

    public PreviewProxyHandler(string sapBaseUrl, string username, string password)
    {
        _sapBaseUrl = sapBaseUrl.TrimEnd('/');

        var handler = new HttpClientHandler
        {
            UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
        };

        _httpClient = new HttpClient(handler);
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
    }

    /// <summary>
    /// 代理请求到 SAP 后端
    /// </summary>
    public async Task<(int statusCode, string contentType, byte[] content)> ProxyRequestAsync(
        string path, string? queryString = null, CancellationToken ct = default)
    {
        var url = $"{_sapBaseUrl}{path}";
        if (!string.IsNullOrEmpty(queryString))
            url += $"?{queryString}";

        try
        {
            using var response = await _httpClient.GetAsync(url, ct);
            var content = await response.Content.ReadAsByteArrayAsync(ct);
            var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
            return ((int)response.StatusCode, contentType, content);
        }
        catch (Exception ex)
        {
            var errorBytes = Encoding.UTF8.GetBytes($"Proxy error: {ex.Message}");
            return (502, "text/plain; charset=utf-8", errorBytes);
        }
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        GC.SuppressFinalize(this);
    }
}
