using UnityEngine;

[CreateAssetMenu(fileName = "UIAudioProfile", menuName = "Audio/UI Audio Profile")]
public class UIAudioProfile : ScriptableObject
{
    [Header("Default Button SFX")]
    [SerializeField] private SfxCue buttonHover;
    [SerializeField] private SfxCue buttonClick;

    public SfxCue ButtonHover => buttonHover;
    public SfxCue ButtonClick => buttonClick;
}