using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class CameraHintLocalization
{
    private readonly Dictionary<string, string> _texts = new()
    {
        // 視角名稱
        ["mode_default"] = "預設視角",
        ["mode_topview"] = "俯視角",
        ["mode_freelook"] = "自由視角",
        ["mode_focus"] = "聚焦視角",
        ["mode_focus_enemy"] = "聚焦敵人視角",

        // 操作片段
        ["act_free"] = "Space/WASD: 自由",
        ["act_topview"] = "T: 俯視",
        ["act_focus"] = "右鍵/F: 聚焦",
        ["act_back"] = "Esc: 返回預設視角",
        ["act_back_or_t"] = "Esc 或 T: 返回預設視角",
        ["act_rotate"] = "Q/E: 旋轉",
        ["act_zoom"] = "滾輪: 縮放",
    };

    public string GetText(string key)
       => _texts.TryGetValue(key, out var v) ? v : key;

    /// <summary>組出 "[視角名]\n操作1 | 操作2 | ..."，null 的片段會被略過</summary>
    public string BuildHint(string modeKey, params string[] actionKeys)
    {
        var actions = actionKeys
            .Where(k => !string.IsNullOrEmpty(k))
            .Select(GetText);
        return $"[{GetText(modeKey)}]\n{string.Join(" | ", actions)}";
    }
}
