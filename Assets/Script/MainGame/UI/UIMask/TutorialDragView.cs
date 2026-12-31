using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 教學用動態拖拽鼠標（純 View，適用於 Screen Space - Overlay Canvas）。
/// 透過委派即時取得起點與終點的螢幕座標，循環播放「出現 → 按住 → 拖拽 → 放開」動畫。
/// </summary>
public class TutorialDragPointerView : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private RectTransform _pointerRect;
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private Image _pointerImage;

    [Header("Sprites（選填：有提供時會在按住階段切換圖示）")]
    [SerializeField] private Sprite _normalSprite;
    [SerializeField] private Sprite _pressedSprite;

    [Header("Animation Tuning")]
    [SerializeField] private float _fadeInDuration = 0.2f;
    [SerializeField] private float _defaultPressHoldDuration = 0.35f;
    [SerializeField] private float _dragDuration = 0.9f;
    [SerializeField] private float _fadeOutDuration = 0.2f;
    [SerializeField] private float _loopInterval = 0.4f;
    [SerializeField] private float _pressedScale = 0.85f;
    [SerializeField] private Ease _dragEase = Ease.InOutQuad;

    private Sequence _dragSequence;
    private Func<Vector2> _getStartScreenPos;
    private Func<Vector2> _getEndScreenPos;

    private void Awake()
    {
        if (_pointerRect == null) _pointerRect = transform as RectTransform;

        // 確保動態鼠標永遠不會攔截玩家的真實點擊與拖拽
        if (_canvasGroup != null)
        {
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.interactable = false;
        }

        foreach (var graphic in GetComponentsInChildren<Graphic>(true))
        {
            graphic.raycastTarget = false;
        }

        Hide();
    }

    private void OnDestroy()
    {
        KillSequence();
    }

    /// <summary>
    /// 開始循環播放拖拽引導。
    /// </summary>
    /// <param name="getStartScreenPos">即時取得起點螢幕座標的委派</param>
    /// <param name="getEndScreenPos">即時取得終點螢幕座標的委派</param>
    /// <param name="pressHoldDuration">按住停頓時間（可依卡牌長按或棋子拖拽微調，null 則用預設值）</param>
    public void PlayLoop(
        Func<Vector2> getStartScreenPos,
        Func<Vector2> getEndScreenPos,
        float? pressHoldDuration = null)
    {
        if (getStartScreenPos == null || getEndScreenPos == null) return;

        KillSequence();

        _getStartScreenPos = getStartScreenPos;
        _getEndScreenPos = getEndScreenPos;

        float holdTime = pressHoldDuration ?? _defaultPressHoldDuration;

        gameObject.SetActive(true);
        ResetToStartVisual();

        _dragSequence = DOTween.Sequence().SetUpdate(true);

        // 1. 回到起點並淡入
        _dragSequence.AppendCallback(ResetToStartVisual);
        if (_canvasGroup != null)
            _dragSequence.Append(_canvasGroup.DOFade(1f, _fadeInDuration));

        // 2. 模擬「按下並按住」（切換按下圖示 + 輕微縮小 + 停頓）
        _dragSequence.AppendCallback(SetPressedVisual);
        _dragSequence.Append(_pointerRect.DOScale(_pressedScale, 0.1f).SetEase(Ease.OutQuad));
        if (holdTime > 0f)
            _dragSequence.AppendInterval(holdTime);

        // 3. 拖拽移動（每一幀即時抓取起終點螢幕座標做插值，防止鏡頭或手牌移動造成偏移）
        float progress = 0f;
        _dragSequence.Append(
            DOTween.To(() => progress, value =>
            {
                progress = value;
                Vector2 start = _getStartScreenPos.Invoke();
                Vector2 end = _getEndScreenPos.Invoke();
                _pointerRect.position = Vector2.Lerp(start, end, progress);
            }, 1f, _dragDuration)
            .SetEase(_dragEase)
            .OnStart(() => progress = 0f)
        );

        // 4. 模擬「放開」並淡出
        _dragSequence.AppendCallback(SetNormalVisual);
        _dragSequence.Append(_pointerRect.DOScale(1f, 0.1f).SetEase(Ease.OutQuad));
        if (_canvasGroup != null)
            _dragSequence.Join(_canvasGroup.DOFade(0f, _fadeOutDuration));

        // 5. 循環間隔後重播
        if (_loopInterval > 0f)
            _dragSequence.AppendInterval(_loopInterval);

        _dragSequence.SetLoops(-1, LoopType.Restart);
    }

    public void Hide()
    {
        KillSequence();
        _getStartScreenPos = null;
        _getEndScreenPos = null;

        if (_canvasGroup != null) _canvasGroup.alpha = 0f;
        gameObject.SetActive(false);
    }

    private void ResetToStartVisual()
    {
        SetNormalVisual();
        _pointerRect.localScale = Vector3.one;

        if (_canvasGroup != null) _canvasGroup.alpha = 0f;
        if (_getStartScreenPos != null) _pointerRect.position = _getStartScreenPos.Invoke();
    }

    private void SetPressedVisual()
    {
        if (_pointerImage != null && _pressedSprite != null)
            _pointerImage.sprite = _pressedSprite;
    }

    private void SetNormalVisual()
    {
        if (_pointerImage != null && _normalSprite != null)
            _pointerImage.sprite = _normalSprite;
    }

    private void KillSequence()
    {
        if (_dragSequence != null)
        {
            _dragSequence.Kill();
            _dragSequence = null;
        }
    }
}