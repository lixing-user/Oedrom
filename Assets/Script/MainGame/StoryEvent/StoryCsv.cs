using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 解析後的 CSV：用「表頭名稱」找欄位，不看位置，所以日後加欄、調整欄位順序都不會弄壞舊檔。
/// 支援雙引號欄位（內含逗號、換行、"" 跳脫）、UTF-8 BOM、CRLF / LF。
/// </summary>
public sealed class CsvTable
{
    private readonly Dictionary<string, int> _columns = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<CsvRow> _rows = new();

    public string Source { get; }

    /// <summary>資料列（不含表頭，且已略過全空白的列）。</summary>
    public IReadOnlyList<CsvRow> Rows => _rows;

    private CsvTable(string source) { Source = source; }

    /// <summary>依序嘗試多個欄位名稱（別名），回傳第一個找到的欄位索引，找不到回傳 -1。</summary>
    public int IndexOf(params string[] names)
    {
        foreach (string name in names)
            if (_columns.TryGetValue(name, out int index)) return index;
        return -1;
    }

    public static CsvTable Parse(string text, string source, StoryLoadReport report)
    {
        var table = new CsvTable(source);
        List<List<string>> records = ReadRecords(text ?? string.Empty, out bool unterminatedQuote);

        if (unterminatedQuote)
            report.Error(source, 0, "有雙引號沒有成對，後面的內容可能被併進同一格，請檢查 \" 符號");

        if (records.Count == 0)
        {
            report.Error(source, 0, "檔案是空的");
            return table;
        }

        List<string> header = records[0];
        for (int c = 0; c < header.Count; c++)
        {
            string name = header[c].Trim();
            if (name.Length > 0) table._columns.TryAdd(name, c);
        }

        for (int i = 1; i < records.Count; i++)
        {
            List<string> cells = records[i];
            if (IsBlank(cells)) continue;                    // 略過空白列，但列號照算
            table._rows.Add(new CsvRow(i + 1, cells.ToArray())); // 表頭是第 1 列，與 Excel 一致
        }

        return table;
    }

    private static bool IsBlank(List<string> cells)
    {
        foreach (string cell in cells)
            if (cell.Trim().Length > 0) return false;
        return true;
    }

    private static List<List<string>> ReadRecords(string text, out bool unterminatedQuote)
    {
        var records = new List<List<string>>();
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        int i = (text.Length > 0 && text[0] == '\uFEFF') ? 1 : 0; // 跳過 BOM

        void EndRecord()
        {
            fields.Add(sb.ToString());
            sb.Clear();
            records.Add(fields);
            fields = new List<string>();
        }

        for (; i < text.Length; i++)
        {
            char c = text[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; } // "" → "
                    else inQuotes = false;
                }
                else sb.Append(c);
                continue;
            }

            switch (c)
            {
                case '"':
                    // 只有欄位開頭的引號才算引號欄位，欄位中間的引號當一般字元
                    if (sb.Length == 0) inQuotes = true; else sb.Append(c);
                    break;
                case ',':
                    fields.Add(sb.ToString());
                    sb.Clear();
                    break;
                case '\r':
                    if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                    EndRecord();
                    break;
                case '\n':
                    EndRecord();
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        unterminatedQuote = inQuotes;
        if (sb.Length > 0 || fields.Count > 0) EndRecord(); // 檔案結尾沒有換行時，補上最後一筆
        return records;
    }
}

public sealed class CsvRow
{
    // 只修剪半形空白與換行；保留全形空白（　），避免吃掉段首縮排
    private static readonly char[] Whitespace = { ' ', '\t', '\r', '\n' };

    private readonly string[] _cells;

    /// <summary>Excel 的列號（表頭為第 1 列）。</summary>
    public int RowNumber { get; }

    public CsvRow(int rowNumber, string[] cells)
    {
        RowNumber = rowNumber;
        _cells = cells;
    }

    /// <summary>取得指定欄的內容；欄位不存在（-1 或超出範圍）時回傳空字串。</summary>
    public string this[int column]
        => column >= 0 && column < _cells.Length ? _cells[column].Trim(Whitespace) : string.Empty;
}
