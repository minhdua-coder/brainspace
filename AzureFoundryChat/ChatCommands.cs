using System.Windows.Input;

namespace AzureFoundryChat;

/// <summary>Các lệnh dùng trong DataTemplate (nút trong bong bóng chat / danh sách ghim).</summary>
public static class ChatCommands
{
    public static readonly RoutedUICommand CopyMarkdown = new("Sao chép markdown", nameof(CopyMarkdown), typeof(ChatCommands));
    public static readonly RoutedUICommand TogglePin = new("Ghim / bỏ ghim", nameof(TogglePin), typeof(ChatCommands));
    public static readonly RoutedUICommand RenamePin = new("Đổi tên mục ghim", nameof(RenamePin), typeof(ChatCommands));
    public static readonly RoutedUICommand RemoveAttachment = new("Bỏ tệp đính kèm", nameof(RemoveAttachment), typeof(ChatCommands));
    public static readonly RoutedUICommand RemovePin = new("Bỏ ghim", nameof(RemovePin), typeof(ChatCommands));
}
