using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AzureFoundryChat.Models;

/// <summary>Một cuộc hội thoại (danh sách tin nhắn + tiêu đề), được lưu thành một file JSON riêng.</summary>
public class Conversation : INotifyPropertyChanged
{
    private string _title = NewTitle;
    private DateTime _updatedAt = DateTime.Now;

    public const string NewTitle = "Cuộc trò chuyện mới";

    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    public DateTime CreatedAt { get; init; } = DateTime.Now;

    public DateTime UpdatedAt
    {
        get => _updatedAt;
        set { _updatedAt = value; OnPropertyChanged(); OnPropertyChanged(nameof(UpdatedAtText)); }
    }

    public string Title
    {
        get => _title;
        set { _title = value; OnPropertyChanged(); }
    }

    public ObservableCollection<ChatMessage> Messages { get; } = new();

    /// <summary>Hiển thị trong danh sách bên trái: giờ nếu là hôm nay, ngược lại là ngày.</summary>
    public string UpdatedAtText => UpdatedAt.Date == DateTime.Today
        ? UpdatedAt.ToString("HH:mm")
        : UpdatedAt.ToString("dd/MM/yyyy");

    /// <summary>Đặt tiêu đề từ tin nhắn đầu tiên của người dùng (một dòng, tối đa 40 ký tự).</summary>
    public void EnsureTitle()
    {
        if (_title != NewTitle) return;
        var first = Messages.FirstOrDefault(m => m.IsUser)?.Content;
        if (string.IsNullOrWhiteSpace(first)) return;
        var line = string.Join(' ', first.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Title = line.Length <= 40 ? line : line[..40].TrimEnd() + "…";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
