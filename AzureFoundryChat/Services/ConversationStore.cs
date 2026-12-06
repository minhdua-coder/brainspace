using System.IO;
using System.Text.Json;
using AzureFoundryChat.Models;

namespace AzureFoundryChat.Services;

/// <summary>
/// Lưu lịch sử hội thoại tại %APPDATA%\AzureFoundryChat\conversations\{id}.json (mỗi hội thoại một file).
/// Ghi file theo kiểu "ghi ra .tmp rồi đổi tên" để không bị hỏng file nếu app tắt giữa chừng.
/// </summary>
public static class ConversationStore
{
    public static readonly string FolderPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AzureFoundryChat", "conversations");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private class StoredMessage
    {
        public string Role { get; set; } = "user";
        public string Content { get; set; } = "";
        public bool IsError { get; set; }
    }

    private class StoredConversation
    {
        public int Version { get; set; } = 1;
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public List<StoredMessage> Messages { get; set; } = new();
    }

    /// <summary>Đọc tất cả hội thoại, mới nhất lên đầu. File hỏng sẽ bị bỏ qua.</summary>
    public static List<Conversation> LoadAll()
    {
        var result = new List<Conversation>();
        if (!Directory.Exists(FolderPath)) return result;

        foreach (var file in Directory.EnumerateFiles(FolderPath, "*.json"))
        {
            try
            {
                var s = JsonSerializer.Deserialize<StoredConversation>(File.ReadAllText(file));
                if (s == null || string.IsNullOrWhiteSpace(s.Id)) continue;

                var c = new Conversation
                {
                    Id = s.Id,
                    CreatedAt = s.CreatedAt,
                    Title = string.IsNullOrWhiteSpace(s.Title) ? Conversation.NewTitle : s.Title
                };
                foreach (var m in s.Messages)
                    c.Messages.Add(new ChatMessage { Role = m.Role, IsError = m.IsError, Content = m.Content });
                c.UpdatedAt = s.UpdatedAt;
                result.Add(c);
            }
            catch
            {
                // bỏ qua file không đọc được
            }
        }

        return result.OrderByDescending(c => c.UpdatedAt).ToList();
    }

    /// <summary>Lưu một hội thoại. Hội thoại chưa có tin nhắn nào thì không ghi xuống đĩa.</summary>
    public static void Save(Conversation c)
    {
        if (c.Messages.Count == 0) return;

        var s = new StoredConversation
        {
            Id = c.Id,
            Title = c.Title,
            CreatedAt = c.CreatedAt,
            UpdatedAt = c.UpdatedAt,
            Messages = c.Messages
                .Select(m => new StoredMessage { Role = m.Role, Content = m.Content, IsError = m.IsError })
                .ToList()
        };

        Directory.CreateDirectory(FolderPath);
        var path = GetPath(c.Id);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    public static void Delete(Conversation c)
    {
        var path = GetPath(c.Id);
        if (File.Exists(path)) File.Delete(path);
    }

    private static string GetPath(string id) => Path.Combine(FolderPath, id + ".json");
}
