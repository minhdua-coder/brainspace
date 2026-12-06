using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AzureFoundryChat.Services;

public enum JsonTokenKind { Plain, Key, String, Number, Literal, Punct }

public readonly record struct JsonToken(string Text, JsonTokenKind Kind);

/// <summary>Tô màu / định dạng JSON (không phụ thuộc WPF để dễ test).</summary>
public static class JsonHighlighter
{
    /// <summary>Có phải JSON hợp lệ (bắt đầu bằng { hoặc [) hay không.</summary>
    public static bool LooksLikeJson(string code)
    {
        var t = code.Trim();
        if (t.Length < 2 || (t[0] != '{' && t[0] != '[')) return false;
        try { using var _ = JsonDocument.Parse(t); return true; }
        catch (JsonException) { return false; }
    }

    /// <summary>Nếu JSON hợp lệ và đang nằm trên một dòng thì trả về bản xuống dòng/thụt lề; ngược lại null.</summary>
    public static string? TryPrettyPrint(string code)
    {
        var t = code.Trim();
        if (t.Contains('\n')) return null;
        try
        {
            using var doc = JsonDocument.Parse(t);
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions
            {
                Indented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }))
            {
                doc.WriteTo(w);
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Tách chuỗi thành các token để tô màu. Chịu được JSON chưa đầy đủ (đang streaming).</summary>
    public static List<JsonToken> Tokenize(string s)
    {
        var tokens = new List<JsonToken>();
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            int start = i;

            if (char.IsWhiteSpace(c))
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                tokens.Add(new(s[start..i], JsonTokenKind.Plain));
            }
            else if (c == '"')
            {
                i++;
                while (i < s.Length)
                {
                    if (s[i] == '\\') { i += 2; continue; }
                    if (s[i] == '"') { i++; break; }
                    i++;
                }
                if (i > s.Length) i = s.Length;

                int j = i;
                while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
                bool isKey = j < s.Length && s[j] == ':';
                tokens.Add(new(s[start..i], isKey ? JsonTokenKind.Key : JsonTokenKind.String));
            }
            else if (char.IsDigit(c) || c == '-')
            {
                i++;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] is '.' or 'e' or 'E' or '+' or '-')) i++;
                tokens.Add(new(s[start..i], JsonTokenKind.Number));
            }
            else if (char.IsLetter(c))
            {
                while (i < s.Length && char.IsLetter(s[i])) i++;
                var word = s[start..i];
                tokens.Add(new(word, word is "true" or "false" or "null" ? JsonTokenKind.Literal : JsonTokenKind.Plain));
            }
            else
            {
                i++;
                tokens.Add(new(s[start..i], JsonTokenKind.Punct));
            }
        }
        return tokens;
    }
}
