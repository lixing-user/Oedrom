using UnityEngine;

/// <summary>
/// Board（遊戲場）的音訊設定檔：只放「播什麼」，不放「何時播」。
/// 背景音樂不在這裡，由全域的 MusicDirector 依 session state 決定（見 GameMusicProfile）。
/// 建立方式：Project 視窗右鍵 Create > Audio > Board Audio Profile。
/// </summary>
[CreateAssetMenu(fileName = "BoardAudioProfile", menuName = "Audio/Board Audio Profile")]
public class BoardAudioProfile : ScriptableObject
{
    [Header("Flow Banner SFX")]
    [SerializeField] private SfxCue turnBanner;
    [SerializeField] private SfxCue phaseBanner;


    public SfxCue TurnBanner => turnBanner;
    public SfxCue PhaseBanner => phaseBanner;
}