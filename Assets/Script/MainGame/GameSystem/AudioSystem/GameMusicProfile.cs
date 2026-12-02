using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>進入某個 session state 時，對正在播放的音樂要做什麼。</summary>
public enum MusicBehavior
{
    Keep,   // 維持目前播放中的音樂（交給前一個狀態，或 Story 場景內的 StoryAudio 決定）
    Play,   // 播放指定的曲子；clip 留空時等同 Keep
    Stop    // 淡出並停止（淡出秒數取自 Music 的 Fade Seconds）
}

[Serializable]
public class SessionMusicEntry
{
    [SerializeField] private GameSessionState state;
    [SerializeField] private MusicBehavior behavior = MusicBehavior.Keep;
    [SerializeField] private MusicCue music = new MusicCue();

    public SessionMusicEntry() { }

    public SessionMusicEntry(GameSessionState state, MusicBehavior behavior)
    {
        this.state = state;
        this.behavior = behavior;
    }

    public GameSessionState State => state;
    public MusicBehavior Behavior => behavior;
    public MusicCue Music => music;
}

[Serializable]
public class BattleMusicEntry
{
    [SerializeField] private BattleType battleType;
    [SerializeField] private MusicCue music = new MusicCue();

    public BattleType BattleType => battleType;
    public MusicCue Music => music;
}


/// <summary>
/// 全域音樂設定檔：只放「哪個狀態放什麼」，由 MusicDirector 讀取。
/// 新建立的資產已預先填好各狀態的預設行為，只需要拖入曲子。
/// </summary>
[CreateAssetMenu(fileName = "GameMusicProfile", menuName = "Audio/Game Music Profile")]
public class GameMusicProfile : ScriptableObject
{
    [Header("Session 狀態對應的音樂")]
    [Tooltip("沒有列在這裡的狀態（例如 Tutorial、GameOver）一律視為 Keep。")]
    [SerializeField]
    private SessionMusicEntry[] sessions =
   {
        new SessionMusicEntry(GameSessionState.MainMenu, MusicBehavior.Play),
        new SessionMusicEntry(GameSessionState.Story,    MusicBehavior.Keep),
        new SessionMusicEntry(GameSessionState.MainGame, MusicBehavior.Play),
        new SessionMusicEntry(GameSessionState.Battle,   MusicBehavior.Play),
        new SessionMusicEntry(GameSessionState.Shop,     MusicBehavior.Keep),
        new SessionMusicEntry(GameSessionState.Ending,   MusicBehavior.Play),
    };

    [Header("戰鬥類型覆蓋（只在 Battle 狀態生效）")]
    [Tooltip("指定了 clip 的類型會優先使用；沒有列出或 clip 留空時，使用上面 Battle 項目。")]
    [SerializeField] private BattleMusicEntry[] battleOverrides;


    public bool TryGetSession(GameSessionState state, out SessionMusicEntry entry)
    {
        if (sessions != null)
        {
            foreach (SessionMusicEntry e in sessions)
            {
                if (e != null && e.State == state)
                {
                    entry = e;
                    return true;
                }
            }
        }

        entry = null;
        return false;
    }

    public bool TryGetBattleOverride(BattleType type, out MusicCue cue)
    {
        if (battleOverrides != null)
        {
            foreach (BattleMusicEntry e in battleOverrides)
            {
                if (e != null && e.BattleType == type && e.Music != null && e.Music.HasClip)
                {
                    cue = e.Music;
                    return true;
                }
            }
        }

        cue = null;
        return false;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (sessions != null)
        {
            var seen = new HashSet<GameSessionState>();
            foreach (SessionMusicEntry e in sessions)
            {
                if (e != null && !seen.Add(e.State))
                    Debug.LogWarning($"[GameMusicProfile] {name}：Session 項目重複 '{e.State}'，只有第一筆會生效。", this);
            }
        }

        if (battleOverrides != null)
        {
            var seen = new HashSet<BattleType>();
            foreach (BattleMusicEntry e in battleOverrides)
            {
                if (e != null && !seen.Add(e.BattleType))
                    Debug.LogWarning($"[GameMusicProfile] {name}：戰鬥覆蓋項目重複 '{e.BattleType}'，只有第一筆會生效。", this);
            }
        }
    }
#endif
}
