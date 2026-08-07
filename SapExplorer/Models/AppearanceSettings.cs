using System.Text.Json.Serialization;

namespace SapExplorer.Models;

/// <summary>
/// 外观设置数据模型 - 持久化用户自定义的背景、透明度、文字颜色等外观偏好
/// 保存路径：<exe-dir>\data\appearance_settings.json
/// </summary>
public class AppearanceSettings
{
    /// <summary>背景图片完整路径（null 表示未设置）</summary>
    [JsonPropertyName("backgroundImagePath")]
    public string? BackgroundImagePath { get; set; }

    /// <summary>背景纯色底色（十六进制，如 #0D1117）</summary>
    [JsonPropertyName("backgroundColor")]
    public string BackgroundColor { get; set; } = "#0D1117";

    /// <summary>背景层不透明度（0-1，1 = 完全不透明）</summary>
    [JsonPropertyName("backgroundOpacity")]
    public double BackgroundOpacity { get; set; } = 1.0;

    /// <summary>面板与按钮不透明度（0-1）</summary>
    [JsonPropertyName("panelOpacity")]
    public double PanelOpacity { get; set; } = 0.88;

    /// <summary>代码块（编辑器）背景不透明度（0-1）</summary>
    [JsonPropertyName("codeBlockOpacity")]
    public double CodeBlockOpacity { get; set; } = 1.0;

    /// <summary>自动反色显示：根据背景亮度自动反色文字颜色</summary>
    [JsonPropertyName("autoInvertTextColor")]
    public bool AutoInvertTextColor { get; set; } = false;

    /// <summary>面板背景模糊：启用后背景图片应用模糊效果（Acrylic 风格）</summary>
    [JsonPropertyName("panelBackgroundBlur")]
    public bool PanelBackgroundBlur { get; set; } = false;

    /// <summary>按钮文字颜色（十六进制）</summary>
    [JsonPropertyName("buttonTextColor")]
    public string ButtonTextColor { get; set; } = "#FFFFFF";

    /// <summary>编辑器字体颜色（十六进制）</summary>
    [JsonPropertyName("editorFontColor")]
    public string EditorFontColor { get; set; } = "#D4D4D4";

    /// <summary>创建当前主题对应的默认设置实例</summary>
    public static AppearanceSettings CreateDefaults(string themeName) => new()
    {
        BackgroundColor = themeName switch
        {
            "Light" => "#FFFFFF",
            "GreenLight" => "#F0F7F0",
            _ => "#0D1117"
        }
    };
}
