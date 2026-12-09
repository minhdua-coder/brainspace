using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AzureFoundryChat.Services;

/// <summary>Một thay đổi do model đề xuất: tìm đoạn Find (nguyên văn) và thay bằng Replace.</summary>
public sealed record PatchEdit(string? Find, string? Replace, string? Reason);

public sealed class PatchResult
{
    public PatchResult(PatchEdit edit) => Edit = edit;
    public PatchEdit Edit { get; }
    public bool Ok { get; set; }
    public string Why { get; set; } = "";
}

public sealed class PatchOutcome
{
    public string Text { get; init; } = "";
    public List<PatchResult> Results { get; init; } = new();
    public int Applied { get; init; }

    /// <summary>Tổng số ký tự bị đụng tới (để cảnh báo khi model sửa quá nhiều).</summary>
    public int Changed { get; init; }
}

/// <summary>Chỉ dẫn gửi cho model, áp dụng patch và đọc câu trả lời JSON của model.</summary>
public static class PromptPatch
{
    public const string Rules = """"
Bạn là công cụ chỉnh sửa prompt dạng "patch". Người dùng gửi một prompt hiện tại và một yêu cầu chỉnh sửa. Bạn KHÔNG viết lại prompt. Bạn chỉ trả về các thay đổi tối thiểu, mỗi thay đổi là một cặp tìm và thay thế áp lên đúng chỗ cần sửa.

NGUYÊN TẮC
1. Chỉ thay đổi những gì yêu cầu đòi hỏi: xoá, bổ sung hoặc thay thế đúng dòng hay cụm từ liên quan. Mọi chỗ khác giữ nguyên từng ký tự.
2. Không tự ý cải thiện, sắp xếp lại, đổi văn phong, đổi định dạng, sửa chính tả hay đổi tên biến và placeholder ngoài phạm vi yêu cầu. Đánh số lại chỉ khi việc thêm hoặc xoá buộc phải làm vậy, và khi đó chỉ sửa đúng các số bị ảnh hưởng.
3. Nội dung mới viết cùng ngôn ngữ, giọng văn và định dạng với đoạn xung quanh.
4. Nếu yêu cầu mơ hồ, chỉ là câu hỏi, hoặc không cần sửa gì: để "edits" là [] và trả lời hoặc hỏi lại ngắn gọn trong "reply".

CÁCH VIẾT MỖI THAY ĐỔI
- "find": đoạn trích NGUYÊN VĂN từ prompt hiện tại, đúng từng ký tự (kể cả dấu câu, khoảng trắng, xuống dòng), ngắn nhất có thể nhưng phải xuất hiện đúng 1 lần trong prompt. Nếu cụm ngắn bị trùng, thêm chữ liền kề cho đến khi duy nhất.
- "replace": nội dung thay thế.
  Thay thế: replace là chữ mới.
  Xoá: replace là chuỗi rỗng. Nếu xoá cả dòng, đưa luôn ký tự xuống dòng vào find để không để lại dòng trống.
  Bổ sung: find là đoạn neo ngay trước hoặc sau vị trí cần chèn, replace là đoạn neo đó cộng nội dung mới (giữ nguyên neo).
- "reason": một câu ngắn nêu lý do.
- Các thay đổi không được chồng lấn nhau. Mọi "find" đều lấy từ prompt hiện tại ban đầu, không phải từ kết quả sau các thay đổi khác.

ĐỊNH DẠNG TRẢ LỜI
Chỉ trả về một đối tượng JSON, không có chữ nào ngoài JSON:
{"reply": "<1 đến 3 câu tóm tắt đã sửa gì, viết bằng ngôn ngữ của người dùng>", "edits": [{"find": "...", "replace": "...", "reason": "..."}]}
"""";

    /// <summary>Nội dung lượt gửi cuối: prompt hiện tại + yêu cầu.</summary>
    public static string BuildUserTurn(string currentPrompt, string request) =>
        "PROMPT HIỆN TẠI (nằm giữa <<<PROMPT và PROMPT>>>):\n<<<PROMPT\n" + currentPrompt +
        "\nPROMPT>>>\n\nYÊU CẦU CHỈNH SỬA:\n" + request;

