using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SapExplorer.Services;

/// <summary>
/// Fiori 应用本地预览内容适配器
/// 动态修改 HTML 和 manifest.json 内容，使其在本地预览环境正确运行
/// </summary>
public class PreviewContentAdapter
{
    private readonly string _localProxyUrl;

    public PreviewContentAdapter(string localProxyUrl)
    {
        _localProxyUrl = localProxyUrl.TrimEnd('/');
    }

    /// <summary>
    /// 适配 HTML：将 UI5 bootstrap 的 src 改为 SAP CDN
    /// 匹配所有常见的 SAP UI5 bootstrap 路径格式：
    /// - /sap/public/bc/ui5_ui5/resources/sap-ui-cachebuster/sap-ui-core.js
    /// - resources/sap-ui-core.js
    /// - ../../resources/sap-ui-core.js
    /// - /resources/sap-ui-core.js
    /// </summary>
    public string AdaptHtml(string html)
    {
        // 匹配任何指向 sap-ui-core.js 的 src 属性（覆盖 SAP cachebuster 路径、相对路径、绝对路径）
        var adapted = Regex.Replace(
            html,
            @"src\s*=\s*([""'])[^""']*sap-ui-core\.js\1",
            @"src=""https://sapui5.hana.ondemand.com/resources/sap-ui-core.js""",
            RegexOptions.IgnoreCase);
        return adapted;
    }

    /// <summary>
    /// 生成本地预览用的 index.html（当缓存中不存在 index.html 时使用）
    /// </summary>
    /// <param name="appSourcePath">应用 source 目录的绝对路径</param>
    /// <returns>生成的 HTML 内容，如果无法确定 namespace 则返回 null</returns>
    public string? GenerateIndexHtml(string appSourcePath)
    {
        // 从 manifest.json 中读取 sap.app.id 作为 namespace
        var manifestPath = Path.Combine(appSourcePath, "manifest.json");
        if (!File.Exists(manifestPath))
            return null;

        string? ns = null;
        try
        {
            var json = File.ReadAllText(manifestPath);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("sap.app", out var sapApp) &&
                sapApp.TryGetProperty("id", out var idProp))
            {
                ns = idProp.GetString();
            }
        }
        catch
        {
            return null;
        }

        if (string.IsNullOrEmpty(ns))
            return null;

        return $@"<!DOCTYPE html>
<html>
<head>
    <meta charset=""utf-8"">
    <meta name=""viewport"" content=""width=device-width,initial-scale=1.0"">
    <title>{ns}</title>
    <script id=""sap-ui-bootstrap""
        src=""https://sapui5.hana.ondemand.com/resources/sap-ui-core.js""
        data-sap-ui-theme=""sap_fiori_3_dark""
        data-sap-ui-compatVersion=""edge""
        data-sap-ui-async=""true""
        data-sap-ui-resourceroots='{{  ""{ns}"": ""./""  }}'
        data-sap-ui-oninit=""module:sap/ui/core/ComponentSupport"">
    </script>
</head>
<body class=""sapUiBody"" id=""content"">
    <div data-sap-ui-component
        data-name=""{ns}""
        data-id=""container""
        data-settings='{{  ""id"": ""{ns}""  }}'>
    </div>
</body>
</html>";
    }

    /// <summary>
    /// 适配 manifest.json：将 /sap/... URI 改为本地代理路径
    /// </summary>
    public string AdaptManifest(string manifest)
    {
        // 将 "/sap/opu/odata/..." 替换为本地代理路径 "/proxy/sap/opu/odata/..."
        var adapted = Regex.Replace(
            manifest,
            @"""uri""\s*:\s*""(/sap/[^""]+)""",
            match =>
            {
                var originalUri = match.Groups[1].Value;
                return $@"""uri"": ""/proxy{originalUri}""";
            });
        return adapted;
    }
}
