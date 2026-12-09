using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AzureFoundryChat.Models;

namespace AzureFoundryChat.Services;

/// <summary>Đọc tệp / ảnh clipboard thành <see cref="Attachment"/>; ảnh lớn được thu nhỏ trước khi gửi.</summary>
public static class AttachmentLoader
{
    public const int MaxAttachments = 10;
    public const int MaxTextBytes = 256 * 1024;
    private const long MaxImageFileBytes = 25L * 1024 * 1024;
    private const long MaxRawImageBytes = 10L * 1024 * 1024;       // gif / webp gửi nguyên
    private const long ResizeThresholdBytes = 5L * 1024 * 1024;
    private const int MaxImageDimension = 2048;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".json", ".jsonc", ".csv", ".tsv", ".log", ".xml", ".yaml", ".yml", ".toml",
        ".ini", ".cfg", ".conf", ".config", ".env", ".cs", ".csx", ".vb", ".fs", ".py", ".js", ".jsx", ".ts", ".tsx",
        ".html", ".htm", ".css", ".scss", ".sql", ".sh", ".bash", ".ps1", ".bat", ".cmd", ".java", ".kt", ".go",
        ".rs", ".c", ".h", ".cpp", ".hpp", ".rb", ".php", ".swift", ".lua", ".r", ".tex", ".srt", ".vtt",
        ".csproj", ".sln", ".props", ".targets", ".xaml", ".razor", ".cshtml", ".http", ".gitignore", ".dockerfile"
    };

    /// <summary>Nạp một tệp từ đường dẫn. Trả về (attachment, null) hoặc (null, thông báo lỗi).</summary>
    public static (Attachment? Attachment, string? Error) LoadFile(string path)
    {
        var name = Path.GetFileName(path);
        try
        {
            if (Directory.Exists(path)) return (null, $"{name}: chỉ hỗ trợ tệp, không hỗ trợ thư mục.");
            var info = new FileInfo(path);
            if (!info.Exists) return (null, $"Không tìm thấy tệp: {path}");

            return ImageExtensions.Contains(info.Extension) ? LoadImage(info) : LoadText(info);
        }
        catch (Exception ex)
        {
            return (null, $"{name}: {ex.Message}");
        }
    }

    /// <summary>Tạo attachment từ ảnh dán từ clipboard.</summary>
    public static Attachment FromBitmap(BitmapSource image)
    {
        return new Attachment
        {
            Name = $"Ảnh dán {DateTime.Now:HH-mm-ss}.png",
            Kind = AttachmentKind.Image,
            MimeType = "image/png",
            Data = Encode(Downscale(image), jpeg: false)
        };
    }

    // ------------------------------------------------------------------ ảnh

    private static (Attachment?, string?) LoadImage(FileInfo info)
    {
        if (info.Length > MaxImageFileBytes) return (null, $"{info.Name}: ảnh quá lớn (tối đa 25 MB).");
        var bytes = File.ReadAllBytes(info.FullName);
        var ext = info.Extension.ToLowerInvariant();

        // gif / webp: gửi nguyên bản
        if (ext is ".gif" or ".webp")
        {
            if (bytes.Length > MaxRawImageBytes) return (null, $"{info.Name}: ảnh quá lớn (tối đa 10 MB cho {ext}).");
            return (new Attachment
            {
                Name = info.Name,
                Kind = AttachmentKind.Image,
                MimeType = ext == ".gif" ? "image/gif" : "image/webp",
                Data = bytes
            }, null);
        }

        BitmapSource source;
        try { source = Decode(bytes); }
        catch { return (null, $"{info.Name}: không đọc được ảnh."); }

        bool jpeg = ext is ".jpg" or ".jpeg";
        bool needsReencode = ext == ".bmp"
            || bytes.Length > ResizeThresholdBytes
            || Math.Max(source.PixelWidth, source.PixelHeight) > MaxImageDimension;

        if (!needsReencode)
        {
            return (new Attachment
            {
                Name = info.Name,
                Kind = AttachmentKind.Image,
                MimeType = jpeg ? "image/jpeg" : "image/png",
                Data = bytes
            }, null);
        }

        var name = ext == ".bmp" ? Path.ChangeExtension(info.Name, ".png") : info.Name;
        return (new Attachment
        {
            Name = name,
            Kind = AttachmentKind.Image,
            MimeType = jpeg ? "image/jpeg" : "image/png",
            Data = Encode(Downscale(source), jpeg)
        }, null);
    }

    private static BitmapSource Decode(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = ms;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static BitmapSource Downscale(BitmapSource source)
    {
        int longest = Math.Max(source.PixelWidth, source.PixelHeight);
        if (longest <= MaxImageDimension) return source;

        double scale = (double)MaxImageDimension / longest;
        var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
        scaled.Freeze();
        return scaled;
    }

    private static byte[] Encode(BitmapSource source, bool jpeg)
    {
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder { QualityLevel = 85 } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    // ------------------------------------------------------------ văn bản

    private static (Attachment?, string?) LoadText(FileInfo info)
    {
        if (info.Length == 0) return (null, $"{info.Name}: tệp rỗng.");
        if (info.Length > MaxTextBytes)
            return (null, $"{info.Name}: tệp quá lớn (tối đa {MaxTextBytes / 1024} KB cho tệp văn bản).");

        var bytes = File.ReadAllBytes(info.FullName);
        bool knownExtension = TextExtensions.Contains(info.Extension) || TextExtensions.Contains(info.Name);

        if (HasNulBytes(bytes) || (!knownExtension && !IsValidUtf8(bytes)))
            return (null, $"{info.Name}: định dạng chưa được hỗ trợ (chỉ hỗ trợ ảnh và tệp văn bản / code).");

        using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        return (new Attachment { Name = info.Name, Kind = AttachmentKind.Text, Text = reader.ReadToEnd() }, null);
    }

    private static bool HasNulBytes(byte[] bytes)
    {
        // UTF-16 có BOM chứa byte 0 nhưng vẫn là văn bản
        if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
            return false;
        int n = Math.Min(bytes.Length, 8000);
        for (int i = 0; i < n; i++)
            if (bytes[i] == 0) return true;
        return false;
    }

    private static bool IsValidUtf8(byte[] bytes)
    {
        try { new UTF8Encoding(false, true).GetString(bytes); return true; }
        catch (DecoderFallbackException) { return false; }
    }
}
