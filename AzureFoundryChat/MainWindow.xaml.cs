using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AzureFoundryChat.Models;
using AzureFoundryChat.Services;

namespace AzureFoundryChat;

public partial class MainWindow : Window
{
    private const double PinPanelWidth = 250;

    private readonly ObservableCollection<ChatMessage> _messages = new();
    private readonly ObservableCollection<PinnedItem> _pins = new();
    private readonly ObservableCollection<Attachment> _pending = new();
    private AppSettings _settings;
    private CancellationTokenSource? _cts;

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsStore.Load();
        MessagesList.ItemsSource = _messages;
        PinList.ItemsSource = _pins;
        PendingList.ItemsSource = _pending;
        _pending.CollectionChanged += (_, _) =>
            PendingList.Visibility = _pending.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DataObject.AddPastingHandler(InputBox, InputBox_Pasting);
        _messages.CollectionChanged += (_, _) => ScrollToEnd();
        _pins.CollectionChanged += (_, _) => UpdatePinUi();
        UpdateStatus();
        UpdatePinUi();

        PromptEditor.Settings = _settings;
        PromptEditor.OpenSettingsRequested += OpenSettings;

        CommandBindings.Add(new CommandBinding(ChatCommands.CopyMarkdown, (_, e) => CopyMarkdown(e.Parameter as ChatMessage)));
        CommandBindings.Add(new CommandBinding(ChatCommands.TogglePin, (_, e) => TogglePin(e.Parameter as ChatMessage)));
        CommandBindings.Add(new CommandBinding(ChatCommands.RenamePin, (_, e) => StartRename(e.Parameter as PinnedItem)));
        CommandBindings.Add(new CommandBinding(ChatCommands.RemoveAttachment, (_, e) =>
        {
            if (e.Parameter is Attachment a) _pending.Remove(a);
        }));
        CommandBindings.Add(new CommandBinding(ChatCommands.RemovePin, (_, e) => RemovePin(e.Parameter as PinnedItem)));

