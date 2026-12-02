using System;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

/// <summary>名稱 + AudioClip。StoryChapterConfig 的 bgmClips / sfxClips 用它。</summary>
[Serializable]
public class AudioClipEntry
{
    public string clipName;
    public AudioClip clip;
}

public class StoryAudio
{
    [Inject] private IAudioService _audio;

    private const float InitialBgmFade = 1.0f;   // 章節開場 BGM 的淡入秒數
    private const float ChapterEndFade = 0.5f;   // 章節結束時，循環音效的淡出秒數

    private readonly Dictionary<string, AudioClip> _bgm = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AudioClip> _sfx = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SfxHandle> _loops = new();   // 劇情開的循環音效

    #region Load / Unload
    public void Load(StoryChapterConfig config)
    {
        LoadTables(config);

        if (_audio != null && !string.IsNullOrEmpty(config.initialBgm))
            PlayBgm(config.initialBgm, InitialBgmFade, 1f);
    }
    /// <summary>只建立名稱表，不會播放任何聲音，也不需要 IAudioService。</summary>
    public void LoadTables(StoryChapterConfig config)
    {
        StopLoopingSfx(0f);   // 上一章留下的循環音效
        Fill(_bgm, config.bgmClips, "bgmClips");
        Fill(_sfx, config.sfxClips, "sfxClips");
    }

    /// <summary>章節結束（正常結束或中途離開）：收掉劇情開的循環音效。</summary>
    public void OnChapterEnd() => StopLoopingSfx(ChapterEndFade);

    private static void Fill(Dictionary<string, AudioClip> table, List<AudioClipEntry> entries, string listName)
    {
        table.Clear();
        if (entries == null) return;

        foreach (AudioClipEntry e in entries)
        {
            if (e == null) continue;
            if (string.IsNullOrWhiteSpace(e.clipName))
            {
                Debug.LogWarning($"[StoryAudio] {listName} 裡有一筆沒有填名稱，已略過");
                continue;
            }
            if (table.ContainsKey(e.clipName))
                Debug.LogWarning($"[StoryAudio] {listName} 的名稱重複：'{e.clipName}'，後面的會覆蓋前面的");

            table[e.clipName] = e.clip;
        }
    }
    #endregion

    #region 查詢（驗證用）
    public bool HasBgm(string name) => Has(_bgm, name);
    public bool HasSfx(string name) => Has(_sfx, name);

    private static bool Has(Dictionary<string, AudioClip> table, string name)
        => !string.IsNullOrEmpty(name) && table.TryGetValue(name, out AudioClip clip) && clip != null;

    /// <summary>劇本內容欄寫「空白 / none / off / stop」代表停止。</summary>
    public static bool IsOff(string raw)
        => string.IsNullOrWhiteSpace(raw)
           || raw.Equals("none", StringComparison.OrdinalIgnoreCase)
           || raw.Equals("off", StringComparison.OrdinalIgnoreCase)
           || raw.Equals("stop", StringComparison.OrdinalIgnoreCase);

    private static bool TryGetClip(Dictionary<string, AudioClip> table, string name, string label, out AudioClip clip)
    {
        clip = null;
        if (string.IsNullOrEmpty(name)) return false;

        if (!table.TryGetValue(name, out clip) || clip == null)
        {
            Debug.LogWarning($"[StoryAudio] 找不到{label} '{name}'（檢查 StoryChapterConfig 的 {(label == "BGM" ? "bgmClips" : "sfxClips")}）");
            clip = null;
            return false;
        }
        return true;
    }
    #endregion

    #region BGM
    public void PlayBgm(string name, float fadeSeconds, float volume)
    {
        if (_audio == null) return;
        if (!TryGetClip(_bgm, name, "BGM", out AudioClip clip)) return;

        _audio.PlayMusic(clip, fadeSeconds, volume);
    }

    public void StopBgm(float fadeSeconds)
    {
        _audio?.StopMusic(fadeSeconds);
    }
    #endregion

    #region 音效
    /// <summary>
    /// 播放音效。回傳「這個音效大約會播多久（秒）」，劇本寫 wait 時用它決定要等多久。
    /// 循環音效、或找不到時回傳 0。
    /// </summary>
    public float PlaySfx(string name, float volume, float pitch, bool loop)
    {
        if (_audio == null) return 0f;
        if (!TryGetClip(_sfx, name, "音效", out AudioClip clip)) return 0f;

        SfxHandle handle = _audio.PlaySFX(clip, volume, pitch, loop);

        if (loop)
        {
            if (handle.IsValid) _loops.Add(handle);   // 記下來，章節結束時才收得掉
            return 0f;
        }
        return clip.length / Mathf.Max(0.01f, Mathf.Abs(pitch));
    }

    /// <summary>停止劇情開的所有循環音效。一次性的音效不受影響（它們自己會播完）。</summary>
    public void StopLoopingSfx(float fadeSeconds)
    {
        if (_audio != null)
        {
            foreach (SfxHandle handle in _loops)
                _audio.StopSFX(handle, fadeSeconds);
        }
        _loops.Clear();
    }
    #endregion
}
