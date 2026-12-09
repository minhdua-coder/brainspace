using System.Text.RegularExpressions;

namespace AzureFoundryChat.Services;

public enum DiffKind { Same, Add, Del }

/// <summary>Một đoạn trong dòng; Mark = true khi là phần khác biệt (đánh dấu từng từ).</summary>
public readonly record struct DiffPart(string Text, bool Mark);

public sealed record DiffLine(string Text, DiffKind Kind, IReadOnlyList<DiffPart>? Parts);

public sealed class DiffResult
{
    /// <summary>Các dòng của bản gốc (dòng bị xóa / đã đổi có Kind = Del).</summary>
    public List<DiffLine> Left { get; } = new();

    /// <summary>Các dòng của bản chỉnh sửa (dòng thêm / đã đổi có Kind = Add).</summary>
    public List<DiffLine> Right { get; } = new();

    /// <summary>Chỉ số dòng (của bản chỉnh sửa) mà ngay phía trên nó có dòng bị xóa hẳn; Right.Count = xóa ở cuối.</summary>
    public HashSet<int> GapBefore { get; } = new();

    public int Added { get; set; }
    public int Removed { get; set; }
}

/// <summary>So sánh hai đoạn văn bản theo dòng (LCS) và theo từ trong các dòng bị đổi.</summary>
public static class TextDiff
{
    private enum Op { Eq, Del, Add }
    private enum RowType { Eq, Chg, Del, Add }

    private sealed class Side
    {
        public Side(string text) => Text = text;
        public string Text { get; }
        public List<DiffPart>? Parts { get; set; }
    }

    private sealed class Row
    {
        public RowType Type { get; init; }
        public Side? L { get; set; }
        public Side? R { get; set; }
    }

    private static readonly Regex TokenRegex = new(@"\s+|[\p{L}\p{N}_]+|[^\s\p{L}\p{N}_]", RegexOptions.Compiled);

    public static List<string> SplitLines(string text) => text.Length == 0 ? new List<string>() : text.Split('\n').ToList();

    public static DiffResult Compute(string original, string revised)
    {
        var rows = BuildRows(LineDiff(SplitLines(original), SplitLines(revised)));
        var result = new DiffResult();
        foreach (var row in rows)
        {
            if (row.L != null)
            {
                var kind = row.Type == RowType.Eq ? DiffKind.Same : DiffKind.Del;
                result.Left.Add(new DiffLine(row.L.Text, kind, row.L.Parts));
                if (kind == DiffKind.Del) result.Removed++;
            }
            if (row.R != null)
            {
                var kind = row.Type == RowType.Eq ? DiffKind.Same : DiffKind.Add;
                result.Right.Add(new DiffLine(row.R.Text, kind, row.R.Parts));
                if (kind == DiffKind.Add) result.Added++;
            }
            else if (row.Type == RowType.Del)
            {
                result.GapBefore.Add(result.Right.Count);
            }
        }
        return result;
    }

    // ------------------------------------------------------------------ LCS

