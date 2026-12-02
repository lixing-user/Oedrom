using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using Zenject;

// Model: 管理遊戲設置的數據和邏輯
public class GameSettingManager : IInitializable, IDisposable
{
    public event Action<AudioChannel, float> OnVolumeChanged;
    public event Action<int> OnQualityChanged;
    public event Action<int> OnResolutionChanged;
    public event Action<bool> OnFullscreenChanged;


    public int QualityIndex { get; private set; } 
    public int ResolutionIndex { get; private set; } 
    public bool IsFullscreen { get; private set; } 

    public Resolution[] Resolutions { get; private set; }


    private static readonly AudioChannel[] AllChannels =
    (AudioChannel[])Enum.GetValues(typeof(AudioChannel));

    private const float DefaultVolume = 1f;
    private const float MinLinearVolume = 0.0001f; // 對應 -80 dB，視為靜音
    private readonly AudioMixer _audioMixer;
    private readonly Dictionary<AudioChannel, float> _volumes = new();


    public GameSettingManager(AudioMixer audioMixer)
    {
        _audioMixer = audioMixer;
    }
    public void Initialize()
    {
        Resolutions = Screen.resolutions;
        LoadSettings();
    }
    public void Dispose()
    {
        // 保險：離開時確保 PlayerPrefs 已寫入磁碟
        SaveSettings();
    }

    #region 讀取 / 儲存
    private void LoadSettings()
    {
        foreach (var channel in AllChannels)
        {
            _volumes[channel] = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey(channel), DefaultVolume));
        }
        ApplyAudioSettings();


        QualityIndex = PlayerPrefs.GetInt("Game_Quality", 2);
        ResolutionIndex = PlayerPrefs.GetInt("Game_Resolution", GetCurrentResolutionIndex());
        IsFullscreen = PlayerPrefs.GetInt("Game_Fullscreen", 1) == 1;

        // 套用初始設定
        QualitySettings.SetQualityLevel(QualityIndex);
        Screen.fullScreen = IsFullscreen;

        if (ResolutionIndex >= 0 && ResolutionIndex < Resolutions.Length)
        {
            var res = Resolutions[ResolutionIndex];
            Screen.SetResolution(res.width, res.height, IsFullscreen);
        }
    }
    public void SaveSettings()
    {
        PlayerPrefs.Save();
    }
    #endregion

    #region 音量控制
    public float GetVolume(AudioChannel channel)
    {
        return _volumes.TryGetValue(channel, out var value) ? value : DefaultVolume;
    }

    public void SetVolume(AudioChannel channel, float value)
    {
        value = Mathf.Clamp01(value);
        _volumes[channel] = value;
        PlayerPrefs.SetFloat($"Game_Volume_{channel}", value);

        ApplyVolumeToMixer(channel, value);
        OnVolumeChanged?.Invoke(channel, value);

        Debug.Log("Setting volume to: " + value);
    }

    // 將目前所有頻道的音量重新套用到 Mixer。
    // 若發現開場音量不對（Mixer 在極早期初始化時有時會忽略 SetFloat），
    // 可在第一個場景的 Start 再呼叫一次。
    public void ApplyAudioSettings()
    {
        foreach (var channel in AllChannels)
        {
            ApplyVolumeToMixer(channel, GetVolume(channel));
        }
    }

    private void ApplyVolumeToMixer(AudioChannel channel, float linear)
    {
        string param = MixerParam(channel);
        if (!_audioMixer.SetFloat(param, ToDecibel(linear)))
        {
            Debug.LogWarning($"AudioMixer 找不到已 Expose 的參數: {param}");
        }
    }

    // 線性值 (0~1) -> 分貝。Slider 與 PlayerPrefs 存線性值，只有寫入 Mixer 時才轉換。
    private static float ToDecibel(float linear)
    {
        return Mathf.Log10(Mathf.Clamp(linear, MinLinearVolume, 1f)) * 20f;
    }

    private static string VolumeKey(AudioChannel channel) => $"Game_Volume_{channel}";

    private static string MixerParam(AudioChannel channel) => channel switch
    {
        AudioChannel.Master => "MasterVolume",
        AudioChannel.Music => "MusicVolume",
        AudioChannel.SFX => "SFXVolume",
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null)
    };
    #endregion

    public void SetResolution(int resolutionIndex)
    {
        if (resolutionIndex < 0 || resolutionIndex >= Resolutions.Length)
        {
            Debug.LogError("Invalid resolution index: " + resolutionIndex);
            return;
        }

        ResolutionIndex = resolutionIndex;
        PlayerPrefs.SetInt("Game_Resolution", resolutionIndex);
        PlayerPrefs.Save();

        Resolution selectedResolution = Resolutions[resolutionIndex];
        Screen.SetResolution(selectedResolution.width, selectedResolution.height, Screen.fullScreen);
        OnResolutionChanged?.Invoke(resolutionIndex);

        Debug.Log("Setting resolution to: " + selectedResolution.width + "x" + selectedResolution.height);
    }



    public void SetQuality(int qualityIndex)
    {
        QualityIndex = qualityIndex;
        PlayerPrefs.SetInt("Game_Quality", qualityIndex);
        PlayerPrefs.Save();

        QualitySettings.SetQualityLevel(qualityIndex);
        OnQualityChanged?.Invoke(qualityIndex);

        Debug.Log("Setting quality to: " + QualitySettings.names[qualityIndex]);
    }

    public void SetFullscreen(bool isFullscreen)
    {
        IsFullscreen = isFullscreen;
        PlayerPrefs.SetInt("Game_Fullscreen", isFullscreen ? 1 : 0);
        PlayerPrefs.Save();

        Screen.fullScreen = isFullscreen;
        OnFullscreenChanged?.Invoke(isFullscreen);

        Debug.Log("Setting fullscreen to: " + isFullscreen);
    }


    public int GetCurrentResolutionIndex()
    {
        for (int i = 0; i < Resolutions.Length; i++)
        {
            if (Resolutions[i].width == Screen.currentResolution.width &&
                Resolutions[i].height == Screen.currentResolution.height)
            {
                return i;
            }
        }
        return 0; 
    }
}
