using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Threading;
using AzureFoundryChat.Services;

namespace AzureFoundryChat.Controls;

/// <summary>Hiển thị markdown (chỉ đọc). Cập nhật gộp để streaming không bị giật.</summary>
public class MarkdownViewer : RichTextBox
{
    public static readonly DependencyProperty MarkdownProperty = DependencyProperty.Register(
        nameof(Markdown), typeof(string), typeof(MarkdownViewer),
        new PropertyMetadata("", (d, _) => ((MarkdownViewer)d).ScheduleRender()));

    private bool _renderQueued;

    public MarkdownViewer()
    {
        IsReadOnly = true;
        IsDocumentEnabled = true;          // cho phép click link / nút bên trong tài liệu
        IsUndoEnabled = false;
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        Padding = new Thickness(0);
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

        AddHandler(Hyperlink.RequestNavigateEvent, new RequestNavigateEventHandler(OnNavigate));
    }

    public string Markdown
    {
        get => (string)GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    private void ScheduleRender()
    {
        if (_renderQueued) return;
        _renderQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _renderQueued = false;
            Document = MarkdownRenderer.Build(Markdown);
        }));
    }

    private static void OnNavigate(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch { /* bỏ qua */ }
    }

    // RichTextBox nuốt con lăn chuột -> chuyển lên ScrollViewer của khung chat
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (e.Handled) return;
        e.Handled = true;
        var args = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = MouseWheelEvent,
            Source = this
        };
        (Parent as UIElement)?.RaiseEvent(args);
    }
}