    private static List<(Op Op, string Value)> SeqDiff(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        int n = a.Count, m = b.Count;
        var output = new List<(Op, string)>();
        if (n == 0 && m == 0) return output;

        if ((long)n * m > 6_000_000)   // quá lớn cho DP: coi như xóa hết rồi thêm hết
        {
            foreach (var s in a) output.Add((Op.Del, s));
            foreach (var s in b) output.Add((Op.Add, s));
            return output;
        }

        int w = m + 1;
        var dp = new int[(n + 1) * w];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
                dp[i * w + j] = a[i] == b[j]
                    ? dp[(i + 1) * w + j + 1] + 1
                    : Math.Max(dp[(i + 1) * w + j], dp[i * w + j + 1]);

        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (a[x] == b[y]) { output.Add((Op.Eq, a[x])); x++; y++; }
            else if (dp[(x + 1) * w + y] >= dp[x * w + y + 1]) output.Add((Op.Del, a[x++]));
            else output.Add((Op.Add, b[y++]));
        }
        while (x < n) output.Add((Op.Del, a[x++]));
        while (y < m) output.Add((Op.Add, b[y++]));
        return output;
    }

    /// <summary>Cắt phần đầu / cuối giống nhau trước khi chạy LCS để nhanh hơn.</summary>
    private static List<(Op Op, string Value)> LineDiff(List<string> a, List<string> b)
    {
        int s = 0;
        while (s < a.Count && s < b.Count && a[s] == b[s]) s++;
        int ea = a.Count, eb = b.Count;
        while (ea > s && eb > s && a[ea - 1] == b[eb - 1]) { ea--; eb--; }

        var output = new List<(Op, string)>();
        for (int k = 0; k < s; k++) output.Add((Op.Eq, a[k]));
        output.AddRange(SeqDiff(a.GetRange(s, ea - s), b.GetRange(s, eb - s)));
        for (int k = ea; k < a.Count; k++) output.Add((Op.Eq, a[k]));
        return output;
    }

    // ------------------------------------------------------------------ theo từ

    private static List<string> Tokenize(string s) => TokenRegex.Matches(s).Select(m => m.Value).ToList();

    private static List<DiffPart> MergeParts(List<(string Text, bool Mark)> parts)
    {
        var merged = new List<DiffPart>();
        foreach (var (text, mark) in parts)
        {
            if (merged.Count > 0 && merged[^1].Mark == mark)
                merged[^1] = new DiffPart(merged[^1].Text + text, mark);
            else
                merged.Add(new DiffPart(text, mark));
        }
        return merged;
    }

    private static (List<DiffPart> L, List<DiffPart> R)? InlineDiff(string x, string y)
    {
        var tx = Tokenize(x);
        var ty = Tokenize(y);
        if ((long)tx.Count * ty.Count > 250_000) return null;

        int equal = 0;
        var left = new List<(string, bool)>();
        var right = new List<(string, bool)>();
        foreach (var (op, value) in SeqDiff(tx, ty))
        {
            switch (op)
            {
                case Op.Eq: equal += value.Trim().Length; left.Add((value, false)); right.Add((value, false)); break;
                case Op.Del: left.Add((value, true)); break;
                default: right.Add((value, true)); break;
            }
        }

        int baseLen = Math.Max(x.Trim().Length, y.Trim().Length);
        if (baseLen == 0) baseLen = 1;
        if ((double)equal / baseLen < 0.35) return null;   // quá khác nhau: không đánh dấu từng từ

        return (MergeParts(left), MergeParts(right));
    }

    private static List<Row> BuildRows(List<(Op Op, string Value)> ops)
    {
        var rows = new List<Row>();
        var dels = new List<string>();
        var adds = new List<string>();

        void Flush()
        {
            int k = Math.Max(dels.Count, adds.Count);
            for (int i = 0; i < k; i++)
            {
                bool hasDel = i < dels.Count, hasAdd = i < adds.Count;
                var row = new Row { Type = hasDel && hasAdd ? RowType.Chg : hasDel ? RowType.Del : RowType.Add };
                if (hasDel) row.L = new Side(dels[i]);
                if (hasAdd) row.R = new Side(adds[i]);
                if (row.Type == RowType.Chg && InlineDiff(row.L!.Text, row.R!.Text) is { } inline)
                {
                    row.L.Parts = inline.L;
                    row.R.Parts = inline.R;
                }
                rows.Add(row);
            }
            dels.Clear();
            adds.Clear();
        }

        foreach (var (op, value) in ops)
        {
            if (op == Op.Eq) { Flush(); rows.Add(new Row { Type = RowType.Eq, L = new Side(value), R = new Side(value) }); }
            else if (op == Op.Del) dels.Add(value);
            else adds.Add(value);
        }
        Flush();
        return rows;
    }
}
