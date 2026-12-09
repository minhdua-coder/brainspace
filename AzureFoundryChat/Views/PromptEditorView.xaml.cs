using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AzureFoundryChat.Models;
using AzureFoundryChat.Services;

namespace AzureFoundryChat.Views;

/// <summary>Tab "Sửa prompt": so sánh bản gốc / bản chỉnh sửa như công cụ diff và chat để model sửa từng chỗ.</summary>
public partial class PromptEditorView : UserControl
{
    private const string ExampleOriginal =
        "Bạn là trợ lý chăm sóc khách hàng của một cửa hàng bánh thủ công.\n\n# Nhiệm vụ\n" +
        "- Trả lời câu hỏi về sản phẩm, giá và thời gian giao hàng.\n" +
        "- Luôn xưng \"em\" và gọi khách là \"anh/chị\".\n" +
        "- Trả lời ngắn gọn, tối đa 5 câu.\n\n# Quy tắc\n" +
        "1. Không bịa thông tin. Nếu không biết, hãy nói sẽ chuyển cho nhân viên.\n" +
        "2. Không thảo luận về chính trị hoặc tôn giáo.\n" +
        "3. Giá tham khảo: bánh mì 12.000đ, bánh bông lan 35.000đ.\n\n# Định dạng\n" +
        "Trả lời bằng văn bản thuần, không dùng markdown.\nKết thúc bằng một lời cảm ơn.";

    private const string ExampleRevised =
        "Bạn là trợ lý chăm sóc khách hàng của một cửa hàng bánh thủ công.\n\n# Nhiệm vụ\n" +
        "- Trả lời câu hỏi về sản phẩm, giá và thời gian giao hàng.\n" +
        "- Luôn xưng \"em\" và gọi khách là \"anh/chị\".\n" +
        "- Trả lời ngắn gọn, tối đa 3 câu.\n\n# Quy tắc\n" +
        "1. Không bịa thông tin. Nếu không biết, hãy nói sẽ chuyển cho nhân viên và xin số điện thoại của khách.\n" +
        "2. Không thảo luận về chính trị hoặc tôn giáo.\n" +
        "3. Giá tham khảo: bánh mì 12.000đ, bánh bông lan 35.000đ.\n" +
        "4. Khi khách hỏi về giao hàng, hỏi quận/huyện của khách trước khi báo thời gian.\n\n# Định dạng\n" +
        "Trả lời bằng văn bản thuần, không dùng markdown.";

    // Trạng thái (giống bản web: orig = bản gốc, rev = bản chỉnh sửa)
    private string _orig;
    private string _rev;
    private bool _example;
    private bool _locked;           // false: bản gốc đi theo bản chỉnh sửa khi gõ (chưa chốt bản gốc)
    private readonly List<string> _undo = new();
    private readonly List<ChatMessage> _turns = new();   // lịch sử chat gửi cho model

    private AppSettings _settings = new();
    private DiffResult _diff = new();
    private bool _busy;
    private bool _suppressTextChanged;
    private bool _paintQueued;
    private CancellationTokenSource? _cts;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

    public event Action? OpenSettingsRequested;

