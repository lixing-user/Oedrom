#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools ▸ Story ▸ Validate All Chapters
/// 一次檢查專案內所有 StoryChapterConfig 的對話 CSV，不用播到那一列才發現問題：
/// 格式錯誤、未知指令、找不到的角色 / 背景 / CG。
/// 訊息都附檔名與 Excel 列號；點 Console 訊息會 Ping 到對應的 Config 資產。
///
/// 這個檔案請放在 Editor 資料夾內。若專案使用 asmdef，Editor 組件需要參照執行階段組件。
/// </summary>
public static class StoryScriptMenu
{
    [MenuItem("Tools/Story/Validate All Chapters")]
    public static void ValidateAllChapters()
    {
        string[] guids = AssetDatabase.FindAssets("t:StoryChapterConfig");
        var loader = new DialogueService();
        int errors = 0, warnings = 0, checkedCount = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var config = AssetDatabase.LoadAssetAtPath<StoryChapterConfig>(path);
            if (config == null) continue;
            checkedCount++;

            var sprites = new StorySpriteService();
            sprites.LoadFromConfig(config);

            var audio = new StoryAudio();
            audio.LoadTables(config);

            StoryScript script = loader.Load(config.dialogueFile);
            StoryScriptValidator.Validate(script, sprites, audio);

            script.Report.LogToConsole(config);
            errors += script.Report.ErrorCount;
            warnings += script.Report.WarningCount;

            if (script.Report.Items.Count == 0)
                Debug.Log($"[Story] {config.name}：沒有問題（{script.Commands.Count} 個指令）", config);
        }

        string summary = $"檢查了 {checkedCount} 個章節：{errors} 個錯誤、{warnings} 個警告。\n詳細內容請看 Console。";
        Debug.Log($"[Story] {summary}");
        EditorUtility.DisplayDialog("Story Validation", summary, "OK");
    }
}
#endif
