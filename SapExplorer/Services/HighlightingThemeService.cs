using System.Xml;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace SapExplorer.Services;

/// <summary>
/// 代码语法高亮主题服务。
/// 统一管理 ABAP / JavaScript / HTML / CSS / JSON / XML 等高亮定义的加载，
/// 并在深浅主题切换时为所有 token 颜色应用对应调色板（VSCode Dark+ / Light+）。
/// </summary>
public static class HighlightingThemeService
{
    /// <summary>
    /// 当前是否为深色主题（默认深色，与 App.CurrentThemeName 默认值一致）
    /// </summary>
    public static bool IsDarkTheme { get; private set; } = true;

    /// <summary>
    /// 主题变更事件。所有编辑器/代码视图订阅此事件，在主题切换后重载高亮并重绘。
    /// </summary>
    public static event Action? ThemeChanged;

    /// <summary>
    /// 自定义 xshd 高亮定义缓存（按资源名）。缓存的是同一实例，主题切换时原地改色。
    /// </summary>
    private static readonly Dictionary<string, IHighlightingDefinition?> _customCache = new();

    // ========================================================================
    // 调色板：按颜色名 -> Color。覆盖所有 xshd 文件及 AvalonEdit 内置定义用到的名称。
    // 未命中的颜色名保持 xshd 原值不变。
    // ========================================================================

    private static readonly Dictionary<string, Color> DarkPalette = new()
    {
        // 注释 / 字符串 / 数字
        ["Comment"]            = Color.FromRgb(0x6A, 0x99, 0x55),
        ["String"]             = Color.FromRgb(0xCE, 0x91, 0x78),
        ["StringDelimiter"]    = Color.FromRgb(0xCE, 0x91, 0x78),
        ["StringTemplate"]     = Color.FromRgb(0xCE, 0x91, 0x78),
        ["Char"]               = Color.FromRgb(0xCE, 0x91, 0x78),
        ["Character"]          = Color.FromRgb(0xCE, 0x91, 0x78),
        ["NumberLiteral"]      = Color.FromRgb(0xB5, 0xCE, 0xA8),
        // 关键字（蓝）
        ["Keywords"]           = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["GotoKeywords"]       = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["ContextKeywords"]    = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["ExceptionKeywords"]  = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["CheckedKeyword"]     = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["UnsafeKeywords"]     = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["ReferenceTypeKeywords"] = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["ThisOrBaseReference"]   = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["NullOrValueKeywords"]   = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["ParameterModifiers"]    = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["Modifiers"]             = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["Visibility"]            = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["NamespaceKeywords"]     = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["GetSetAddRemove"]       = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["BooleanNull"]           = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["TrueFalse"]             = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["Important"]             = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["Constants"]             = Color.FromRgb(0x56, 0x9C, 0xD6),
        // 控制关键字（紫）
        ["ControlKeywords"]   = Color.FromRgb(0xC5, 0x86, 0xC0),
        ["FlowKeywords"]      = Color.FromRgb(0xC5, 0x86, 0xC0),
        ["AtRule"]            = Color.FromRgb(0xC5, 0x86, 0xC0),
        ["PseudoClass"]       = Color.FromRgb(0xC5, 0x86, 0xC0),
        ["PseudoElement"]     = Color.FromRgb(0xC5, 0x86, 0xC0),
        // 类型 / 系统变量（青）
        ["BuiltinTypes"]      = Color.FromRgb(0x4E, 0xC9, 0xB0),
        ["ObjectLiteral"]     = Color.FromRgb(0x4E, 0xC9, 0xB0),
        ["TypeKeywords"]      = Color.FromRgb(0x4E, 0xC9, 0xB0),
        ["ValueTypeKeywords"] = Color.FromRgb(0x4E, 0xC9, 0xB0),
        ["SystemVariables"]   = Color.FromRgb(0x4E, 0xC9, 0xB0),
        ["SqlKeywords"]       = Color.FromRgb(0x4E, 0xC9, 0xB0),
        // 函数调用（黄）
        ["MethodCall"]        = Color.FromRgb(0xDC, 0xDC, 0xAA),
        ["GlobalFunctions"]   = Color.FromRgb(0xDC, 0xDC, 0xAA),
        ["Function"]          = Color.FromRgb(0xDC, 0xDC, 0xAA),
        ["Operators"]         = Color.FromRgb(0xDC, 0xDC, 0xAA),
        // 属性 / 键（浅蓝）
        ["Property"]          = Color.FromRgb(0x9C, 0xDC, 0xFE),
        ["Key"]               = Color.FromRgb(0x9C, 0xDC, 0xFE),
        ["PropertyName"]      = Color.FromRgb(0x9C, 0xDC, 0xFE),
        // 标签 / 属性 / 值（HTML / XML）
        ["HtmlTag"]           = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["HtmlTagName"]       = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["XmlTag"]            = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["XmlTagName"]        = Color.FromRgb(0x56, 0x9C, 0xD6),
        ["HtmlAttributeName"] = Color.FromRgb(0x92, 0xCD, 0xCF),
        ["XmlAttribute"]      = Color.FromRgb(0x92, 0xCD, 0xCF),
        ["HtmlAttributeValue"]= Color.FromRgb(0xCE, 0x91, 0x78),
        ["XmlAttributeValue"] = Color.FromRgb(0xCE, 0x91, 0x78),
        ["ColorValue"]        = Color.FromRgb(0xCE, 0x91, 0x78),
        ["PropertyValue"]     = Color.FromRgb(0xCE, 0x91, 0x78),
        ["HtmlEntity"]        = Color.FromRgb(0xB5, 0xCE, 0xA8),
        ["XmlEntity"]         = Color.FromRgb(0xB5, 0xCE, 0xA8),
        ["Unit"]              = Color.FromRgb(0xB5, 0xCE, 0xA8),
        // 分隔符 / 标点 / 声明
        ["Punctuation"]       = Color.FromRgb(0xD4, 0xD4, 0xD4),
        ["Braces"]            = Color.FromRgb(0xD4, 0xD4, 0xD4),
        ["HtmlDelimiter"]     = Color.FromRgb(0x80, 0x80, 0x80),
        ["HtmlOperator"]      = Color.FromRgb(0x80, 0x80, 0x80),
        ["XmlDelimiter"]      = Color.FromRgb(0x80, 0x80, 0x80),
        ["XmlDeclaration"]    = Color.FromRgb(0x80, 0x80, 0x80),
        ["CData"]             = Color.FromRgb(0x80, 0x80, 0x80),
        ["DocType"]           = Color.FromRgb(0x80, 0x80, 0x80),
        // 其他
        ["Regex"]             = Color.FromRgb(0xD1, 0x69, 0x69),
        ["Decorators"]        = Color.FromRgb(0xDA, 0xB9, 0x77),
        ["Selector"]          = Color.FromRgb(0xD7, 0xBA, 0x7D),
    };

