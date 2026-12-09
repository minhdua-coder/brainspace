using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AzureFoundryChat.Models;

namespace AzureFoundryChat.Services;

/// <summary>
/// Client gọi API chat completions của Azure AI Foundry / Azure OpenAI (có streaming).
/// Cách dựng URL từ "API URL" người dùng nhập:
///  1. Đã chứa "/chat/completions"        -> dùng nguyên URL.
///  2. Kết thúc bằng "/openai/v1"         -> thêm "/chat/completions" (OpenAI v1 API).
///  3. Host *.openai.azure.com            -> {url}/openai/deployments/{model}/chat/completions?api-version=...
///  4. Còn lại (vd *.services.ai.azure.com) -> {url}/models/chat/completions?api-version=...
/// Header xác thực: "api-key". Model luôn được gửi trong body (endpoint kiểu deployments sẽ bỏ qua).
/// </summary>
public class AzureFoundryClient
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly AppSettings _settings;

    public AzureFoundryClient(AppSettings settings) => _settings = settings;

    public static string BuildRequestUrl(AppSettings s)
    {
        var url = s.ApiUrl.Trim().TrimEnd('/');
        var model = Uri.EscapeDataString(s.Model.Trim());
        var version = Uri.EscapeDataString(string.IsNullOrWhiteSpace(s.ApiVersion) ? "2024-10-21" : s.ApiVersion.Trim());

        if (url.Contains("/chat/completions", StringComparison.OrdinalIgnoreCase))
            return url;

        if (url.EndsWith("/openai/v1", StringComparison.OrdinalIgnoreCase))
            return url + "/chat/completions";

        if (url.Contains(".openai.azure.com", StringComparison.OrdinalIgnoreCase))
        {
            // Bỏ phần path nếu người dùng dán thừa (vd .../openai)
            var root = new Uri(url).GetLeftPart(UriPartial.Authority);
            return $"{root}/openai/deployments/{model}/chat/completions?api-version={version}";
        }

        // Endpoint "model inference" của Foundry: mặc định dùng 2024-05-01-preview (trừ khi người dùng đổi api-version).
        var inferenceVersion = string.IsNullOrWhiteSpace(s.ApiVersion) || s.ApiVersion.Trim() == "2024-10-21"
            ? "2024-05-01-preview"
            : version;
        return $"{url}/models/chat/completions?api-version={inferenceVersion}";
    }

    /// <summary>Gửi một tin nhắn nhỏ để kiểm tra URL / model / key. Trả về (ok, thông báo).</summary>
    public async Task<(bool Ok, string Message)> TestConnectionAsync(CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(30));

            var body = new JsonObject
            {
                ["model"] = _settings.Model.Trim(),
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = "ping" })
                // Không gửi max_tokens: các model reasoning (gpt-5.x, o-series) chỉ nhận max_completion_tokens.
            };

            using var request = CreateRequest(body);
            using var response = await Http.SendAsync(request, cts.Token);
            if (!response.IsSuccessStatusCode)
                return (false, await FormatErrorAsync(response, cts.Token));

            return (true, "Kết nối thành công!");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, "Hết thời gian chờ (30s). Kiểm tra lại API URL.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Gửi hội thoại và trả về từng đoạn text khi model sinh ra (streaming).</summary>
    public async IAsyncEnumerable<string> StreamChatAsync(
        IEnumerable<ChatMessage> history,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["model"] = _settings.Model.Trim(),
            ["messages"] = BuildMessages(history),
            ["stream"] = true
        };

        using var request = CreateRequest(body);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(await FormatErrorAsync(response, ct));

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line.Substring(5).Trim();
            if (data.Length == 0) continue;
            if (data == "[DONE]") yield break;

            string? piece = null;
            try
            {
                var choices = JsonNode.Parse(data)?["choices"]?.AsArray();
                if (choices is { Count: > 0 })
                    piece = choices[0]?["delta"]?["content"]?.GetValue<string>();
            }
            catch (JsonException)
            {
                // bỏ qua dòng không hợp lệ
            }

            if (!string.IsNullOrEmpty(piece))
                yield return piece;
        }
    }

    /// <summary>
    /// Dựng mảng "messages". Tin có đính kèm dùng content dạng mảng:
    /// một phần text (chữ người dùng + nội dung các tệp văn bản) và mỗi ảnh là một phần image_url (data URL base64).
    /// </summary>
    public static JsonArray BuildMessages(IEnumerable<ChatMessage> history)
    {
        var messages = new JsonArray();
        foreach (var m in history.Where(m => !m.IsError))
        {
            if (!m.IsUser || m.Attachments.Count == 0)
            {
                messages.Add(new JsonObject { ["role"] = m.Role, ["content"] = m.Content });
                continue;
            }

            var text = new StringBuilder(m.Content);
            foreach (var file in m.Attachments.Where(a => a.Kind == AttachmentKind.Text))
            {
                if (text.Length > 0) text.Append("\n\n");
                text.Append(FormatTextAttachment(file));
            }

            var parts = new JsonArray();
            if (text.Length > 0)
                parts.Add(new JsonObject { ["type"] = "text", ["text"] = text.ToString() });

            foreach (var image in m.Attachments.Where(a => a.Kind == AttachmentKind.Image))
            {
                parts.Add(new JsonObject
                {
                    ["type"] = "image_url",
                    ["image_url"] = new JsonObject
                    {
                        ["url"] = $"data:{image.MimeType};base64,{Convert.ToBase64String(image.Data)}"
                    }
                });
            }

            messages.Add(new JsonObject { ["role"] = m.Role, ["content"] = parts });
        }
        return messages;
    }

    /// <summary>Nhúng tệp văn bản vào một code fence (fence dài hơn mọi chuỗi ``` trong nội dung để không bị vỡ).</summary>
    public static string FormatTextAttachment(Attachment file)
    {
        int longest = 0, run = 0;
        foreach (char c in file.Text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        var fence = new string('`', Math.Max(3, longest + 1));
        var lang = Path.GetExtension(file.Name).TrimStart('.');
        return $"Tệp đính kèm: {file.Name}\n{fence}{lang}\n{file.Text}\n{fence}";
    }

    private HttpRequestMessage CreateRequest(JsonObject body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, BuildRequestUrl(_settings))
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("api-key", _settings.ApiKey.Trim());
        return request;
    }

    private static async Task<string> FormatErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        string detail = text;
        try
        {
            var msg = JsonNode.Parse(text)?["error"]?["message"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(msg)) detail = msg;
        }
        catch { /* giữ nguyên text thô */ }

        if (detail.Length > 600) detail = detail[..600] + "…";
        return $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {detail}";
    }
}
