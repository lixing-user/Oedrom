using DG.Tweening;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Audio;
using Zenject;

public enum AudioChannel { Master, Music, SFX }

public interface IAudioService
{
    /// <summary>播放音樂。同一首正在播就不重播，只調整音量；換曲時新舊兩首交叉淡化。clip 為 null 等於停止。</summary>
    void PlayMusic(AudioClip clip, float fadeSeconds = 0f, float volume = 1f);

    void StopMusic(float fadeSeconds = 0f);

    /// <summary>播放音效，回傳控制碼。loop = true 的音效必須自己呼叫 StopSFX 停止。</summary>
    SfxHandle PlaySFX(AudioClip clip, float volume = 1f, float pitch = 1f, bool loop = false);

    void StopSFX(SfxHandle handle, float fadeSeconds = 0f);
    void StopAllSFX(float fadeSeconds = 0f);
}

public class AudioManager : IAudioService, IInitializable, IDisposable
{
    /// <summary>音樂聲道。用兩個交替使用，換曲時才能交叉淡化。</summary>
    private sealed class MusicChannel
    {
        public AudioSource Source;
        public Tween Fade;
    }


    private readonly AudioMixer _mixer;
    private readonly int _poolSize;

    private GameObject _root;
    private MusicChannel _musicA;
    private MusicChannel _musicB;
    private MusicChannel _musicCurrent;

    private readonly List<AudioSource> _sfxSources = new();
    private readonly List<Tween> _sfxTweens = new();     // 每個音效聲道目前的淡出
    private readonly List<int> _sfxSerials = new();      // 每個音效聲道的播放序號
    private int _next;

    public AudioManager(AudioMixer mixer, int poolSize = 10)
    {
        _mixer = mixer;
        _poolSize = poolSize;
    }

    #region Lifecycle
    public void Initialize()
    {
        _root = new GameObject("[AudioService]");
        UnityEngine.Object.DontDestroyOnLoad(_root); // 必要：否則可能掛在第一個場景上，切場景時被銷毀

        AudioMixerGroup musicGroup = FindGroup("Music");
        AudioMixerGroup sfxGroup = FindGroup("SFX");

        _musicA = CreateMusicChannel("Music_A", musicGroup);
        _musicB = CreateMusicChannel("Music_B", musicGroup);
        _musicCurrent = _musicA;

        for (int i = 0; i < _poolSize; i++)
        {
            _sfxSources.Add(CreateSource($"SFX_{i}", sfxGroup));
            _sfxTweens.Add(null);
            _sfxSerials.Add(0);
        }
    }
    public void Dispose()
    {
        if (_root != null) UnityEngine.Object.Destroy(_root);
    }

    private MusicChannel CreateMusicChannel(string name, AudioMixerGroup group)
    {
        AudioSource src = CreateSource(name, group);
        src.loop = true;
        return new MusicChannel { Source = src };
    }

