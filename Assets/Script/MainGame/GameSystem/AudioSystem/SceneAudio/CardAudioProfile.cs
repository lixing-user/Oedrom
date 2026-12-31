using UnityEngine;

[CreateAssetMenu(fileName = "CardAudioProfile", menuName = "Audio/Card Audio Profile")]
public class CardAudioProfile : ScriptableObject
{
    [Header("Hand SFX")]
    [Tooltip("滑鼠移到卡牌上。建議短而輕，會被快速重複觸發。")]
    [SerializeField] private SfxCue cardHover;

    [Tooltip("卡牌被接受選取（按下）。被拒絕的點擊（教學限制、損壞卡牌）不會觸發。")]
    [SerializeField] private SfxCue cardPick;

    [Header("Tuning")]
    [Tooltip("連續 hover 音效的最小間隔（秒）。滑鼠快速掃過一排手牌時，避免每張牌都響、佔滿音效池。")]
    [SerializeField, Min(0f)] private float hoverMinInterval = 0.08f;

    public SfxCue CardHover => cardHover;
    public SfxCue CardPick => cardPick;
    public float HoverMinInterval => hoverMinInterval;
}
