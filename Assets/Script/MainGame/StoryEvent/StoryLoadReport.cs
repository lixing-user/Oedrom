using System.Collections.Generic;
using UnityEngine;

public enum StoryDiagnosticSeverity { Warning, Error }

/// <summary>一則載入／驗證訊息。Row 是 Excel 列號，0 代表整份檔案。</summary>
public sealed class StoryDiagnostic
{
    public StoryDiagnosticSeverity Severity { get; }
    public string Source { get; }
    public int Row { get; }
    public string Message { get; }

    public StoryDiagnostic(StoryDiagnosticSeverity severity, string source, int row, string message)
    {
        Severity = severity;
        Source = source;
        Row = row;
        Message = message;
    }

    public override string ToString()
        => Row > 0 ? $"[Story] {Source}（第 {Row} 列）：{Message}" : $"[Story] {Source}：{Message}";
}

/// <summary>
/// 收集一份劇本載入與驗證過程的所有問題。
/// 有問題的列會被略過並記錄在這裡，不會再讓劇情卡住或整份載入中斷。
/// </summary>
public sealed class StoryLoadReport
{
    private readonly List<StoryDiagnostic> _items = new();

    public IReadOnlyList<StoryDiagnostic> Items => _items;
    public int ErrorCount { get; private set; }
    public int WarningCount { get; private set; }

    public void Error(string source, int row, string message)
    {
        _items.Add(new StoryDiagnostic(StoryDiagnosticSeverity.Error, source, row, message));
        ErrorCount++;
    }

    public void Warning(string source, int row, string message)
    {
        _items.Add(new StoryDiagnostic(StoryDiagnosticSeverity.Warning, source, row, message));
        WarningCount++;
    }

    public void LogToConsole(UnityEngine.Object context = null)
    {
        foreach (StoryDiagnostic d in _items)
        {
            if (d.Severity == StoryDiagnosticSeverity.Error) Debug.LogError(d.ToString(), context);
            else Debug.LogWarning(d.ToString(), context);
        }
    }
}
