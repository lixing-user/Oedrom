using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;


/// <summary>載入完成的劇本：依列順序排列的指令清單，加上載入過程中的問題報告。</summary>
public sealed class StoryScript
{
    public string Source { get; }
    public IReadOnlyList<StoryCommand> Commands { get; }
    public StoryLoadReport Report { get; }

    public StoryScript(string source, IReadOnlyList<StoryCommand> commands, StoryLoadReport report)
    {
        Source = source;
        Commands = commands;
        Report = report;
    }
}


// Provider , 解析 CSV 和提供對話資料
public interface IDialogueService
{
    StoryScript Load(TextAsset csv);
    StoryScript Parse(string text, string sourceName);
}


public class DialogueService : IDialogueService
{
    private static readonly Dictionary<string, Func<StoryRow, StoryCommand>> Factories =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["#"] = SayCommand.Create,
            ["BG"] = BackgroundCommand.Create,
            ["CG"] = CgCommand.Create,
            ["ENTER"] = EnterCommand.Create,
            ["LEAVE"] = LeaveCommand.Create,
            ["SHAKE"] = ShakeCommand.Create,
            ["END"] = EndCommand.Create,
        };

    /// <summary>註冊新指令（例如 SE、ANIM、CAMERA）。同名會覆蓋。</summary>
    public static void Register(string type, Func<StoryRow, StoryCommand> factory)
        => Factories[type] = factory;

    public StoryScript Load(TextAsset csv)
    {
        if (csv == null)
        {
            var report = new StoryLoadReport();
            report.Error("(未指定)", 0, "StoryChapterConfig 沒有指定對話 CSV");
            return new StoryScript("(未指定)", new List<StoryCommand>(), report);
        }
        return Parse(csv.text, csv.name);
    }

    public StoryScript Parse(string text, string source)
    {
        var report = new StoryLoadReport();
        var commands = new List<StoryCommand>();
        CsvTable table = CsvTable.Parse(text, source, report);

        int cType = table.IndexOf("類型", "type");
        if (cType < 0)
        {
            report.Error(source, 1, "表頭找不到「類型」欄，無法解析這份檔案");
            return new StoryScript(source, commands, report);
        }

        int cChar = table.IndexOf("人物", "角色", "character");
        int cPos = table.IndexOf("位置", "position");
        int cContent = table.IndexOf("內容", "content");
        int cEffect = table.IndexOf("演出", "effect");
        if (cEffect < 0) cEffect = table.IndexOf("差分");   // 舊檔：差分欄放的是 Think / Mask
        int cParams = table.IndexOf("參數", "params");
        int cId = table.IndexOf("ID");
        int cNext = table.IndexOf("跳轉", "next");

        var legacyMarkerRows = new List<int>();
        bool idWarned = false, jumpWarned = false;
        int order = 0;   // 第幾筆資料列（0 起算），對應舊格式 ID 的編法

        foreach (CsvRow r in table.Rows)
        {
            string type = r[cType];
            string character = r[cChar];
            string content = r[cContent];
            string positionRaw = r[cPos];
            string effectRaw = r[cEffect];
            string paramsRaw = r[cParams];

            // ---- 舊格式相容檢查：ID / 跳轉不再使用，若與列順序不一致就提醒一次 ----
            if (cId >= 0 && !idWarned && int.TryParse(r[cId], out int id) && id != order)
            {
                idWarned = true;
                report.Warning(source, r.RowNumber,
                    $"ID({id}) 與列順序({order}) 不一致。新格式依列順序播放，ID 與跳轉欄會被忽略。");
            }
            if (cId >= 0 && cNext >= 0 && !jumpWarned
                && !type.Equals("END", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(r[cId], out int thisId) && int.TryParse(r[cNext], out int next)
                && next != thisId + 1)
            {
                jumpWarned = true;
                report.Warning(source, r.RowNumber, "跳轉不是下一列。新格式不支援用編號跳轉，這個欄位會被忽略。");
            }

            // ---- 沒有任何有意義的內容（例如只剩 ID）：略過，但仍算一筆資料列 ----
            if (type.Length == 0 && character.Length == 0 && content.Length == 0
                && positionRaw.Length == 0 && effectRaw.Length == 0 && paramsRaw.Length == 0)
            {
                order++;
                continue;
            }

            // ---- 類型空白 ----
            if (type.Length == 0)
            {
                if (content.Length > 0)
                {
                    report.Warning(source, r.RowNumber, "類型空白，已當作旁白 # 處理，請補上類型");
                    type = "#";
                }
                else
                {
                    report.Error(source, r.RowNumber, "類型空白，而且沒有內容可以推測，這一列已略過");
                    order++;
                    continue;
                }
            }

            // ---- 舊式 [Enter] / [Leave] ----
            if (type == "#" && content.Equals("[Enter]", StringComparison.OrdinalIgnoreCase))
            {
                legacyMarkerRows.Add(r.RowNumber);
                type = "ENTER";
                content = string.Empty;
            }
            else if (type == "#" && content.Equals("[Leave]", StringComparison.OrdinalIgnoreCase))
            {
                legacyMarkerRows.Add(r.RowNumber);
                type = "LEAVE";
                content = string.Empty;
            }

            order++;

            if (!Factories.TryGetValue(type, out Func<StoryRow, StoryCommand> factory))
            {
                report.Error(source, r.RowNumber,
                    $"未知的指令類型 '{type}'（可用：{string.Join(", ", Factories.Keys)}），這一列已略過");
                continue;
            }

            var row = new StoryRow(report, source, r.RowNumber, type, character,
                                   positionRaw, content, effectRaw, paramsRaw);

            StoryCommand command = factory(row);
            if (command == null) continue;   // 工廠已經回報原因

            command.Source = source;
            command.Row = r.RowNumber;
            commands.Add(command);
        }

        if (legacyMarkerRows.Count > 0)
        {
            report.Warning(source, 0,
                $"有 {legacyMarkerRows.Count} 列使用舊式 [Enter]/[Leave]（列 {string.Join(", ", legacyMarkerRows)}），" +
                "已自動轉成 ENTER / LEAVE。建議直接把類型欄改成 ENTER / LEAVE，內容欄清空。");
        }

        return new StoryScript(source, commands, report);
    }
}