    private static readonly Dictionary<string, Color> LightPalette = new()
    {
        // 注释 / 字符串 / 数字
        ["Comment"]            = Color.FromRgb(0x00, 0x80, 0x00),
        ["String"]             = Color.FromRgb(0xA3, 0x15, 0x15),
        ["StringDelimiter"]    = Color.FromRgb(0xA3, 0x15, 0x15),
        ["StringTemplate"]     = Color.FromRgb(0xA3, 0x15, 0x15),
        ["Char"]               = Color.FromRgb(0xA3, 0x15, 0x15),
        ["Character"]          = Color.FromRgb(0xA3, 0x15, 0x15),
        ["NumberLiteral"]      = Color.FromRgb(0x09, 0x86, 0x58),
        // 关键字（蓝）
        ["Keywords"]           = Color.FromRgb(0x00, 0x00, 0xFF),
        ["GotoKeywords"]       = Color.FromRgb(0x00, 0x00, 0xFF),
        ["ContextKeywords"]    = Color.FromRgb(0x00, 0x00, 0xFF),
        ["ExceptionKeywords"]  = Color.FromRgb(0x00, 0x00, 0xFF),
        ["CheckedKeyword"]     = Color.FromRgb(0x00, 0x00, 0xFF),
        ["UnsafeKeywords"]     = Color.FromRgb(0x00, 0x00, 0xFF),
        ["ReferenceTypeKeywords"] = Color.FromRgb(0x00, 0x00, 0xFF),
        ["ThisOrBaseReference"]   = Color.FromRgb(0x00, 0x00, 0xFF),
        ["NullOrValueKeywords"]   = Color.FromRgb(0x00, 0x00, 0xFF),
        ["ParameterModifiers"]    = Color.FromRgb(0x00, 0x00, 0xFF),
        ["Modifiers"]             = Color.FromRgb(0x00, 0x00, 0xFF),
        ["Visibility"]            = Color.FromRgb(0x00, 0x00, 0xFF),
        ["NamespaceKeywords"]     = Color.FromRgb(0x00, 0x00, 0xFF),
        ["GetSetAddRemove"]       = Color.FromRgb(0x00, 0x00, 0xFF),
        ["BooleanNull"]           = Color.FromRgb(0x00, 0x00, 0xFF),
        ["TrueFalse"]             = Color.FromRgb(0x00, 0x00, 0xFF),
        ["Important"]             = Color.FromRgb(0x00, 0x00, 0xFF),
        ["Constants"]             = Color.FromRgb(0x00, 0x00, 0xFF),
        // 控制关键字（紫）
        ["ControlKeywords"]   = Color.FromRgb(0xAF, 0x00, 0xDB),
        ["FlowKeywords"]      = Color.FromRgb(0xAF, 0x00, 0xDB),
        ["AtRule"]            = Color.FromRgb(0xAF, 0x00, 0xDB),
        ["PseudoClass"]       = Color.FromRgb(0xAF, 0x00, 0xDB),
        ["PseudoElement"]     = Color.FromRgb(0xAF, 0x00, 0xDB),
        // 类型 / 系统变量（青）
        ["BuiltinTypes"]      = Color.FromRgb(0x26, 0x7F, 0x99),
        ["ObjectLiteral"]     = Color.FromRgb(0x26, 0x7F, 0x99),
        ["TypeKeywords"]      = Color.FromRgb(0x26, 0x7F, 0x99),
        ["ValueTypeKeywords"] = Color.FromRgb(0x26, 0x7F, 0x99),
        ["SystemVariables"]   = Color.FromRgb(0x26, 0x7F, 0x99),
        ["SqlKeywords"]       = Color.FromRgb(0x26, 0x7F, 0x99),
        // 函数调用（黄褐）
        ["MethodCall"]        = Color.FromRgb(0x79, 0x5E, 0x26),
        ["GlobalFunctions"]   = Color.FromRgb(0x79, 0x5E, 0x26),
        ["Function"]          = Color.FromRgb(0x79, 0x5E, 0x26),
        ["Operators"]         = Color.FromRgb(0x79, 0x5E, 0x26),
        // 属性 / 键（深蓝）
        ["Property"]          = Color.FromRgb(0x00, 0x10, 0x80),
        ["Key"]               = Color.FromRgb(0x00, 0x10, 0x80),
        ["PropertyName"]      = Color.FromRgb(0x00, 0x10, 0x80),
        // 标签 / 属性 / 值（HTML / XML）
        ["HtmlTag"]           = Color.FromRgb(0x80, 0x00, 0x00),
        ["HtmlTagName"]       = Color.FromRgb(0x80, 0x00, 0x00),
        ["XmlTag"]            = Color.FromRgb(0x80, 0x00, 0x00),
        ["XmlTagName"]        = Color.FromRgb(0x80, 0x00, 0x00),
        ["HtmlAttributeName"] = Color.FromRgb(0xFF, 0x00, 0x00),
        ["XmlAttribute"]      = Color.FromRgb(0xFF, 0x00, 0x00),
        ["HtmlAttributeValue"]= Color.FromRgb(0x00, 0x00, 0xFF),
        ["XmlAttributeValue"] = Color.FromRgb(0x00, 0x00, 0xFF),
        ["ColorValue"]        = Color.FromRgb(0xA3, 0x15, 0x15),
        ["PropertyValue"]     = Color.FromRgb(0xA3, 0x15, 0x15),
        ["HtmlEntity"]        = Color.FromRgb(0x09, 0x86, 0x58),
        ["XmlEntity"]         = Color.FromRgb(0x09, 0x86, 0x58),
        ["Unit"]              = Color.FromRgb(0x09, 0x86, 0x58),
        // 分隔符 / 标点 / 声明
        ["Punctuation"]       = Color.FromRgb(0x39, 0x3A, 0x34),
        ["Braces"]            = Color.FromRgb(0x39, 0x3A, 0x34),
        ["HtmlDelimiter"]     = Color.FromRgb(0x6A, 0x6A, 0x6A),
        ["HtmlOperator"]      = Color.FromRgb(0x6A, 0x6A, 0x6A),
        ["XmlDelimiter"]      = Color.FromRgb(0x6A, 0x6A, 0x6A),
        ["XmlDeclaration"]    = Color.FromRgb(0x6A, 0x6A, 0x6A),
        ["CData"]             = Color.FromRgb(0x6A, 0x6A, 0x6A),
        ["DocType"]           = Color.FromRgb(0x6A, 0x6A, 0x6A),
        // 其他
        ["Regex"]             = Color.FromRgb(0x81, 0x1F, 0x3F),
        ["Decorators"]        = Color.FromRgb(0xAF, 0x00, 0xDB),
        ["Selector"]          = Color.FromRgb(0x80, 0x00, 0x00),
    };

