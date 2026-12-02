using UnityEngine;

/// <summary>
/// 一張劇情立繪，連同「怎麼擺」的版面資料。
/// 由 CharacterProfileSO.GetStoryPortrait() 產生，經 ISpriteService 交給舞台。
/// </summary>
public sealed class StoryPortrait
{
    /// <summary>尚未標註眼睛位置時的預設值（用來偵測「忘了標註」）。</summary>
    public static readonly Vector2 DefaultEyeAnchor = new Vector2(0.5f, 0.75f);

    public readonly Sprite sprite;

    /// <summary>眼睛中心在 sprite 矩形內的位置，0~1，原點在左下。</summary>
    public readonly Vector2 eyeAnchor;

    /// <summary>臉部大小校正。1 = 舞台標準臉大小。</summary>
    public readonly float baseScale;

    public StoryPortrait(Sprite sprite, Vector2 eyeAnchor, float baseScale)
    {
        this.sprite = sprite;
        this.eyeAnchor = eyeAnchor;
        this.baseScale = baseScale;
    }

    /// <summary>眼睛位置與縮放都還是預設值，通常代表美術或企劃還沒標註。</summary>
    public bool IsLayoutUnset
        => eyeAnchor == DefaultEyeAnchor && Mathf.Approximately(baseScale, 1f);
}

/// <summary>
/// 標在 Vector2 欄位上，讓 Inspector 顯示立繪預覽與十字準心，點擊圖片就能設定眼睛位置。
/// spriteField 是同一個物件上「要預覽的 Sprite 欄位名稱」。
/// 繪製程式在 Editor/EyeAnchorDrawer.cs。
/// </summary>
public class EyeAnchorAttribute : PropertyAttribute
{
    public readonly string spriteField;

    public EyeAnchorAttribute(string spriteField)
    {
        this.spriteField = spriteField;
    }
}
