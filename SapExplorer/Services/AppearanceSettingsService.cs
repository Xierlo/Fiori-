using System.IO;
using System.Text.Json;
using System.Windows.Media;
using SapExplorer.Models;

namespace SapExplorer.Services;

/// <summary>
/// 外观设置持久化服务 - 加载/保存外观偏好，并提供颜色解析、亮度计算等辅助方法
/// 设置文件路径：<exe-dir>\data\appearance_settings.json
/// </summary>
public class AppearanceSettingsService
{
    private static readonly string SettingsDirectory = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "data");

    private static readonly string SettingsFilePath = Path.Combine(
        SettingsDirectory, "appearance_settings.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    /// <summary>当前内存中的外观设置</summary>
    public AppearanceSettings Current { get; private set; } = new();

    public AppearanceSettingsService()
    {
        Directory.CreateDirectory(SettingsDirectory);
    }

    /// <summary>
    /// 从磁盘加载外观设置；文件不存在时返回基于当前主题的默认值
    /// </summary>
    public AppearanceSettings Load(string currentThemeName = "Dark")
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                Current = AppearanceSettings.CreateDefaults(currentThemeName);
                return Current;
            }

            var json = File.ReadAllText(SettingsFilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                Current = AppearanceSettings.CreateDefaults(currentThemeName);
                return Current;
            }

            Current = JsonSerializer.Deserialize<AppearanceSettings>(json, JsonOpts)
                       ?? AppearanceSettings.CreateDefaults(currentThemeName);
            return Current;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppearanceSettingsService] 加载失败: {ex.Message}");
            Current = AppearanceSettings.CreateDefaults(currentThemeName);
            return Current;
        }
    }

    /// <summary>
    /// 保存外观设置到磁盘
    /// </summary>
    public void Save(AppearanceSettings settings)
    {
        Current = settings;
        try
        {
            var json = JsonSerializer.Serialize(settings, JsonOpts);
            File.WriteAllText(SettingsFilePath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppearanceSettingsService] 保存失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 获取当前主题对应的默认设置（用于"恢复默认"按钮）
    /// </summary>
    public AppearanceSettings GetDefaults(string themeName) =>
        AppearanceSettings.CreateDefaults(themeName);

    /// <summary>
    /// 解析背景图片实际路径：优先使用原路径（绝对或相对均可）；
    /// 若不存在则回退到应用目录下 Assets\Backgrounds 中的同名文件（随应用打包的默认背景图）
    /// </summary>
    public static string? ResolveBackgroundImagePath(string? imagePath)
    {
        if (string.IsNullOrEmpty(imagePath))
            return null;

        if (File.Exists(imagePath))
            return Path.GetFullPath(imagePath);

        // 绝对路径失效时，回退到随应用打包的背景图目录
        var packagedPath = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "Assets", "Backgrounds", Path.GetFileName(imagePath));
        return File.Exists(packagedPath) ? Path.GetFullPath(packagedPath) : null;
    }

    // ========================================================================
    // 静态辅助方法
    // ========================================================================

    /// <summary>
    /// 将十六进制颜色字符串解析为 Color 结构
    /// 支持 #RGB、#RRGGBB、#AARRGGBB 格式
    /// </summary>
    public static Color ParseColor(string hex)
    {
        var cleaned = hex.TrimStart('#');
        return cleaned.Length switch
        {
            6 => Color.FromRgb(
                Convert.ToByte(cleaned[..2], 16),
                Convert.ToByte(cleaned[2..4], 16),
                Convert.ToByte(cleaned[4..6], 16)),
            8 => Color.FromArgb(
                Convert.ToByte(cleaned[..2], 16),
                Convert.ToByte(cleaned[2..4], 16),
                Convert.ToByte(cleaned[4..6], 16),
                Convert.ToByte(cleaned[6..8], 16)),
            3 => Color.FromRgb(
                Convert.ToByte(new string(cleaned[0], 2), 16),
                Convert.ToByte(new string(cleaned[1], 2), 16),
                Convert.ToByte(new string(cleaned[2], 2), 16)),
            _ => Color.FromRgb(13, 17, 23)
        };
    }

    /// <summary>
    /// 将 Color 转换为 #RRGGBB 十六进制字符串
    /// </summary>
    public static string ColorToHex(Color color) =>
        $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>
    /// 计算颜色的感知亮度（luminance）
    /// 公式：luminance = 0.299*R + 0.587*G + 0.114*B
    /// 返回值 0-255，>128 为亮色背景
    /// </summary>
    public static double ComputeLuminance(Color color) =>
        0.299 * color.R + 0.587 * color.G + 0.114 * color.B;

    /// <summary>
    /// 根据背景亮度自动选择对比文字颜色
    /// 亮色背景 → 深色文字 (#1F2328)
    /// 暗色背景 → 浅色文字 (#FFFFFF)
    /// </summary>
    public static string GetContrastTextColor(string backgroundColorHex)
    {
        var color = ParseColor(backgroundColorHex);
        var luminance = ComputeLuminance(color);
        return luminance > 128 ? "#1F2328" : "#FFFFFF";
    }

    /// <summary>
    /// 估算背景图片的平均亮度
    /// 通过降采样图片像素计算，用于自动反色判断
    /// </summary>
    public static double ComputeImageLuminance(string imagePath)
    {
        try
        {
            if (!File.Exists(imagePath))
                return -1;

            var bitmap = new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(imagePath);
            bitmap.DecodePixelWidth = 32;  // 降采样到 32px 宽以加速计算
            bitmap.EndInit();

            // 复制像素数据
            var stride = bitmap.PixelWidth * 4;
            var pixels = new byte[stride * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, stride, 0);

            double totalLuminance = 0;
            var pixelCount = bitmap.PixelWidth * bitmap.PixelHeight;
            for (var i = 0; i < pixels.Length; i += 4)
            {
                totalLuminance += 0.299 * pixels[i + 2]  // R
                                + 0.587 * pixels[i + 1]  // G
                                + 0.114 * pixels[i];      // B
            }

            return totalLuminance / pixelCount;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppearanceSettingsService] 图片亮度计算失败: {ex.Message}");
            return -1;
        }
    }

    /// <summary>
    /// 根据自动反色逻辑计算文字颜色
    /// 优先使用背景图片亮度，无图片时使用背景底色亮度
    /// </summary>
    public static (string buttonColor, string editorColor) ComputeAutoInvertColors(
        string? backgroundImagePath, string backgroundColorHex)
    {
        double luminance;

        if (!string.IsNullOrEmpty(backgroundImagePath) && File.Exists(backgroundImagePath))
        {
            luminance = ComputeImageLuminance(backgroundImagePath);
            if (luminance < 0)
                luminance = ComputeLuminance(ParseColor(backgroundColorHex));
        }
        else
        {
            luminance = ComputeLuminance(ParseColor(backgroundColorHex));
        }

        if (luminance > 128)
        {
            // 亮色背景 → 深色文字
            return ("#1F2328", "#2E3B2E");
        }
        else
        {
            // 暗色背景 → 浅色文字
            return ("#FFFFFF", "#D4D4D4");
        }
    }
}