    public PromptEditorView()
    {
        InitializeComponent();

        var saved = PromptEditorStore.Load();
        if (saved != null)
        {
            _orig = Norm(saved.Orig);
            _rev = Norm(saved.Rev);
            _example = saved.Example;
            _locked = saved.Locked;
        }
        else
        {
            _orig = ExampleOriginal;
            _rev = ExampleRevised;
            _example = true;
            _locked = true;
        }

        _saveTimer.Tick += (_, _) => SaveNow();
        Dispatcher.ShutdownStarted += (_, _) => SaveNow();

        RevBox.TextChanged += RevBox_TextChanged;
        RevBox.SizeChanged += (_, _) => DrawHighlights();
        RevBox.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(RevBox_ScrollChanged));
        LeftBox.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(LeftBox_ScrollChanged));
        DataObject.AddPastingHandler(RevBox, RevBox_Pasting);
        AskBox.TextChanged += (_, _) => AskHint.Visibility = AskBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => { PaintSoon(); };

        UpdateModelInfo();
        Refresh();
    }

    public AppSettings Settings
    {
        get => _settings;
        set { _settings = value; UpdateModelInfo(); }
    }

    private Brush Res(string key) => (Brush)FindResource(key);
    private static string Norm(string s) => s.Replace("\r\n", "\n").Replace('\r', '\n');

    private void UpdateModelInfo()
    {
        var text = _settings.IsConfigured ? $"Mô hình: {_settings.Model}" : "Chưa cấu hình kết nối";
        ModelInfoText.Text = text;
        ChatModelText.Text = text;
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettingsRequested?.Invoke();

    // ------------------------------------------------------------------ lưu

    private void SaveSoon()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveNow()
    {
        _saveTimer.Stop();
        PromptEditorStore.Save(new PromptEditorState { Orig = _orig, Rev = _rev, Example = _example, Locked = _locked });
    }

    // ------------------------------------------------------- hiển thị diff

    /// <summary>Đặt lại toàn bộ giao diện theo trạng thái (đồng bộ ô nhập, vẽ lại, cập nhật nút, lưu).</summary>
    private void Refresh()
    {
        SetRevText(_rev);
        Paint();
        UpdateButtons();
        SaveSoon();
    }

    private void SetRevText(string text)
    {
        if (Norm(RevBox.Text) == text) return;
        _suppressTextChanged = true;
        RevBox.Text = text;
        _suppressTextChanged = false;
    }

    private void PaintSoon()
    {
        if (_paintQueued) return;
        _paintQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _paintQueued = false;
            Paint();
            UpdateButtons();
        }));
    }

    private void Paint()
    {
        _diff = TextDiff.Compute(_orig, _rev);
        BuildLeftDocument();

        StatsAdd.Text = "+" + _diff.Added;
        StatsDel.Text = "−" + _diff.Removed;
        LeftPlaceholder.Visibility = _orig.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RevPlaceholder.Visibility = RevBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        // vẽ lớp tô màu và đồng bộ cuộn sau khi bố cục đã cập nhật
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            DrawHighlights();
            SyncLeftToRev();
        }));
    }

    private void UpdateButtons()
    {
        bool same = _orig == _rev;
        UndoButton.IsEnabled = _undo.Count > 0 && !_busy;
        AcceptButton.IsEnabled = !same;
        ResetButton.IsEnabled = !same;
        ExampleBadge.Visibility = _example ? Visibility.Visible : Visibility.Collapsed;
        ExampleHint.Visibility = _example ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Ô trái: bản gốc, dòng bị xóa / đổi tô đỏ nhạt, phần khác biệt trong dòng tô đậm hơn.</summary>
    private string _leftKey = "";

    /// <summary>Khóa mô tả nội dung ô trái; không đổi thì khỏi dựng lại tài liệu (gõ phím nhiều lần không làm giật).</summary>
    private string LeftKey()
    {
        var sb = new StringBuilder();
        foreach (var line in _diff.Left)
        {
            sb.Append(line.Kind == DiffKind.Del ? '-' : ' ').Append(line.Text);
            if (line.Parts != null)
                foreach (var part in line.Parts) sb.Append('\u0001').Append(part.Mark ? '1' : '0').Append(part.Text.Length);
            sb.Append('\n');
        }
        return sb.ToString();
    }

    private void BuildLeftDocument()
    {
        var key = LeftKey();
        if (key == _leftKey && LeftBox.Document.Blocks.Count > 0) return;
        _leftKey = key;

        var delBg = Res("DelBg");
        var delHl = Res("DelHl");
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = (FontFamily)FindResource("Mono"),
            FontSize = 13
        };

        foreach (var line in _diff.Left)
        {
            var p = new Paragraph { Margin = new Thickness(0), Padding = new Thickness(12, 0, 12, 0) };
            if (line.Kind == DiffKind.Del) p.Background = delBg;

            if (line.Parts is { Count: > 0 })
            {
                foreach (var part in line.Parts)
                {
                    var run = new Run(part.Text);
                    if (part.Mark) run.Background = delHl;
                    p.Inlines.Add(run);
                }
            }
            else
            {
                p.Inlines.Add(new Run(line.Text.Length == 0 ? "​" : line.Text));
            }
            doc.Blocks.Add(p);
        }
        LeftBox.Document = doc;
    }

    // ---- ô phải: tô màu bằng các hình chữ nhật đặt phía sau ô nhập (ô nhập trong suốt)

    private static List<(int Start, int End)> LogicalLines(string text)
    {
        var lines = new List<(int, int)>();
        if (text.Length == 0) return lines;

        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n') continue;
            int end = i > start && text[i - 1] == '\r' ? i - 1 : i;
            lines.Add((start, end));
            start = i + 1;
        }
        lines.Add((start, text.Length));
        return lines;
    }

    private bool TryLineBounds((int Start, int End) line, out double top, out double bottom)
    {
        top = bottom = 0;
        try
        {
            var first = RevBox.GetRectFromCharacterIndex(line.Start);
            if (first.IsEmpty) return false;
            var last = line.End > line.Start ? RevBox.GetRectFromCharacterIndex(line.End - 1, true) : first;
            if (last.IsEmpty) last = first;
            top = first.Top;
            bottom = last.Bottom;
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private void AddBand(double top, double height, Brush fill, double width)
    {
        var band = new Rectangle { Width = width, Height = Math.Max(1, height), Fill = fill };
        Canvas.SetLeft(band, 0);
        Canvas.SetTop(band, top);
        HighlightLayer.Children.Add(band);
    }

    private void DrawHighlights()
    {
        HighlightLayer.Children.Clear();
        var text = RevBox.Text;
        if (Norm(text) != _rev || RevBox.ActualWidth <= 0) return;   // chưa kịp cập nhật: lượt vẽ sau sẽ lo

        var lines = LogicalLines(text);
        double width = Math.Max(0, RevBox.ActualWidth - SystemParameters.VerticalScrollBarWidth);
        var addBg = Res("AddBg");
        var gapLine = Res("DelLine");

        for (int i = 0; i < lines.Count && i < _diff.Right.Count; i++)
        {
            bool isAdd = _diff.Right[i].Kind == DiffKind.Add;
            bool gapAbove = _diff.GapBefore.Contains(i);
            if (!isAdd && !gapAbove) continue;
            if (!TryLineBounds(lines[i], out double top, out double bottom)) continue;

            if (isAdd) AddBand(top, bottom - top, addBg, width);
            if (gapAbove) AddBand(top - 1, 2, gapLine, width);
        }

        if (lines.Count > 0 && _diff.GapBefore.Contains(lines.Count) &&
            TryLineBounds(lines[^1], out _, out double lastBottom))
        {
            AddBand(lastBottom - 1, 2, gapLine, width);
        }
    }

    // ------------------------------------------------------- đồng bộ cuộn

    private void RevBox_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        DrawHighlights();
        if (e.VerticalChange != 0) SyncLeftToRev();
    }

    private void LeftBox_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange == 0) return;
        double max = e.ExtentHeight - e.ViewportHeight;
        double ratio = max > 0 ? e.VerticalOffset / max : 0;
        double revMax = RevBox.ExtentHeight - RevBox.ViewportHeight;
        double target = revMax > 0 ? ratio * revMax : 0;
        if (Math.Abs(RevBox.VerticalOffset - target) > 1) RevBox.ScrollToVerticalOffset(target);
    }

    private void SyncLeftToRev()
    {
        double max = RevBox.ExtentHeight - RevBox.ViewportHeight;
        double ratio = max > 0 ? RevBox.VerticalOffset / max : 0;
        double leftMax = LeftBox.ExtentHeight - LeftBox.ViewportHeight;
        double target = leftMax > 0 ? ratio * leftMax : 0;
        if (Math.Abs(LeftBox.VerticalOffset - target) > 1) LeftBox.ScrollToVerticalOffset(target);
    }

    private void ScrollToFirstChange()
    {
        var lines = LogicalLines(RevBox.Text);
        for (int i = 0; i < lines.Count && i < _diff.Right.Count; i++)
        {
            if (_diff.Right[i].Kind != DiffKind.Add && !_diff.GapBefore.Contains(i)) continue;
            int visualLine = RevBox.GetLineIndexFromCharacterIndex(lines[i].Start);
            if (visualLine >= 0) RevBox.ScrollToLine(Math.Max(0, visualLine - 2));
            return;
        }
    }

    // ------------------------------------------------------- ô chỉnh sửa

    private void RevBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressTextChanged) return;
        _rev = Norm(RevBox.Text);
        if (!_locked) _orig = _rev;
        _example = false;
        PaintSoon();
        SaveSoon();
    }

    /// <summary>Dán vào ô trống hoặc dán đè toàn bộ: đó là prompt mới, bản gốc chốt luôn theo nó.</summary>
    private void RevBox_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        bool whole = RevBox.Text.Length == 0 ||
                     (RevBox.SelectionStart == 0 && RevBox.SelectionLength == RevBox.Text.Length);
        if (!whole && !_example) return;

        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _rev = Norm(RevBox.Text);
            _orig = _rev;
            _locked = true;
            _example = false;
            _undo.Clear();
            Refresh();
        }));
    }

    // ------------------------------------------------------- thanh công cụ

    private void UndoButton_Click(object sender, RoutedEventArgs e)
    {
        if (_undo.Count == 0) return;
        _rev = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        AddNote("Đã hoàn tác một lần sửa.");
        Refresh();
    }

    private void AcceptButton_Click(object sender, RoutedEventArgs e)
    {
        if (_orig == _rev) return;
        _orig = _rev;
        _locked = true;
        AddNote("Đã lấy bản chỉnh sửa làm bản gốc mới.");
        Refresh();
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        if (_rev == _orig) return;
        _undo.Add(_rev);
        _rev = _orig;
        AddNote("Đã bỏ thay đổi, bản chỉnh sửa trở về giống bản gốc.");
        Refresh();
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        _orig = "";
        _rev = "";
        _example = false;
        _locked = false;
        _undo.Clear();
        Refresh();
        RevBox.Focus();
    }

    private async void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        bool ok = ClipboardHelper.TrySetText(_rev.Replace("\n", "\r\n"));
        button.Content = ok ? "Đã sao chép" : "Không sao chép được";
        await Task.Delay(1800);
        button.Content = "Sao chép bản sửa";
    }

    // ------------------------------------------------------- chat chỉnh sửa

    private void AskBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            _ = SendAsync();
        }
    }

    private void SendButton_Click(object sender, RoutedEventArgs e) => _ = SendAsync();
    private void StopButton_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void SetBusy(bool busy)
    {
        _busy = busy;
        SendButton.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        StopButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        AskBox.IsEnabled = !busy;
        UpdateButtons();
    }

    private void ScrollChatToEnd() =>
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => MsgScroll.ScrollToEnd()));

    private void AddChatElement(UIElement element)
    {
        EmptyHint.Visibility = Visibility.Collapsed;
        Msgs.Children.Add(element);
        ScrollChatToEnd();
    }

    private void AddNote(string text)
    {
        AddChatElement(new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            BorderBrush = Res("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 0, 0, 12),
            Child = new TextBlock { Text = text, FontSize = 13, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap }
        });
    }

    private TextBlock AddUserMessage(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
        AddChatElement(new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            MaxWidth = 760,
            Background = Res("Accent"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(40, 0, 0, 12),
            Child = block
        });
        return block;
    }

    private StackPanel AddBotMessage()
    {
        var content = new StackPanel();
        AddChatElement(new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            MaxWidth = 760,
            Background = Res("Bg"),
            BorderBrush = Res("Line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 40, 12),
            Child = content
        });
        return content;
    }

    private TextBlock Text(string text, Brush? foreground = null, FontWeight? weight = null, double size = 14) =>
        new()
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            Foreground = foreground ?? Res("Ink"),
            FontWeight = weight ?? FontWeights.Normal,
            FontSize = size
        };

    private string UserErrorText(Exception ex) =>
        "Không gửi được yêu cầu: " + ex.Message;

    private async Task SendAsync()
    {
        var request = AskBox.Text.Trim();
        if (request.Length == 0 || _busy) return;

        if (_rev.Trim().Length == 0)
        {
            AddNote("Hãy dán prompt vào ô bên phải trước.");
            RevBox.Focus();
            return;
        }
        if (!_settings.IsConfigured)
        {
            AddNote("Chưa cấu hình kết nối. Bấm “Cài đặt” để nhập API URL, Model và API Key.");
            OpenSettingsRequested?.Invoke();
            return;
        }

        AddUserMessage(request);
        AskBox.Clear();
        var bot = AddBotMessage();
        var status = Text("Đang suy nghĩ…", Res("Muted"));
        bot.Children.Add(status);

        SetBusy(true);
        _cts = new CancellationTokenSource();
        var current = _rev;
        bool jump = false;
        _locked = true;   // từ lượt đầu tiên, bản gốc không còn đi theo bản chỉnh sửa

        var history = new List<ChatMessage> { new() { Role = "user", Content = PromptPatch.Rules } };
        history.AddRange(_turns.TakeLast(8));
        history.Add(new ChatMessage { Role = "user", Content = PromptPatch.BuildUserTurn(current, request) });

        try
        {
            var client = new AzureFoundryClient(_settings);
            var raw = new StringBuilder();
            await foreach (var piece in client.StreamChatAsync(history, _cts.Token))
            {
                raw.Append(piece);
                status.Text = $"Đang soạn thay đổi… ({raw.Length} ký tự)";
                ScrollChatToEnd();
            }

            bot.Children.Clear();
            if (!PromptPatch.TryParse(raw.ToString(), out var reply, out var edits))
            {
                bot.Children.Add(Text("Mô hình không trả về danh sách thay đổi hợp lệ nên bản sửa giữ nguyên. " +
                                      "Bấm Gửi để thử lại hoặc diễn đạt rõ hơn (nếu câu trả lời bị cắt giữa chừng, hãy yêu cầu ít thay đổi hơn mỗi lượt)."));
                _turns.Add(new ChatMessage { Role = "user", Content = request });
                _turns.Add(new ChatMessage { Role = "assistant", Content = "(Không tạo được thay đổi hợp lệ.)" });
            }
            else
            {
                var outcome = PromptPatch.Apply(current, edits);
                int total = outcome.Results.Count;

                bot.Children.Add(Text(reply.Length > 0 ? reply
                    : outcome.Applied > 0 ? "Đã áp dụng các thay đổi." : "Không có thay đổi nào được áp dụng."));
                bot.Children.Add(BuildMeta(outcome, total, current.Length));
                if (total > 0) bot.Children.Add(BuildDetails(outcome.Results));

                if (outcome.Applied > 0)
                {
                    _undo.Add(current);
                    _rev = outcome.Text;
                    _example = false;
                    jump = true;
                }

                _turns.Add(new ChatMessage { Role = "user", Content = request });
                _turns.Add(new ChatMessage
                {
                    Role = "assistant",
                    Content = reply + (total > 0 ? $" (đã áp dụng {outcome.Applied}/{total} thay đổi)" : "")
                });
            }
        }
        catch (OperationCanceledException)
        {
            bot.Children.Clear();
            bot.Children.Add(Text("Đã dừng."));
        }
        catch (Exception ex)
        {
            bot.Children.Clear();
            bot.Children.Add(Text(UserErrorText(ex), Res("Bad")));
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            SetBusy(false);
            Refresh();
            if (jump) _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(ScrollToFirstChange));
            ScrollChatToEnd();
        }
    }

    private UIElement BuildMeta(PatchOutcome outcome, int total, int promptLength)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };

        if (total > 0)
        {
            var brush = outcome.Applied == total ? Res("Good") : outcome.Applied > 0 ? Res("Warn") : Res("Bad");
            var t = Text($"Đã áp dụng {outcome.Applied}/{total} thay đổi", brush, FontWeights.SemiBold, 12);
            t.Margin = new Thickness(0, 0, 10, 0);
            panel.Children.Add(t);
        }

        int percent = promptLength > 0 ? (int)Math.Round(outcome.Changed * 100.0 / promptLength) : 0;
        if (percent >= 40 && outcome.Applied > 0)
        {
            var t = Text($"Thay đổi khoảng {percent}% prompt, hãy kiểm tra kỹ trong bảng diff", Res("Warn"), FontWeights.SemiBold, 12);
            t.Margin = new Thickness(0, 0, 10, 0);
            panel.Children.Add(t);
        }

        panel.Children.Add(Text(_settings.Model, Res("Muted"), size: 12));
        return panel;
    }

    private UIElement BuildDetails(List<PatchResult> results)
    {
        var inner = new StackPanel();
        for (int i = 0; i < results.Count; i++)
        {
            var r = results[i];
            var entry = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

            var heading = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
            heading.Inlines.Add(new Run($"{i + 1}. {(r.Ok ? "Đã áp dụng" : "Không áp dụng")}")
            {
                FontWeight = FontWeights.SemiBold,
                Foreground = r.Ok ? Res("Good") : Res("Bad")
            });
            var why = r.Ok ? r.Edit.Reason : r.Why;
            if (!string.IsNullOrWhiteSpace(why))
                heading.Inlines.Add(new Run(" · " + why) { Foreground = Res("Muted") });
            entry.Children.Add(heading);

            if (r.Edit.Find != null) entry.Children.Add(CodeBlock(r.Edit.Find, Res("DelBg")));
            if (r.Edit.Replace != null)
                entry.Children.Add(CodeBlock(r.Edit.Replace.Length > 0 ? r.Edit.Replace : "(xoá đoạn trên)", Res("AddBg")));
            inner.Children.Add(entry);
        }

        return new Expander
        {
            Header = $"Xem chi tiết {results.Count} thay đổi",
            Margin = new Thickness(0, 6, 0, 0),
            Foreground = Res("Muted"),
            FontSize = 13,
            Content = inner
        };
    }

    private Border CodeBlock(string text, Brush background) => new()
    {
        Background = background,
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(8, 4, 8, 4),
        Margin = new Thickness(0, 3, 0, 0),
        Child = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = (FontFamily)FindResource("Mono"),
            FontSize = 12,
            Foreground = Res("Ink")
        }
    };
}