        // Lần đầu chạy chưa có cấu hình -> mở cài đặt
        Loaded += (_, _) =>
        {
            if (!_settings.IsConfigured) OpenSettings();
            InputBox.Focus();
        };
    }

    private bool IsBusy => _cts != null;

    private void UpdateStatus()
    {
        StatusText.Text = _settings.IsConfigured
            ? $"Model: {_settings.Model}  •  {_settings.ApiUrl}"
            : "Chưa cấu hình kết nối — bấm “Cài đặt”.";
    }

    private void ScrollToEnd() =>
        Dispatcher.BeginInvoke(new Action(() => ChatScroll.ScrollToEnd()), DispatcherPriority.Background);

    private void OpenSettings()
    {
        var dlg = new SettingsWindow(_settings) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            _settings = dlg.Result;
            SettingsStore.Save(_settings);
            PromptEditor.Settings = _settings;
            UpdateStatus();
        }
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        _pins.Clear();      // mục ghim trỏ tới tin trong chat nên xóa cùng
        _messages.Clear();
    }

    // ------------------------------------------------------------ sao chép / ghim

    private async void CopyMarkdown(ChatMessage? message)
    {
        if (message == null) return;
        if (!ClipboardHelper.TrySetText(message.Content))
        {
            MessageBox.Show(this, "Không truy cập được clipboard, hãy thử lại.", "Sao chép", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        message.JustCopied = true;
        await Task.Delay(1500);
        message.JustCopied = false;
    }

    private void TogglePin(ChatMessage? message)
    {
        if (message == null) return;
        var existing = _pins.FirstOrDefault(p => p.Message == message);
        if (existing != null)
        {
            RemovePin(existing);
            return;
        }

        _pins.Add(new PinnedItem(message));
        message.IsPinned = true;
        SetPinPanelVisible(true);
        PinList.ScrollIntoView(_pins[^1]);
    }

    private void RemovePin(PinnedItem? item)
    {
        if (item == null) return;
        item.Message.IsPinned = false;
        _pins.Remove(item);
    }

    private void UpdatePinUi()
    {
        PinToggleButton.Content = $"📌 Ghim ({_pins.Count})";
        PinEmptyText.Visibility = _pins.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PinList.Visibility = _pins.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool _pinPanelVisible = true;

    private void SetPinPanelVisible(bool visible)
    {
        _pinPanelVisible = visible;
        PinPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        PinSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        PinColumn.MinWidth = visible ? 160 : 0;
        PinColumn.Width = visible ? new GridLength(PinPanelWidth) : new GridLength(0);
    }

    private void PinToggleButton_Click(object sender, RoutedEventArgs e) => SetPinPanelVisible(!_pinPanelVisible);

    // ------------------------------------------------------------ danh sách ghim

    /// <summary>Bấm vào mục ghim -> cuộn tới tin nhắn tương ứng.</summary>
    private void PinList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject src) return;
        if (FindAncestor<ButtonBase>(src) != null || FindAncestor<TextBox>(src) != null) return;

        if (ItemsControl.ContainerFromElement(PinList, src) is ListBoxItem { DataContext: PinnedItem item } && !item.IsEditing)
            ScrollToMessage(item.Message);
    }

    /// <summary>Nhấp đúp -> đổi tên.</summary>
    private void PinList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject src) return;
        if (FindAncestor<ButtonBase>(src) != null || FindAncestor<TextBox>(src) != null) return;

        if (ItemsControl.ContainerFromElement(PinList, src) is ListBoxItem { DataContext: PinnedItem item })
            StartRename(item);
    }

    private void StartRename(PinnedItem? item)
    {
        if (item == null || item.IsEditing) return;
        item.EditBackup = item.Title;
        item.IsEditing = true;

        // Chờ TextBox hiện ra rồi mới focus
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (PinList.ItemContainerGenerator.ContainerFromItem(item) is DependencyObject container &&
                FindDescendant<TextBox>(container) is { } tb)
            {
                tb.Focus();
                tb.SelectAll();
            }
        }), DispatcherPriority.Input);
    }

    private static void EndRename(PinnedItem item, bool commit)
    {
        if (!item.IsEditing) return;
        if (!commit || string.IsNullOrWhiteSpace(item.Title))
            item.Title = item.EditBackup;
        else
            item.Title = item.Title.Trim();
        item.IsEditing = false;
    }

    private void PinList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox { DataContext: PinnedItem item })
        {
            if (e.Key == Key.Enter) { EndRename(item, commit: true); e.Handled = true; }
            else if (e.Key == Key.Escape) { EndRename(item, commit: false); e.Handled = true; }
        }
        else if (e.Key == Key.F2 && PinList.SelectedItem is PinnedItem selected)
        {
            StartRename(selected);
            e.Handled = true;
        }
    }

    private void PinList_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Rời khỏi ô sửa tên -> lưu tên
        if (e.OriginalSource is TextBox { DataContext: PinnedItem item })
            EndRename(item, commit: true);
    }

    /// <summary>Cuộn khung chat tới tin nhắn và nhấp sáng nó một chút.</summary>
    private async void ScrollToMessage(ChatMessage message)
    {
        if (MessagesList.ItemContainerGenerator.ContainerFromItem(message) is not FrameworkElement element) return;

        MessagesList.UpdateLayout();
        double y = element.TransformToAncestor(ChatScroll).Transform(new Point(0, 0)).Y;
        ChatScroll.ScrollToVerticalOffset(Math.Max(0, ChatScroll.VerticalOffset + y - 8));

        message.IsHighlighted = true;
        await Task.Delay(1400);
        message.IsHighlighted = false;
    }

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T match) return match;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d)
                : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            if (FindDescendant<T>(child) is { } found) return found;
        }
        return null;
    }

    // ------------------------------------------------------------ đính kèm ảnh / tệp

    private void AttachButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn ảnh hoặc tệp để đính kèm",
            Multiselect = true,
            Filter = "Ảnh và tệp văn bản|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.txt;*.md;*.json;*.csv;*.xml;*.yaml;*.yml;*.log;*.cs;*.py;*.js;*.ts;*.html;*.css;*.sql|Tất cả tệp|*.*"
        };
        if (dlg.ShowDialog(this) == true) AddFiles(dlg.FileNames);
    }

    /// <summary>Ctrl+V: dán ảnh (ảnh chụp màn hình...) hoặc tệp đã copy trong Explorer; còn lại dán chữ như bình thường.</summary>
    private void InputBox_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        try
        {
            var data = e.DataObject;
            if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files)
            {
                AddFiles(files);
                e.CancelCommand();
                return;
            }

            bool hasText = data.GetDataPresent(DataFormats.UnicodeText) || data.GetDataPresent(DataFormats.Text);
            bool hasImage = data.GetDataPresent(DataFormats.Bitmap) || data.GetDataPresent(DataFormats.Dib);
            if (!hasText && hasImage && Clipboard.GetImage() is { } image)
            {
                AddClipboardImage(image);
                e.CancelCommand();
            }
        }
        catch (ExternalException)
        {
            // clipboard đang bị app khác giữ: bỏ qua, dán chữ như thường
        }
    }

    private void Window_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (MainTabs.SelectedIndex != 0) return;   // chỉ đính kèm ở tab chat
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void Window_PreviewDrop(object sender, DragEventArgs e)
    {
        if (MainTabs.SelectedIndex != 0) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            AddFiles(files);
            e.Handled = true;
            InputBox.Focus();
        }
    }

    private void AddFiles(IEnumerable<string> paths)
    {
        var errors = new List<string>();
        foreach (var path in paths)
        {
            if (_pending.Count >= AttachmentLoader.MaxAttachments)
            {
                errors.Add($"Tối đa {AttachmentLoader.MaxAttachments} tệp cho mỗi tin nhắn.");
                break;
            }
            var (attachment, error) = AttachmentLoader.LoadFile(path);
            if (attachment != null) _pending.Add(attachment);
            else if (error != null) errors.Add(error);
        }
        ShowAttachErrors(errors);
    }

    private void AddClipboardImage(BitmapSource image)
    {
        if (_pending.Count >= AttachmentLoader.MaxAttachments)
        {
            ShowAttachErrors(new List<string> { $"Tối đa {AttachmentLoader.MaxAttachments} tệp cho mỗi tin nhắn." });
            return;
        }
        try { _pending.Add(AttachmentLoader.FromBitmap(image)); }
        catch (Exception ex) { ShowAttachErrors(new List<string> { "Không xử lý được ảnh dán: " + ex.Message }); }
    }

    private void ShowAttachErrors(List<string> errors)
    {
        if (errors.Count == 0) return;
        MessageBox.Show(this, string.Join("\n", errors.Distinct()), "Đính kèm", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // ------------------------------------------------------------ chat

    private void InputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Enter = gửi, Shift+Enter = xuống dòng
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            if (!IsBusy) _ = SendAsync();
        }
    }

    private void SendButton_Click(object sender, RoutedEventArgs e)
    {
        if (IsBusy) _cts?.Cancel();   // nút đang là "Dừng"
        else _ = SendAsync();
    }

    private async Task SendAsync()
    {
        var text = InputBox.Text.Trim();
        if (text.Length == 0 && _pending.Count == 0) return;

        if (!_settings.IsConfigured)
        {
            MessageBox.Show(this, "Hãy nhập API URL, Model và API Key trong phần Cài đặt.", "Chưa cấu hình",
                MessageBoxButton.OK, MessageBoxImage.Information);
            OpenSettings();
            return;
        }

        InputBox.Clear();
        var attachments = _pending.ToList();
        _pending.Clear();
        _messages.Add(new ChatMessage { Role = "user", Content = text, Attachments = attachments });
        var reply = new ChatMessage { Role = "assistant", IsStreaming = true };
        _messages.Add(reply);

        _cts = new CancellationTokenSource();
        SendButton.Content = "Dừng";

        try
        {
            var client = new AzureFoundryClient(_settings);
            // Lịch sử gửi đi: mọi tin trừ tin trả lời đang sinh (rỗng)
            var history = _messages.Where(m => m != reply).ToList();
            await foreach (var piece in client.StreamChatAsync(history, _cts.Token))
            {
                reply.Content += piece;
                ScrollToEnd();
            }
            if (reply.Content.Length == 0) reply.Content = "(không có nội dung trả về)";
        }
        catch (OperationCanceledException)
        {
            if (reply.Content.Length == 0) reply.Content = "(đã dừng)";
        }
        catch (Exception ex)
        {
            _messages.Remove(reply);
            _messages.Add(new ChatMessage { Role = "assistant", IsError = true, Content = "Lỗi: " + ex.Message });
        }
        finally
        {
            reply.IsStreaming = false;
            ScrollToEnd();
            _cts.Dispose();
            _cts = null;
            SendButton.Content = "Gửi";
            InputBox.Focus();
        }
    }
}
