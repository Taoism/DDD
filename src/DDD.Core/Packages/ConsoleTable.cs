using System.Globalization;

namespace DDD.Core.Packages;

/// <summary>
/// Reads the fixed-width tables winget prints (a header line, a line of dashes, then rows).
/// Columns are cut where the header's words start, counted in screen cells, so wide
/// (East Asian) characters in a name don't shift the columns after it.
/// </summary>
public static class ConsoleTable
{
    public sealed record Table(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows);

    public static List<Table> Parse(string text)
    {
        // progress spinners rewrite the line with \r: keep what was written last
        var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => l[(l.LastIndexOf('\r') + 1)..].TrimEnd()).ToList();
        var tables = new List<Table>();
        for (int i = 1; i < lines.Count; i++)
        {
            if (!IsRule(lines[i]) || lines[i - 1].Length == 0)
                continue;
            var cells = ToCells(lines[i - 1]);
            var starts = new List<int>();
            for (int c = 0; c < cells.Count; c++)
            {
                if (cells[c] != " " && (c == 0 || cells[c - 1] == " "))
                    starts.Add(c);
            }
            var rowCells = new List<List<string>>();
            int r = i + 1;
            for (; r < lines.Count; r++)
            {
                string line = lines[r];
                if (line.Length == 0 || (r + 1 < lines.Count && IsRule(lines[r + 1])))
                    break;
                var row = ToCells(line);
                if (!IsRow(row, starts))
                    break; // a summary such as "5 upgrades available."
                rowCells.Add(row);
            }
            // a header of two words ("Pin type"): a value runs on over the second word's start
            starts = starts.Where((s, k) => k == 0 || !rowCells.Any(row => Inside(row, s))).ToList();
            var headers = Cut(cells, starts);
            var rows = rowCells.Select(row => (IReadOnlyList<string>)Cut(row, starts)).ToList();
            tables.Add(new Table(headers, rows));
            i = r;
        }
        return tables;
    }

    /// <summary>A real row has a value starting exactly where the second column starts.</summary>
    private static bool IsRow(List<string> cells, List<int> starts) =>
        starts.Count < 2 || (cells.Count > starts[1] && cells[starts[1] - 1] == " " && cells[starts[1]] is not (" " or ""));

    /// <summary>Cell <paramref name="at"/> continues a value: it and the cell before it are both filled.</summary>
    private static bool Inside(List<string> cells, int at) =>
        at > 0 && at < cells.Count && cells[at] != " " && cells[at - 1] != " ";

    private static bool IsRule(string line) => line.Length >= 10 && line.All(c => c is '-' or '─');

    /// <summary>The line as screen cells: a wide character fills its cell and leaves the next one empty ("").</summary>
    private static List<string> ToCells(string line)
    {
        var cells = new List<string>(line.Length + 8);
        var e = StringInfo.GetTextElementEnumerator(line);
        while (e.MoveNext())
        {
            string element = e.GetTextElement();
            cells.Add(element);
            if (IsWide(element))
                cells.Add("");
        }
        return cells;
    }

    private static List<string> Cut(List<string> cells, List<int> starts)
    {
        var values = new List<string>(starts.Count);
        for (int k = 0; k < starts.Count; k++)
        {
            int from = starts[k];
            int to = k + 1 < starts.Count ? starts[k + 1] : cells.Count;
            values.Add(from >= cells.Count ? "" : string.Concat(cells.Skip(from).Take(Math.Min(to, cells.Count) - from)).Trim());
        }
        return values;
    }

    internal static bool IsWide(string element)
    {
        int cp = char.ConvertToUtf32(element, 0);
        return cp is >= 0x1100 and <= 0x115F
            or >= 0x2E80 and <= 0x303E
            or >= 0x3041 and <= 0x33FF
            or >= 0x3400 and <= 0x4DBF
            or >= 0x4E00 and <= 0x9FFF
            or >= 0xA000 and <= 0xA4CF
            or >= 0xAC00 and <= 0xD7A3
            or >= 0xF900 and <= 0xFAFF
            or >= 0xFE30 and <= 0xFE4F
            or >= 0xFF00 and <= 0xFF60
            or >= 0xFFE0 and <= 0xFFE6
            or >= 0x1F300 and <= 0x1FAFF
            or >= 0x20000 and <= 0x3FFFD;
    }
}
