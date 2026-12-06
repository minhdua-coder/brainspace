using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AzureFoundryChat.Models;
using AzureFoundryChat.Services;

namespace AzureFoundryChat;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<Conversation> _conversations = new();
    private Conversation _current = null!;
    private AppSettings _settings;
    private CancellationTokenSource? _cts;

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsStore.Load();

        foreach (var c in ConversationStore.LoadAll())
            _conversations.Add(c);
        ConversationList.ItemsSource = _conversations;

        // Mở hội thoại gần nhất (hoặc tạo mới nếu chưa có)
        if (_conversations.Count > 0) ConversationList.SelectedItem = _conversations[0];
        else StartNewConversation();

        UpdateStatus();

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
        Dispatcher.BeginInvoke(new Action(() => ChatScroll.ScrollToEnd()), System.Windows.Threading.DispatcherPriority.Background);

    // ---------------- Hội thoại ----------------

    private void ShowConversation(Conversation c)
    {
        if (_current != null) _current.Messages.CollectionChanged -= Messages_CollectionChanged;
        _current = c;
        _current.Messages.CollectionChanged += Messages_CollectionChanged;
        MessagesList.ItemsSource = _current.Messages;
        ScrollToEnd();
    }

    private void Messages_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        ScrollToEnd();

    private void StartNewConversation()
    {
        // Nếu đã có một hội thoại trống thì dùng lại, không tạo thêm
        var empty = _conversations.FirstOrDefault(c => c.Messages.Count == 0);
        if (empty == null)
        {
            empty = new Conversation();
            _conversations.Insert(0, empty);
        }
        ConversationList.SelectedItem = empty;
    }

    private void ConversationList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ConversationList.SelectedItem is Conversation c && c != _current)
            ShowConversation(c);
    }

    private void NewChatButton_Click(object sender, RoutedEventArgs e)
    {
        StartNewConversation();
        InputBox.Focus();
    }

    /// <summary>Ghi hội thoại xuống đĩa và đưa nó lên đầu danh sách.</summary>
    private void Persist(Conversation c)
    {
        c.EnsureTitle();
        c.UpdatedAt = DateTime.Now;

        var index = _conversations.IndexOf(c);
        if (index > 0) _conversations.Move(index, 0);

        try
        {
            ConversationStore.Save(c);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Không lưu được lịch sử: " + ex.Message;
        }
    }

    private void DeleteConversation(Conversation c)
    {
        if (c.Messages.Count > 0 &&
            MessageBox.Show(this, $"Xóa hội thoại “{c.Title}”? Không thể hoàn tác.", "Xóa hội thoại",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        if (c == _current) _cts?.Cancel();

        try
        {
            ConversationStore.Delete(c);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không xóa được file: " + ex.Message, "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var wasCurrent = c == _current;
        _conversations.Remove(c);
        if (wasCurrent)
        {
            if (_conversations.Count > 0) ConversationList.SelectedItem = _conversations[0];
            else StartNewConversation();
        }
    }

    private void DeleteConversationMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: Conversation c })
            DeleteConversation(c);
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e) => DeleteConversation(_current);

    // ---------------- Cài đặt ----------------

    private void OpenSettings()
    {
        var dlg = new SettingsWindow(_settings) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            _settings = dlg.Result;
            SettingsStore.Save(_settings);
            UpdateStatus();
        }
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettings();

    // ---------------- Gửi tin ----------------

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

    private void SetBusy(bool busy)
    {
        SendButton.Content = busy ? "Dừng" : "Gửi";
        // Không cho đổi / tạo hội thoại khi model đang trả lời
        ConversationList.IsEnabled = !busy;
        NewChatButton.IsEnabled = !busy;
    }

    private async Task SendAsync()
    {
        var text = InputBox.Text.Trim();
        if (text.Length == 0) return;

        if (!_settings.IsConfigured)
        {
            MessageBox.Show(this, "Hãy nhập API URL, Model và API Key trong phần Cài đặt.", "Chưa cấu hình",
                MessageBoxButton.OK, MessageBoxImage.Information);
            OpenSettings();
            return;
        }

        var conversation = _current;
        var messages = conversation.Messages;

        InputBox.Clear();
        messages.Add(new ChatMessage { Role = "user", Content = text });
        Persist(conversation);   // lưu ngay câu hỏi, phòng khi app bị tắt giữa chừng

        var reply = new ChatMessage { Role = "assistant" };
        messages.Add(reply);

        _cts = new CancellationTokenSource();
        SetBusy(true);

        try
        {
            var client = new AzureFoundryClient(_settings);
            // Lịch sử gửi đi: mọi tin trừ tin trả lời đang sinh (rỗng)
            var history = messages.Where(m => m != reply).ToList();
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
            messages.Remove(reply);
            messages.Add(new ChatMessage { Role = "assistant", IsError = true, Content = "Lỗi: " + ex.Message });
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
            // Hội thoại có thể vừa bị xóa trong lúc chờ -> không ghi lại
            if (_conversations.Contains(conversation)) Persist(conversation);
            InputBox.Focus();
        }
    }
}
