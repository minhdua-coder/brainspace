using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using AzureFoundryChat.Models;
using AzureFoundryChat.Services;

namespace AzureFoundryChat;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<ChatMessage> _messages = new();
    private AppSettings _settings;
    private CancellationTokenSource? _cts;

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsStore.Load();
        MessagesList.ItemsSource = _messages;
        _messages.CollectionChanged += (_, _) => ScrollToEnd();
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

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        _messages.Clear();
    }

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
        if (text.Length == 0) return;

        if (!_settings.IsConfigured)
        {
            MessageBox.Show(this, "Hãy nhập API URL, Model và API Key trong phần Cài đặt.", "Chưa cấu hình",
                MessageBoxButton.OK, MessageBoxImage.Information);
            OpenSettings();
            return;
        }

        InputBox.Clear();
        _messages.Add(new ChatMessage { Role = "user", Content = text });
        var reply = new ChatMessage { Role = "assistant" };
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
            _cts.Dispose();
            _cts = null;
            SendButton.Content = "Gửi";
            InputBox.Focus();
        }
    }
}
