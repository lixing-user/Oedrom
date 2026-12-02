using System.Collections.Generic;
using UnityEngine;
using Zenject;

public class StoryStage
{
    private static readonly CharacterSpritePosition[] AllSlots =
    {
        CharacterSpritePosition.Left,
        CharacterSpritePosition.Center,
        CharacterSpritePosition.Right
    };

    [Inject] private readonly IStoryStageView _view;
    [Inject] private readonly ISpriteService _sprites;

    private readonly Dictionary<CharacterSpritePosition, CharacterSlotState> _slots = new();

    #region 整體
    /// <summary>換章時呼叫：清立繪、關 CG、特效復原、清掉殘留文字，並設定初始背景。</summary>
    public void Reset(string initialBackground)
    {
        ClearAllCharacters();
        _view.HideCG(0f);
        _view.SetDialogueEffect(DialogueEffect.None, CharacterSpritePosition.None);
        _view.SetDialogue(string.Empty, string.Empty, 0f);
        SetBackground(initialBackground);
    }
    #endregion

    #region 對話框與特效
    /// <param name="charsPerSecond">打字速度（字／秒），0 以下 = 一次顯示完。</param>
    public void Say(string speakerName, string content, float charsPerSecond) => _view.SetDialogue(speakerName, content, charsPerSecond);

    /// <summary>目前這句還在逐字顯示中。</summary>
    public bool IsTyping => _view.IsDialogueTyping;

    /// <summary>把目前這句立刻顯示完。</summary>
    public void CompleteText() => _view.CompleteDialogue();

    public void SetEffect(DialogueEffect effect, CharacterSpritePosition activePosition)
        => _view.SetDialogueEffect(effect, activePosition);

    public void ShakeScreen(float duration, float strength)
        => _view.ShakeScreen(duration, strength);
    #endregion

    #region 背景與 CG
    public void SetBackground(string backgroundName)
    {
        if (string.IsNullOrEmpty(backgroundName))
        {
            _view.SetBackground(null);
            return;
        }

        Sprite sprite = _sprites.GetBackgroundSprite(backgroundName);
        if (sprite == null)
            Debug.LogWarning($"[Stage] 找不到初始背景: {backgroundName}");
        _view.SetBackground(sprite);
    }

    public void ChangeBackground(string backgroundName, float fadeTime)
    {
        Sprite sprite = string.IsNullOrEmpty(backgroundName) ? null : _sprites.GetBackgroundSprite(backgroundName);
        if (sprite == null)
        {
            Debug.LogWarning($"[Stage] 找不到背景: {backgroundName}");
            return;
        }
        _view.ChangeBackground(sprite, fadeTime);
    }

    public void ShowCG(string cgName, float fadeTime)
    {
        Sprite sprite = _sprites.GetCGSprite(cgName);
        if (sprite == null)
        {
            Debug.LogWarning($"[Stage] 找不到 CG: {cgName}");
            return;
        }
        _view.ShowCG(sprite, fadeTime);
    }

    public void HideCG(float fadeTime) => _view.HideCG(fadeTime);
    #endregion

    #region 角色
    public CharacterSpritePosition? FindCharacter(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;

        foreach (var kv in _slots)
            if (kv.Value.name == name) return kv.Key;
        return null;
    }

    /// <summary>角色目前的大小；不在台上時回傳 Normal。</summary>
    public CharacterSpriteSize GetCharacterSize(string name)
    {
        var pos = FindCharacter(name);
        return pos.HasValue ? _slots[pos.Value].size : CharacterSpriteSize.Normal;
    }

    /// <summary>讓角色出現在指定位置（若已在別處則先離開原位）。size 為 null 時沿用目前大小。</summary>
    public void ShowCharacter(
        string name, 
        CharacterSpritePosition pos,
        CharacterSpriteSize? size,
        CharacterTransition transition = CharacterTransition.Fade)
    {
        if (pos == CharacterSpritePosition.None) return;

        StoryPortrait portrait = _sprites.GetCharacterPortrait(name);
        if (portrait == null)
        {
            Debug.LogWarning($"[Stage] 找不到角色立繪: '{name}'");
            return;
        }

        var oldPos = FindCharacter(name);
        CharacterSpriteSize finalSize = size ?? GetCharacterSize(name);

        // 已經在這個位置、大小也沒變：這句台詞不必再「出場」一次
        if (oldPos.HasValue && oldPos.Value == pos && _slots[pos].size == finalSize) return;

        if (oldPos.HasValue && oldPos.Value != pos)
        {
            _view.ClearCharacter(oldPos.Value, CharacterTransition.Fade);
            _slots.Remove(oldPos.Value);
        }

        // 同位置的舊角色會被新角色取代（View 端是同一個 Image 換圖）
        _slots[pos] = new CharacterSlotState { name = name, size = finalSize };
        _view.SetCharacter(portrait, pos, finalSize, transition);
    }

    /// <summary>讓角色離場。回傳 false 代表他本來就不在台上。</summary>
    public bool RemoveCharacter(string name, CharacterTransition transition = CharacterTransition.Fade)
    {
        var pos = FindCharacter(name);
        if (!pos.HasValue) return false;

        _view.ClearCharacter(pos.Value, transition);
        _slots.Remove(pos.Value);
        return true;
    }

    public void ClearAllCharacters()
    {
        foreach (var pos in AllSlots)
            _view.ClearCharacter(pos);
        _slots.Clear();
    }
    #endregion
}
