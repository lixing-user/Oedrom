using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using Zenject;

// View: 純UI視圖，只負責UI渲染和用戶輸入事件
public class OptionPanel : MonoBehaviour
{
    [Header("Volume Sliders (Min 0 / Max 1)")]
    [FormerlySerializedAs("volumeSlider")] // 保留舊欄位在 Inspector 上的參照
    [SerializeField] private Slider masterVolumeSlider;
    [SerializeField] private Slider musicVolumeSlider;
    [SerializeField] private Slider sfxVolumeSlider;

    [Header("Settings Controls")]
    [SerializeField] private TMP_Dropdown qualityDropdown;
    [SerializeField] private TMP_Dropdown resolutionDropdown;
    [SerializeField] private Toggle fullscreenToggle;

    [Header("UI")]
    [SerializeField] private Button closeButton;
    [SerializeField] private CanvasGroup _canvasGroup;

    public event Action<AudioChannel, float> OnVolumeChangeRequested;
    public event Action<int> OnQualityChangeRequested;
    public event Action<int> OnResolutionChangeRequested;
    public event Action<bool> OnFullscreenChangeRequested;
    public event Action OnCloseRequested;

    private static readonly AudioChannel[] AllChannels =
    (AudioChannel[])Enum.GetValues(typeof(AudioChannel));


    private void Start()
    {
        BindUIEvents();
    }
    private void OnDestroy()
    {
        UnbindUIEvents();
    }

    private Slider GetSlider(AudioChannel channel) => channel switch
    {
        AudioChannel.Master => masterVolumeSlider,
        AudioChannel.Music => musicVolumeSlider,
        AudioChannel.SFX => sfxVolumeSlider,
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null)
    };


    #region Private Methods - 綁定與解除綁定UI事件
    private void BindUIEvents()
    {
        foreach (AudioChannel channel in AllChannels)
        {
            Slider slider = GetSlider(channel);
            if (slider == null)
            {
                Debug.LogWarning($"OptionPanel: {channel} 音量滑桿尚未指定。");
                continue;
            }
            slider.onValueChanged.AddListener(value => OnVolumeChangeRequested?.Invoke(channel, value));
        }

        qualityDropdown.onValueChanged.AddListener(value => OnQualityChangeRequested?.Invoke(value));
        resolutionDropdown.onValueChanged.AddListener(value => OnResolutionChangeRequested?.Invoke(value));
        fullscreenToggle.onValueChanged.AddListener(value => OnFullscreenChangeRequested?.Invoke(value));

        closeButton.onClick.AddListener(OnCloseButtonClicked);
    }
    private void UnbindUIEvents()
    {
        foreach (AudioChannel channel in AllChannels)
        {
            Slider slider = GetSlider(channel);
            if (slider != null)
                slider.onValueChanged.RemoveAllListeners();
        }

        if (qualityDropdown != null)
            qualityDropdown.onValueChanged.RemoveAllListeners();

        if (resolutionDropdown != null)
            resolutionDropdown.onValueChanged.RemoveAllListeners();

        if (fullscreenToggle != null)
            fullscreenToggle.onValueChanged.RemoveAllListeners();

        if (closeButton != null)
            closeButton.onClick.RemoveAllListeners();
    }
    #endregion

    #region Public Methods - 更新UI顯示
    public void UpdateVolumeSlider(AudioChannel channel, float value)
    {
        Slider slider = GetSlider(channel);
        if (slider != null)
            slider.SetValueWithoutNotify(value);
    }
    public void UpdateQualityDropdown(int index)
    {
        qualityDropdown.SetValueWithoutNotify(index);
    }
    public void UpdateResolutionDropdown(int index)
    {
        resolutionDropdown.SetValueWithoutNotify(index);
    }
    public void UpdateFullscreenToggle(bool isFullscreen)
    {
        fullscreenToggle.SetIsOnWithoutNotify(isFullscreen);
    }
    private void OnCloseButtonClicked()
    {
        OnCloseRequested?.Invoke();
        Debug.Log("Close button clicked in OptionPanel.");
    }
    #endregion

    public void InitializeResolutionOptions(Resolution[] resolutions, int currentIndex)
    {
        resolutionDropdown.ClearOptions();
        List<string> options = new List<string>();

        foreach (var resolution in resolutions)
        {
            options.Add($"{resolution.width} x {resolution.height}");
        }

        resolutionDropdown.AddOptions(options);

        resolutionDropdown.SetValueWithoutNotify(currentIndex);
        resolutionDropdown.RefreshShownValue();
    }



    public void Show()
    {
        if (_canvasGroup != null)
        {
            _canvasGroup.alpha = 1f;
            _canvasGroup.interactable = true;
            _canvasGroup.blocksRaycasts = true;
        }
    }

    public void Hide()
    {
        if (_canvasGroup != null)
        {
            _canvasGroup.alpha = 0f;
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;
        }
    }
}
