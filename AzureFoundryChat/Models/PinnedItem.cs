using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace AzureFoundryChat.Models;

/// <summary>Một tin trả lời được ghim, có tên đổi được.</summary>
public class PinnedItem : INotifyPropertyChanged
{
    private string _title;
    private bool _isEditing;

    public PinnedItem(ChatMessage message)
    {
        Message = message;
        _title = SuggestTitle(message.Content);
    }

    public ChatMessage Message { get; }

    public string Title
    {
        get => _title;
        set { _title = value; OnPropertyChanged(); }
    }

    public bool IsEditing
    {
        get => _isEditing;
        set { _isEditing = value; OnPropertyChanged(); }
    }

    /// <summary>Tên trước khi bắt đầu sửa (để hoàn tác khi nhấn Esc hoặc để trống).</summary>
    public string EditBackup { get; set; } = "";

    /// <summary>Tên gợi ý: dòng đầu tiên có chữ, bỏ ký tự markdown, tối đa 40 ký tự.</summary>
    public static string SuggestTitle(string markdown)
    {
        bool inFence = false;
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("```")) { inFence = !inFence; continue; }
            if (inFence) continue;   // bỏ qua nội dung trong block code
            line = Regex.Replace(line, @"^(#{1,6}\s+|>\s*|[-*+]\s+|\d+[.)]\s+)", "");
            line = Regex.Replace(line, @"[*_`~]", "");
            line = line.Trim();
            if (line.Length == 0) continue;
            return line.Length > 40 ? line[..40].TrimEnd() + "…" : line;
        }
        return "Phản hồi";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
