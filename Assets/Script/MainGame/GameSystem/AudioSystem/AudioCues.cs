using UnityEngine;

/// <summary>
/// 一個音效事件的設定。可放多個 clip 隨機挑選，並帶音高的隨機範圍。
/// 會重複出現的音效（棋子落地、腳步）用固定 clip + 固定音高很快就聽膩，所以預設就有輕微變化。
/// 沒指定 clip 時什麼都不做，所以素材還沒到位時系統仍可正常執行。
/// </summary>
[System.Serializable]
public class SfxCue
{
    [SerializeField] private AudioClip[] clips;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [SerializeField, Range(0.5f, 2f)] private float pitchMin = 0.95f;
    [SerializeField, Range(0.5f, 2f)] private float pitchMax = 1.05f;

    public bool HasClip => clips != null && clips.Length > 0;

    public SfxHandle Play(IAudioService audio, bool loop = false)
    {
        if (!HasClip) return default;

        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (clip == null) return default;

        float pitch = Random.Range(pitchMin, pitchMax);
        return audio.PlaySFX(clip, volume, pitch, loop);
    }
}


/// <summary>
/// 場景背景音樂的設定。
/// clip 留空 = 這個設定不指定音樂，維持目前正在播的（不會停掉）。
/// 多處指到同一個 clip 時，AudioManager 會判斷「同一首正在播」而不重頭播，只調整音量。
/// </summary>
[System.Serializable]
public class MusicCue
{
    [SerializeField] private AudioClip clip;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [SerializeField, Min(0f)] private float fadeSeconds = 1f;

    public bool HasClip => clip != null;

    public void Play(IAudioService audio)
    {
        if (clip == null) return;
        audio.PlayMusic(clip, fadeSeconds, volume);
    }

    /// <summary>以這個設定的淡出秒數停止音樂（不看 clip）。</summary>
    public void Stop(IAudioService audio)
    {
        audio.StopMusic(fadeSeconds);
    }

}