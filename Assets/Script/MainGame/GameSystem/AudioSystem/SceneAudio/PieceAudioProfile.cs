using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "PieceAudioProfile", menuName = "Audio/Piece Audio Profile")]
public class PieceAudioProfile : ScriptableObject
{
    #region Input
    [Header("Input")]
    [Tooltip("游標移到棋子上（只有游標移動造成、且沒有進行中的操作時才會觸發）。建議短而輕。")]
    [SerializeField] private SfxCue pieceHover;

    [Tooltip("抓取：按下滑鼠、棋子被接受選取的瞬間。")]
    [SerializeField] private SfxCue pieceGrab;

    [Tooltip("放置：把棋子放到合法目標格（放開滑鼠或點擊放置）。預覽模式下是「預放」，真正移動要等確認後。")]
    [SerializeField] private SfxCue piecePlace;
    #endregion


    #region Move & Capture
    [Header("Move & Capture")]
    [Tooltip("一般移動的落地（動畫結束時）。")]
    [SerializeField] private SfxCue pieceLand;

    [Tooltip("吃子的落地（攻擊者落地的瞬間）。沒設定 clip 時退回使用 Piece Land。")]
    [SerializeField] private SfxCue pieceCapture;

    [Tooltip("被吃（被吃棋子的演出開始，約在攻擊者落地後 0.1 秒）。包含沒有攻擊者的移除，例如戰鬥結果。")]
    [SerializeField] private SfxCue pieceCaptured;
    #endregion


    [Header("Other")]
    [Tooltip("交換位置（目前交換是瞬間完成）。")]
    [SerializeField] private SfxCue pieceSwap;

    [Header("Tuning")]
    [Tooltip("連續 hover 音效的最小間隔（秒）。游標快速掃過擁擠的棋盤時，避免每顆棋子都響。")]
    [SerializeField, Min(0f)] private float hoverMinInterval = 0.08f;


    public SfxCue PieceHover => pieceHover;
    public SfxCue PieceGrab => pieceGrab;
    public SfxCue PiecePlace => piecePlace;
    public SfxCue PieceLand => pieceLand;
    public SfxCue PieceCapture => pieceCapture;
    public SfxCue PieceCaptured => pieceCaptured;
    public SfxCue PieceSwap => pieceSwap;
    public float HoverMinInterval => hoverMinInterval;
}
