using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AzureFoundryChat.Models;

namespace AzureFoundryChat.Services;

/// <summary>
/// Lưu cấu hình tại %APPDATA%\AzureFoundryChat\settings.json.
/// ApiKey được mã hóa bằng Windows DPAPI (chỉ giải mã được bởi đúng user trên máy này).
/// </summary>
public static class SettingsStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AzureFoundryChat", "settings.json");

    private class StoredSettings
    {
        public string ApiUrl { get; set; } = "";
        public string Model { get; set; } = "";
        public string ApiVersion { get; set; } = "2024-10-21";
        public string ApiKeyProtected { get; set; } = "";
    }

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            var s = JsonSerializer.Deserialize<StoredSettings>(File.ReadAllText(FilePath));
            if (s == null) return new AppSettings();
            return new AppSettings
            {
                ApiUrl = s.ApiUrl,
                Model = s.Model,
                ApiVersion = string.IsNullOrWhiteSpace(s.ApiVersion) ? "2024-10-21" : s.ApiVersion,
                ApiKey = Unprotect(s.ApiKeyProtected)
            };
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var s = new StoredSettings
        {
            ApiUrl = settings.ApiUrl.Trim(),
            Model = settings.Model.Trim(),
            ApiVersion = settings.ApiVersion.Trim(),
            ApiKeyProtected = Protect(settings.ApiKey.Trim())
        };
        File.WriteAllText(FilePath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string Protect(string plain)
    {
        if (plain.Length == 0) return "";
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(bytes);
    }

    private static string Unprotect(string protectedText)
    {
        if (string.IsNullOrEmpty(protectedText)) return "";
        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedText), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return "";
        }
    }
}