    private AudioSource CreateSource(string name, AudioMixerGroup group)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_root.transform);
        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.outputAudioMixerGroup = group;
        return src;
    }
    #endregion


    #region Music
    public void PlayMusic(AudioClip clip, float fadeSeconds = 0f, float volume = 1f)
    {
        if (_musicCurrent == null) return;                      
        if (clip == null) { StopMusic(fadeSeconds); return; }

        volume = Mathf.Clamp01(volume);
        MusicChannel current = _musicCurrent;

        // 同一首正在播：不重頭播，只調整音量
        if (current.Source.clip == clip && current.Source.isPlaying)
        {
            FadeMusic(current, volume, fadeSeconds);
            return;
        }

        // 換曲：交叉淡化
        MusicChannel next = ReferenceEquals(current, _musicA) ? _musicB : _musicA;
        Kill(ref next.Fade);
        next.Source.Stop();
        next.Source.clip = clip;
        next.Source.loop = true;
        next.Source.volume = fadeSeconds > 0f ? 0f : volume;
        next.Source.Play();
        if (fadeSeconds > 0f) FadeMusic(next, volume, fadeSeconds);

        if (current.Source.isPlaying) StopChannel(current, fadeSeconds);
        _musicCurrent = next;
    }

    public void StopMusic(float fadeSeconds = 0f)
    {
        if (_musicCurrent == null) return;

        StopChannel(_musicCurrent, fadeSeconds);

        // 立刻停止時，另一個還在淡出的聲道也一起停掉
        if (fadeSeconds <= 0f)
            StopChannel(ReferenceEquals(_musicCurrent, _musicA) ? _musicB : _musicA, 0f);
    }

    private void FadeMusic(MusicChannel channel, float to, float seconds)
    {
        Kill(ref channel.Fade);
        if (seconds <= 0f) channel.Source.volume = to;
        else channel.Fade = FadeSource(channel.Source, to, seconds);
    }

    private void StopChannel(MusicChannel channel, float seconds)
    {
        Kill(ref channel.Fade);

        if (seconds <= 0f || !channel.Source.isPlaying)
        {
            channel.Source.Stop();
            return;
        }

        AudioSource src = channel.Source;
        channel.Fade = FadeSource(src, 0f, seconds, () => src.Stop());
    }
    #endregion

    #region SFX
    public SfxHandle PlaySFX(AudioClip clip, float volume = 1f, float pitch = 1f, bool loop = false)
    {
        if (clip == null || _sfxSources.Count == 0) return default;

        int index = AcquireSfxIndex();
        AudioSource src = _sfxSources[index];

        Tween tween = _sfxTweens[index];
        Kill(ref tween);
        _sfxTweens[index] = null;

        src.Stop();   // 被搶走的聲道，先把原本的聲音停掉
        src.clip = clip;
        src.volume = Mathf.Clamp01(volume);
        src.pitch = pitch;
        src.loop = loop;
        src.Play();

        _sfxSerials[index]++;   // 舊的控制碼從這一刻起失效
        return new SfxHandle(index, _sfxSerials[index]);
    }

    /// <summary>找一個聲道來播：優先沒在播的；都在播時搶「不是循環音效」的；實在沒有才輪流搶。</summary>
    private int AcquireSfxIndex()
    {
        int count = _sfxSources.Count;

        for (int i = 0; i < count; i++)
            if (!_sfxSources[i].isPlaying) return i;

        for (int k = 0; k < count; k++)
        {
            int i = (_next + k) % count;
            if (_sfxSources[i].loop) continue;   // 循環音效（例如雨聲）不能被搶
            _next = (i + 1) % count;
            return i;
        }

        int stolen = _next;
        _next = (_next + 1) % count;
        return stolen;
    }

    public void StopSFX(SfxHandle handle, float fadeSeconds = 0f)
    {
        if (!IsCurrent(handle)) return;   // 已經被別的聲音搶走，不要誤停
        StopSfxSource(handle.Index, fadeSeconds);
    }

    public void StopAllSFX(float fadeSeconds = 0f)
    {
        for (int i = 0; i < _sfxSources.Count; i++)
        {
            StopSfxSource(i, fadeSeconds);
            _sfxSerials[i]++;   // 所有舊控制碼失效
        }
    }

    private bool IsCurrent(SfxHandle handle)
        => handle.IsValid
           && handle.Index >= 0 && handle.Index < _sfxSources.Count
           && _sfxSerials[handle.Index] == handle.Serial;

    private void StopSfxSource(int index, float seconds)
    {
        AudioSource src = _sfxSources[index];

        Tween tween = _sfxTweens[index];
        Kill(ref tween);
        _sfxTweens[index] = null;

        if (seconds <= 0f || !src.isPlaying)
        {
            src.Stop();
            src.loop = false;
            return;
        }

        _sfxTweens[index] = FadeSource(src, 0f, seconds, () =>
        {
            src.Stop();
            src.loop = false;
        });
    }
    #endregion


    #region Helper Methods
    private AudioMixerGroup FindGroup(string groupName)
    {
        AudioMixerGroup[] groups = _mixer != null ? _mixer.FindMatchingGroups(groupName) : null;
        if (groups != null && groups.Length > 0) return groups[0];

        Debug.LogError($"[AudioManager] AudioMixer 裡找不到名為 '{groupName}' 的 Group。" +
                       "這個聲道會繞過 Mixer 直接輸出，玩家在設定面板調的音量對它無效。");
        return null;
    }

    #region 淡入淡出（共用）
    /// <summary>把某個 AudioSource 的音量漸變到 to。用未縮放時間，所以暫停遊戲時淡入淡出仍會進行。</summary>
    private Tween FadeSource(AudioSource src, float to, float seconds, TweenCallback onComplete = null)
    {
        var tween = DOTween.To(() => src.volume, v => src.volume = v, to, seconds)
                           .SetEase(Ease.InOutSine)
                           .SetUpdate(true)
                           .SetLink(_root);   // _root 被銷毀時，tween 自動結束
        if (onComplete != null) tween.OnComplete(onComplete);
        return tween;
    }

    private static void Kill(ref Tween tween)
    {
        if (tween != null && tween.IsActive()) tween.Kill();
        tween = null;
    }
    #endregion

    #endregion
}
