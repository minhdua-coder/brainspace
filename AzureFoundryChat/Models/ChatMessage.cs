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
        set { _content = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowPlainText)); }
    }

    /// <summary>Tệp / ảnh đính kèm (chỉ có ở tin của người dùng).</summary>
    public IReadOnlyList<Attachment> Attachments { get; init; } = Array.Empty<Attachment>();

    public bool IsUser => Role == "user";

    /// <summary>Chỉ tin trả lời của model (không phải lỗi) mới render markdown.</summary>
    public bool UseMarkdown => !IsUser && !IsError;

    /// <summary>Hiện ô chữ thường (tin người dùng / lỗi) — ẩn khi chỉ có đính kèm, không có chữ.</summary>
    public bool ShowPlainText => !UseMarkdown && Content.Length > 0;

    /// <summary>Model đang sinh nội dung cho tin này.</summary>
    public bool IsStreaming
    {
        get => _isStreaming;
        set { _isStreaming = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsIdle)); }
    }

    /// <summary>Không còn đang sinh nội dung -> cho phép bấm Sao chép / Ghim.</summary>
    public bool IsIdle => !IsStreaming;

    /// <summary>Có thanh nút (Sao chép markdown / Ghim) dưới tin trả lời của model. Luôn hiện để bố cục không nhảy khi trả lời xong.</summary>
    public bool ShowActions => UseMarkdown;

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
