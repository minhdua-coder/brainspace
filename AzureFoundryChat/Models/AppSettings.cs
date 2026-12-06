namespace AzureFoundryChat.Models;

/// <summary>Cấu hình kết nối Azure AI Foundry.</summary>
public class AppSettings
{
    /// <summary>Endpoint, vd: https://my-resource.openai.azure.com hoặc https://my-resource.services.ai.azure.com</summary>
    public string ApiUrl { get; set; } = "";

    /// <summary>Tên model / deployment, vd: gpt-4o</summary>
    public string Model { get; set; } = "";

    /// <summary>API key (được mã hóa bằng DPAPI khi lưu xuống đĩa).</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>api-version cho endpoint kiểu deployments.</summary>
    public string ApiVersion { get; set; } = "2024-10-21";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiUrl) &&
        !string.IsNullOrWhiteSpace(Model) &&
        !string.IsNullOrWhiteSpace(ApiKey);
}