    /// <summary>
    /// 根据文件名获取高亮定义（自定义 xshd 优先，回退到 AvalonEdit 内置），
    /// 并应用当前主题调色板。返回 null 表示无高亮（纯文本）。
    /// </summary>
    public static IHighlightingDefinition? GetDefinition(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName))
            return null;

        var ext = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
        // ABAP 复合扩展名：.prog.abap / .clas.abap / .fugr.abap / .intf.abap
        var isAbap = ext == ".abap"
                     || fileName.EndsWith(".prog.abap", StringComparison.OrdinalIgnoreCase)
                     || fileName.EndsWith(".clas.abap", StringComparison.OrdinalIgnoreCase)
                     || fileName.EndsWith(".fugr.abap", StringComparison.OrdinalIgnoreCase)
                     || fileName.EndsWith(".intf.abap", StringComparison.OrdinalIgnoreCase);

        IHighlightingDefinition? def = ext switch
        {
            ".js"   => LoadCustom("JavaScript-Dark.xshd") ?? HighlightingManager.Instance.GetDefinition("JavaScript"),
            ".json" => LoadCustom("JSON-Dark.xshd") ?? HighlightingManager.Instance.GetDefinition("Json"),
            ".xml"  => LoadCustom("XML-Dark.xshd") ?? HighlightingManager.Instance.GetDefinition("XML"),
            ".html" => LoadCustom("HTML-Dark.xshd") ?? HighlightingManager.Instance.GetDefinition("HTML"),
            ".htm"  => LoadCustom("HTML-Dark.xshd") ?? HighlightingManager.Instance.GetDefinition("HTML"),
            ".css"  => LoadCustom("CSS-Dark.xshd") ?? HighlightingManager.Instance.GetDefinition("CSS"),
            ".properties" => null,
            _ when isAbap => LoadCustom("ABAP-Dark.xshd"),
            _ => HighlightingManager.Instance.GetDefinitionByExtension(ext)
        };

        if (def is not null)
            ApplyPalette(def);

        return def;
    }

    /// <summary>
    /// 切换主题：更新标志，为所有已缓存定义重新着色，并触发 ThemeChanged 事件。
    /// 由 MainViewModel.ToggleTheme 调用。
    /// </summary>
    public static void ApplyTheme(bool isDark)
    {
        if (IsDarkTheme == isDark)
        {
            // 即使状态相同，也通知订阅者刷新（首次应用场景）
            ThemeChanged?.Invoke();
            return;
        }

        IsDarkTheme = isDark;

        // 为所有已缓存的自定义定义重新着色
        foreach (var def in _customCache.Values)
        {
            if (def is not null)
                ApplyPalette(def);
        }

        ThemeChanged?.Invoke();
    }

    /// <summary>
    /// 对单个高亮定义应用当前主题调色板（按颜色名覆盖 foreground）。
    /// </summary>
    private static void ApplyPalette(IHighlightingDefinition definition)
    {
        var palette = IsDarkTheme ? DarkPalette : LightPalette;
        foreach (var color in definition.NamedHighlightingColors)
        {
            var name = color.Name;
            if (string.IsNullOrEmpty(name)) continue;
            if (palette.TryGetValue(name, out var c))
            {
                color.Foreground = new SimpleHighlightingBrush(c);
            }
        }
    }

    /// <summary>
    /// 从嵌入资源加载自定义高亮定义（带缓存）。
    /// </summary>
    private static IHighlightingDefinition? LoadCustom(string resourceName)
    {
        if (_customCache.TryGetValue(resourceName, out var cached))
            return cached;

        var assembly = System.Reflection.Assembly.GetExecutingAssembly();
        var resourcePath = $"SapExplorer.Highlighting.{resourceName}";
        using var stream = assembly.GetManifestResourceStream(resourcePath);
        if (stream == null)
        {
            _customCache[resourceName] = null;
            return null;
        }
        using var reader = new XmlTextReader(stream);
        var definition = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        _customCache[resourceName] = definition;
        return definition;
    }
}
