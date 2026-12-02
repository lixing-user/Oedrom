using System.Collections.Generic;
using UnityEngine;

public interface ISpriteService
{
    /// <summary>只想知道「有沒有立繪」時用（例如驗證）。</summary>
    Sprite GetCharacterSprite(string characterName);
    /// <summary>立繪連同版面資料（眼睛位置、縮放校正）。找不到回傳 null。</summary>
    StoryPortrait GetCharacterPortrait(string characterName);

    Sprite GetBackgroundSprite(string backgroundName);
    Sprite GetCGSprite(string cgName);

    void LoadFromConfig(StoryChapterConfig config);
}

public class StorySpriteService : ISpriteService
{
    private Dictionary<string, StoryPortrait> _characters = new();
    private Dictionary<string, Sprite> _backgrounds = new();
    private Dictionary<string, Sprite> _cgs = new();

    public void LoadFromConfig(StoryChapterConfig config)
    {
        _characters.Clear();
        _backgrounds.Clear();
        _cgs.Clear();

        foreach (var profile in config.characterProfiles)
        {
            StoryPortrait portrait = profile.GetStoryPortrait();

            // 1. 註冊主名稱
            _characters[profile.characterName] = portrait;

            // 2. 註冊所有別名
            if (profile.aliases != null)
            {
                foreach (string alias in profile.aliases)
                {
                    if (!string.IsNullOrEmpty(alias))
                    {
                        _characters[alias] = portrait; // 讓別名也指向同一張圖
                    }
                }
            }
        }
        foreach (var b in config.backgroundSprite) _backgrounds[b.backgroundName] = b.sprite;
        foreach (var cg in config.cgSprites) _cgs[cg.cgName] = cg.sprite;
    }

    public StoryPortrait GetCharacterPortrait(string name)
    => string.IsNullOrEmpty(name) ? null : _characters.GetValueOrDefault(name);
    public Sprite GetCharacterSprite(string name) => GetCharacterPortrait(name)?.sprite;
    public Sprite GetBackgroundSprite(string name) => _backgrounds.GetValueOrDefault(name);
    public Sprite GetCGSprite(string name) => _cgs.GetValueOrDefault(name);
}
