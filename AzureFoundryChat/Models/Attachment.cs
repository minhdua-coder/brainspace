namespace AzureFoundryChat.Models;

public enum AttachmentKind { Image, Text }

/// <summary>Tệp đính kèm trong một tin nhắn: ảnh (gửi dạng vision) hoặc tệp văn bản/code (nhúng vào nội dung).</summary>
public class Attachment
{
    public required string Name { get; init; }
    public required AttachmentKind Kind { get; init; }

    /// <summary>Chỉ với ảnh: image/png, image/jpeg, image/gif, image/webp.</summary>
    public string MimeType { get; init; } = "";

    /// <summary>Chỉ với ảnh: byte của ảnh (đã thu nhỏ nếu quá lớn).</summary>
    public byte[] Data { get; init; } = Array.Empty<byte>();

    /// <summary>Chỉ với tệp văn bản: nội dung.</summary>
    public string Text { get; init; } = "";

    public bool IsImage => Kind == AttachmentKind.Image;

    public long SizeBytes => IsImage ? Data.Length : System.Text.Encoding.UTF8.GetByteCount(Text);

    public string SizeText => SizeBytes switch
    {
        < 1024 => $"{SizeBytes} B",
        < 1024 * 1024 => $"{SizeBytes / 1024.0:0.#} KB",
        _ => $"{SizeBytes / 1024.0 / 1024.0:0.#} MB"
    };
}
