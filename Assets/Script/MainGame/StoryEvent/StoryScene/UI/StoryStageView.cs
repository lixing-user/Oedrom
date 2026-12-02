using UnityEngine;

public interface IStoryStageView
{
    // 對話框
    void SetDialogue(string speakerName, string content, float charsPerSecond);
    /// <summary>目前這句還在逐字顯示中。</summary>
    bool IsDialogueTyping { get; }

    /// <summary>把目前這句立刻顯示完（沒有在打字時不做事）。</summary>
    void CompleteDialogue();

    // 立繪
    void SetCharacter(
        StoryPortrait portrait,
        CharacterSpritePosition position, 
        CharacterSpriteSize size,
        CharacterTransition transition = CharacterTransition.Fade);
    void ClearCharacter(CharacterSpritePosition position, CharacterTransition transition = CharacterTransition.Fade);

    // 背景
    void SetBackground(Sprite sprite);
    void ChangeBackground(Sprite sprite, float fadeTime);

    // CG
    void ShowCG(Sprite sprite, float fadeTime);
    void HideCG(float fadeTime);

    // 演出（Think / Mask：遮罩與立繪明暗）
    void SetDialogueEffect(DialogueEffect effect, CharacterSpritePosition activePosition);
    void ShakeScreen(float duration, float strength);
}