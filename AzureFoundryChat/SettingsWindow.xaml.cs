using System.Windows;
using System.Windows.Media;
using AzureFoundryChat.Models;
using AzureFoundryChat.Services;

namespace AzureFoundryChat;

public partial class SettingsWindow : Window
{
    public AppSettings Result { get; private set; }

    public SettingsWindow(AppSettings current)
    {
        InitializeComponent();
        Result = current;
        UrlBox.Text = current.ApiUrl;
        ModelBox.Text = current.Model;
        KeyBox.Password = current.ApiKey;
        VersionBox.Text = current.ApiVersion;
    }

    private AppSettings ReadForm() => new()
    {
        ApiUrl = UrlBox.Text.Trim(),
        Model = ModelBox.Text.Trim(),
        ApiKey = KeyBox.Password.Trim(),
        ApiVersion = VersionBox.Text.Trim()
    };

    private void ShowResult(string text, bool ok)
    {
        ResultText.Text = text;
        ResultText.Foreground = ok ? Brushes.ForestGreen : Brushes.Firebrick;
    }

    private async void TestButton_Click(object sender, RoutedEventArgs e)
    {
        var s = ReadForm();
        if (!s.IsConfigured)
        {
            ShowResult("Hãy nhập đủ API URL, Model và API Key.", false);
            return;
        }

        TestButton.IsEnabled = false;
        ResultText.Foreground = Brushes.Gray;
        ResultText.Text = "Đang kiểm tra kết nối…";
        try
        {
            var (ok, message) = await new AzureFoundryClient(s).TestConnectionAsync();
            ShowResult(ok ? "✔ " + message : "✘ " + message, ok);
        }
        finally
        {
            TestButton.IsEnabled = true;
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var s = ReadForm();
        if (!s.IsConfigured)
        {
            ShowResult("Hãy nhập đủ API URL, Model và API Key.", false);
            return;
        }
        Result = s;
        DialogResult = true;
    }
}
