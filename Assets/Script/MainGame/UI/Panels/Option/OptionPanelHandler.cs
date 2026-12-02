using System;
using System.Collections;
using UnityEngine;
using Zenject;

// Presenter: 協調Model和View之間的互動，處理業務邏輯
public class OptionPanelHandler : MonoBehaviour
{
    [Inject] private GameSettingManager _settingManager;
    [Inject] private OptionPanel _optionPanel;

    private static readonly AudioChannel[] AllChannels =
    (AudioChannel[])Enum.GetValues(typeof(AudioChannel));


    #region 初始化
    private void Start()
    {
        if (_optionPanel != null)
        {
            BindView();
            BindModel();
            InitializeView();
            _optionPanel.Hide();
            Debug.Log("OptionPanel found and assigned.");
        }
        else
        {
            Debug.LogWarning("SettingPanelUI not found in the current scene.");
        }
    }

    private void OnDestroy()
    {
        UnsubscribeFromView();
        UnsubscribeFromModel();
    }

    private void InitializeView()
    {
        if (_optionPanel == null || _settingManager == null) return;

        foreach (AudioChannel channel in AllChannels)
        {
            _optionPanel.UpdateVolumeSlider(channel, _settingManager.GetVolume(channel));
        }
        _optionPanel.UpdateQualityDropdown(_settingManager.QualityIndex);
        _optionPanel.UpdateFullscreenToggle(_settingManager.IsFullscreen);
        _optionPanel.InitializeResolutionOptions(_settingManager.Resolutions, _settingManager.ResolutionIndex);
    }
    #endregion

    #region Private Methods _ 處理ModelView事件
    private void OnVolumeChanged(AudioChannel channel, float value)
    {
        _settingManager?.SetVolume(channel, value);
    }
    private void OnQualityChanged(int value)
    {
        _settingManager?.SetQuality(value);
    }
    private void OnResolutionChanged(int value)
    {
        _settingManager?.SetResolution(value);
    }
    private void OnFullscreenChanged(bool value)
    {
        _settingManager?.SetFullscreen(value);
    }

    private void UpdateViewVolume(AudioChannel channel, float value)
    {
        _optionPanel?.UpdateVolumeSlider(channel, value);
    }
    private void UpdateViewQuality(int index)
    {
        _optionPanel?.UpdateQualityDropdown(index);
    }
    private void UpdateViewResolution(int index)
    {
        _optionPanel?.UpdateResolutionDropdown(index);
    }
    private void UpdateViewFullscreen(bool isFullscreen)
    {
        _optionPanel?.UpdateFullscreenToggle(isFullscreen);
    }
    #endregion

    #region Private Methods _ Bind View & Model
    private void BindView()
    {
        UnsubscribeFromView(); // 先取消訂閱避免重複

        _optionPanel.OnVolumeChangeRequested += OnVolumeChanged;
        _optionPanel.OnQualityChangeRequested += OnQualityChanged;
        _optionPanel.OnResolutionChangeRequested += OnResolutionChanged;
        _optionPanel.OnFullscreenChangeRequested += OnFullscreenChanged;
        _optionPanel.OnCloseRequested += CloseOptionPanel;
    }
    private void UnsubscribeFromView()
    {
        if (_optionPanel != null)
        {
            _optionPanel.OnVolumeChangeRequested -= OnVolumeChanged;
            _optionPanel.OnQualityChangeRequested -= OnQualityChanged;
            _optionPanel.OnResolutionChangeRequested -= OnResolutionChanged;
            _optionPanel.OnFullscreenChangeRequested -= OnFullscreenChanged;
            _optionPanel.OnCloseRequested -= CloseOptionPanel;
        }
    }
    private void BindModel()
    {
        if (_settingManager != null)
        {
            _settingManager.OnVolumeChanged += UpdateViewVolume;
            _settingManager.OnQualityChanged += UpdateViewQuality;
            _settingManager.OnResolutionChanged += UpdateViewResolution;
            _settingManager.OnFullscreenChanged += UpdateViewFullscreen;
        }
    }
    private void UnsubscribeFromModel()
    {
        if (_settingManager != null)
        {
            _settingManager.OnVolumeChanged -= UpdateViewVolume;
            _settingManager.OnQualityChanged -= UpdateViewQuality;
            _settingManager.OnResolutionChanged -= UpdateViewResolution;
            _settingManager.OnFullscreenChanged -= UpdateViewFullscreen;
        }
    }
    #endregion

    #region Public Methods _ View管理
    public void OpenOptionPanel()
    {
        _optionPanel?.Show();
    }
    public void CloseOptionPanel()
    {
        _optionPanel?.Hide();
        _settingManager?.SaveSettings();
    }
    #endregion
}
