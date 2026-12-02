using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// 一列劇本資料（已解析位置、演出，並把「參數」欄拆成 key=value）。
/// 指令類別從這裡讀資料；格式錯誤透過 Error / Warning 回報到載入報告，附檔名與列號。
///
/// 參數欄寫法：key=value;key=value   例如  dur=0.5;wait=0
/// 只寫 key 代表 true，例如  keep
/// </summary>
public sealed class StoryRow
{
    private static readonly char[] PairSeparators = { ';', '；' };      // 中文輸入法常打出全形分號
    private static readonly char[] ValueSeparators = { '=', '＝' };

    private readonly StoryLoadReport _report;
    private readonly Dictionary<string, string> _params = new(StringComparer.OrdinalIgnoreCase);

    public string Source { get; }
    public int RowNumber { get; }
    public string Type { get; }
    public string Character { get; }
    public string Content { get; }
    public CharacterSpritePosition Position { get; }
    public DialogueEffect Effect { get; }
    public string EffectRaw { get; }

    public StoryRow(StoryLoadReport report, string source, int rowNumber, string type,
                    string character, string positionRaw, string content,
                    string effectRaw, string paramsRaw)
    {
        _report = report;
        Source = source;
        RowNumber = rowNumber;
        Type = type;
        Character = character;
        Content = content;

        // 以下會呼叫 Warning，必須在 Source / RowNumber 設定完之後
        Position = ParsePosition(positionRaw);
        EffectRaw = effectRaw;
        Effect = type == "#" ? ParseEffect(effectRaw) : DialogueEffect.None;
        ParseParams(paramsRaw);
    }

    #region 回報
    public void Error(string message) => _report.Error(Source, RowNumber, message);
    public void Warning(string message) => _report.Warning(Source, RowNumber, message);
    #endregion

    #region 參數存取
    public bool Has(string key) => _params.ContainsKey(key);

    public string Text(string key, string fallback = "")
        => _params.TryGetValue(key, out string v) ? v : fallback;

    public float Float(string key, float fallback)
    {
        if (!_params.TryGetValue(key, out string v)) return fallback;

        if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && f >= 0f)
            return f;

        Warning($"參數 {key}='{v}' 不是有效的秒數，改用預設值 {fallback}");
        return fallback;
    }

    public bool Bool(string key, bool fallback)
    {
        if (!_params.TryGetValue(key, out string v)) return fallback;

        switch (v.ToLowerInvariant())
        {
            case "true": case "1": case "yes": case "y": return true;
            case "false": case "0": case "no": case "n": return false;
            default:
                Warning($"參數 {key}='{v}' 不是 true / false，改用預設值 {fallback}");
                return fallback;
        }
    }

    /// <summary>參數 size=large / normal。沒寫回傳 null（沿用角色目前大小）。</summary>
    public CharacterSpriteSize? Size()
    {
        if (!_params.TryGetValue("size", out string v)) return null;

        switch (v.ToLowerInvariant())
        {
            case "large": case "大": case "放大": return CharacterSpriteSize.Large;
            case "normal": case "一般": case "普通": return CharacterSpriteSize.Normal;
            default:
                Warning($"無法辨識的大小 '{v}'（可用 large / normal），沿用目前大小");
                return null;
        }
    }

    /// <summary>參數 anim=fade|slideleft|slideright。沒寫回傳 Fade。相容舊寫法：演出欄直接寫 SlideLeft。</summary>
    public CharacterTransition Transition()
    {
        string v = Has("anim") ? Text("anim") : EffectRaw;
        if (string.IsNullOrEmpty(v)) return CharacterTransition.Fade;

        switch (v.ToLowerInvariant())
        {
            case "fade": return CharacterTransition.Fade;
            case "slideleft": return CharacterTransition.SlideLeft;
            case "slideright": return CharacterTransition.SlideRight;
            case "slidedown": return CharacterTransition.SlideDown;
            default:
                Warning($"無法辨識的轉場 '{v}'（可用 fade / slideleft / slideright / slidedown），改用 fade");
                return CharacterTransition.Fade;
        }
    }

    /// <summary>檢查參數有沒有打錯字：不在 known 清單內的 key 會給警告。</summary>
    public void CheckKeys(params string[] known)
    {
        foreach (string key in _params.Keys)
        {
            if (Array.Exists(known, k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase))) continue;

            string allowed = known.Length == 0 ? "此指令沒有參數" : "可用：" + string.Join(", ", known);
            Warning($"未知的參數 '{key}'（{allowed}）");
        }
    }
    #endregion

    #region 解析
    private CharacterSpritePosition ParsePosition(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return CharacterSpritePosition.None;

        switch (raw.ToLowerInvariant())
        {
            case "left": case "左": return CharacterSpritePosition.Left;
            case "right": case "右": return CharacterSpritePosition.Right;
            case "center": case "centre": case "middle": case "中": case "中間": return CharacterSpritePosition.Center;
            case "none": return CharacterSpritePosition.None;
            default:
                Warning($"無法辨識的位置 '{raw}'（可用 left / center / right），視為未指定");
                return CharacterSpritePosition.None;
        }
    }

    private DialogueEffect ParseEffect(string raw)
    {
        if (string.IsNullOrEmpty(raw) || raw.Equals("None", StringComparison.OrdinalIgnoreCase))
            return DialogueEffect.None;
        if (raw.Equals("Think", StringComparison.OrdinalIgnoreCase)) return DialogueEffect.Think;
        if (raw.Equals("Mask", StringComparison.OrdinalIgnoreCase)) return DialogueEffect.Mask;

        Warning($"無法辨識的演出 '{raw}'（可用 Think / Mask），視為無演出");
        return DialogueEffect.None;
    }

    private void ParseParams(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;

        foreach (string part in raw.Split(PairSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            string item = part.Trim();
            if (item.Length == 0) continue;

            int eq = item.IndexOfAny(ValueSeparators);
            string key = (eq < 0 ? item : item.Substring(0, eq)).Trim();
            string value = eq < 0 ? "true" : item.Substring(eq + 1).Trim();

            if (key.Length == 0)
            {
                Warning($"參數 '{item}' 缺少名稱");
                continue;
            }
            _params[key] = value;
        }
    }
    #endregion
}