    // ---------------------------------------------------------------- áp dụng

    private static List<(int Start, int End)> Locate(string text, string find)
    {
        var found = new List<(int, int)>();
        int i = text.IndexOf(find, StringComparison.Ordinal);
        while (i != -1)
        {
            found.Add((i, i + find.Length));
            i = text.IndexOf(find, i + 1, StringComparison.Ordinal);
        }
        if (found.Count > 0) return found;

        // Chịu được sai khác về khoảng trắng / xuống dòng
        var trimmed = find.Trim();
        if (trimmed.Length == 0) return found;
        var words = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape);
        foreach (Match m in Regex.Matches(text, string.Join(@"\s+", words)))
            found.Add((m.Index, m.Index + m.Length));
        return found;
    }

    public static PatchOutcome Apply(string text, IReadOnlyList<PatchEdit> edits)
    {
        var results = new List<PatchResult>();
        var spans = new List<(int Start, int End, string Replace, PatchResult Result)>();

        foreach (var edit in edits)
        {
            var r = new PatchResult(edit);
            results.Add(r);
            if (edit.Find == null || edit.Replace == null) { r.Why = "Thay đổi sai định dạng."; continue; }
            if (edit.Find.Length == 0) { r.Why = "Thiếu đoạn cần tìm."; continue; }
            if (edit.Find == edit.Replace) { r.Why = "Không có gì thay đổi."; continue; }

            var loc = Locate(text, edit.Find);
            if (loc.Count == 0) { r.Why = "Không tìm thấy đoạn này trong prompt hiện tại."; continue; }
            if (loc.Count > 1) { r.Why = $"Đoạn tìm xuất hiện {loc.Count} lần, không xác định được chỗ cần sửa."; continue; }
            spans.Add((loc[0].Start, loc[0].End, edit.Replace, r));
        }

        spans.Sort((a, b) => a.Start.CompareTo(b.Start));
        var good = new List<(int Start, int End, string Replace, PatchResult Result)>();
        int lastEnd = -1;
        foreach (var sp in spans)
        {
            if (sp.Start < lastEnd) { sp.Result.Why = "Chồng lấn với một thay đổi khác."; continue; }
            lastEnd = sp.End;
            sp.Result.Ok = true;
            good.Add(sp);
        }

        var output = text;
        int changed = 0;
        for (int i = good.Count - 1; i >= 0; i--)
        {
            var g = good[i];
            output = output[..g.Start] + g.Replace + output[g.End..];
            changed += Math.Max(g.End - g.Start, g.Replace.Length);
        }
        return new PatchOutcome { Text = output, Results = results, Applied = good.Count, Changed = changed };
    }

    // ------------------------------------------------------------------ đọc JSON

    private static JsonNode? ParseJson(string raw)
    {
        try { return JsonNode.Parse(raw); } catch { /* thử cách khác */ }

        var fenced = Regex.Match(raw, @"```(?:json)?\s*([\s\S]*?)```", RegexOptions.IgnoreCase);
        if (fenced.Success)
        {
            try { return JsonNode.Parse(fenced.Groups[1].Value); } catch { }
        }

        int a = raw.IndexOf('{'), b = raw.LastIndexOf('}');
        if (a > -1 && b > a)
        {
            try { return JsonNode.Parse(raw[a..(b + 1)]); } catch { }
        }
        return null;
    }

    private static string? AsString(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>Đọc câu trả lời của model. False khi không có danh sách "edits" hợp lệ.</summary>
    public static bool TryParse(string raw, out string reply, out List<PatchEdit> edits)
    {
        reply = "";
        edits = new List<PatchEdit>();
        if (ParseJson(raw) is not JsonObject obj || obj["edits"] is not JsonArray array) return false;

        reply = AsString(obj["reply"]) ?? "";
        foreach (var element in array)
        {
            edits.Add(element is JsonObject o
                ? new PatchEdit(AsString(o["find"]), AsString(o["replace"]), AsString(o["reason"]))
                : new PatchEdit(null, null, null));
        }
        return true;
    }
}
