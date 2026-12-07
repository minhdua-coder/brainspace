using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AzureFoundryChat.Models;

public class ChatMessage : INotifyPropertyChanged
{
    private string _content = "";
    private bool _isStreaming;
    private bool _isPinned;
    private bool _isHighlighted;
    private bool _justCopied;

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

    /// <summary>Model đang sinh nội dung cho tin này.</summary>
    public bool IsStreaming
    {
        get => _isStreaming;
        set { _isStreaming = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowActions)); }
    }

    /// <summary>Hiện thanh nút (Sao chép markdown / Ghim) khi tin trả lời đã xong.</summary>
    public bool ShowActions => UseMarkdown && !IsStreaming;

    public bool IsPinned
    {
        get => _isPinned;
        set { _isPinned = value; OnPropertyChanged(); }
    }

    /// <summary>Nhấp sáng tạm thời khi người dùng chọn mục ghim để nhảy tới.</summary>
    public bool IsHighlighted
    {
        get => _isHighlighted;
        set { _isHighlighted = value; OnPropertyChanged(); }
    }

    /// <summary>Hiện "Đã sao chép" ngắn sau khi bấm nút sao chép.</summary>
    public bool JustCopied
    {
        get => _justCopied;
        set { _justCopied = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
