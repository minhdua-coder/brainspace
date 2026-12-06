using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AzureFoundryChat.Models;

public class ChatMessage : INotifyPropertyChanged
{
    private string _content = "";

    /// <summary>"user" | "assistant"</summary>
    public string Role { get; init; } = "user";

    /// <summary>Tin nhắn lỗi (hiển thị màu đỏ, không gửi lại cho model).</summary>
    public bool IsError { get; init; }

    public string Content
    {
        get => _content;
        set { _content = value; OnPropertyChanged(); }
    }

    public bool IsUser => Role == "user";

    /// <summary>Chỉ tin trả lời của model (không phải lỗi) mới render markdown.</summary>
    public bool UseMarkdown => !IsUser && !IsError;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
