using System.IO;
using System.Text.Json;

namespace AzureFoundryChat.Services;

public sealed class PromptEditorState
{
    public string Orig { get; set; } = "";
    public string Rev { get; set; } = "";
    public bool Example { get; set; }
    public bool Locked { get; set; } = true;
}

/// <summary>Lưu trạng thái tab Sửa prompt tại %APPDATA%\AzureFoundryChat\prompt-editor.json.</summary>
public static class PromptEditorStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AzureFoundryChat", "prompt-editor.json");

    public static PromptEditorState? Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<PromptEditorState>(File.ReadAllText(FilePath))
                : null;
        }
        catch
        {
            return null;
        }
    }

    public static void Save(PromptEditorState state)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // không lưu được thì bỏ qua, không làm phiền người dùng
        }
    }
}
