using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SapExplorer.Services;

/// <summary>
/// 单个 SAP 系统的凭据记录
/// </summary>
public class StoredCredential
{
    [JsonPropertyName("systemId")]
    public string SystemId { get; set; } = string.Empty;

    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [JsonPropertyName("client")]
    public string Client { get; set; } = string.Empty;

    [JsonPropertyName("encryptedPassword")]
    public string? EncryptedPassword { get; set; }

    [JsonPropertyName("rememberPassword")]
    public bool RememberPassword { get; set; }
}

/// <summary>
/// credentials.json 根配置
/// </summary>
internal class CredentialFile
{
    [JsonPropertyName("credentials")]
    public List<StoredCredential> Credentials { get; set; } = [];
}

/// <summary>
/// 使用 Windows DPAPI 加密存储 SAP 登录凭据
/// 密码以 CurrentUser 范围加密，仅当前 Windows 用户可解密
/// </summary>
public class CredentialStore
{
    private static readonly string FilePath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "credentials.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// 保存凭据到 credentials.json（密码经 DPAPI 加密）
    /// </summary>
    public void SaveCredential(string systemId, string username, string client,
        string password, bool rememberPassword)
    {
        try
        {
            var file = LoadFile();

            // 移除同系统的旧记录
            file.Credentials.RemoveAll(c =>
                c.SystemId.Equals(systemId, StringComparison.OrdinalIgnoreCase));

            var cred = new StoredCredential
            {
                SystemId = systemId,
                Username = username,
                Client = client,
                RememberPassword = rememberPassword
            };

            if (rememberPassword && !string.IsNullOrEmpty(password))
            {
                // DPAPI 加密：仅当前 Windows 用户可解密
                var plainBytes = Encoding.UTF8.GetBytes(password);
                var cipherBytes = ProtectedData.Protect(
                    plainBytes, null, DataProtectionScope.CurrentUser);
                cred.EncryptedPassword = Convert.ToBase64String(cipherBytes);
            }
            else
            {
                cred.EncryptedPassword = null;
            }

            file.Credentials.Add(cred);
            WriteFile(file);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CredentialStore] 保存凭据失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 读取指定系统的已存储凭据
    /// </summary>
    public (string Username, string Password, bool RememberPassword)? GetCredential(string systemId)
    {
        try
        {
            var file = LoadFile();
            var cred = file.Credentials.FirstOrDefault(c =>
                c.SystemId.Equals(systemId, StringComparison.OrdinalIgnoreCase));

            if (cred is null)
                return null;

            string password = string.Empty;
            if (cred.RememberPassword && !string.IsNullOrEmpty(cred.EncryptedPassword))
            {
                var cipherBytes = Convert.FromBase64String(cred.EncryptedPassword);
                var plainBytes = ProtectedData.Unprotect(
                    cipherBytes, null, DataProtectionScope.CurrentUser);
                password = Encoding.UTF8.GetString(plainBytes);
            }

            return (cred.Username, password, cred.RememberPassword);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CredentialStore] 读取凭据失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 清除指定系统的凭据
    /// </summary>
    public void ClearCredential(string systemId)
    {
        try
        {
            var file = LoadFile();
            file.Credentials.RemoveAll(c =>
                c.SystemId.Equals(systemId, StringComparison.OrdinalIgnoreCase));
            WriteFile(file);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CredentialStore] 清除凭据失败: {ex.Message}");
        }
    }

    private static CredentialFile LoadFile()
    {
        if (!File.Exists(FilePath))
            return new CredentialFile();

        var json = File.ReadAllText(FilePath);
        if (string.IsNullOrWhiteSpace(json))
            return new CredentialFile();

        return JsonSerializer.Deserialize<CredentialFile>(json, JsonOpts) ?? new CredentialFile();
    }

    private static void WriteFile(CredentialFile file)
    {
        var json = JsonSerializer.Serialize(file, JsonOpts);
        File.WriteAllText(FilePath, json);
    }
}
