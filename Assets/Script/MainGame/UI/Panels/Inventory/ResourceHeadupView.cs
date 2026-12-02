using DG.Tweening;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ResourceHeadupView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    #region Resources
    [Header("Container References")]
    [SerializeField] private RectTransform _topRowContainer;    // morale, coin, popularity
    [SerializeField] private RectTransform _bottomRowContainer; // supply
    [SerializeField] private CanvasGroup _canvasGroup;

    [Header("Top Row (Upper) Positions")]
    [SerializeField] private Vector2 _topStandardPos = Vector2.zero;
    [SerializeField] private Vector2 _topSubtlePos = new Vector2(0, 100); // 往上藏

    [Header("Bottom Row (Bottom) Positions")]
    [SerializeField] private Vector2 _bottomStandardPos = Vector2.zero;
    [SerializeField] private Vector2 _bottomSubtlePos = new Vector2(0, -100); // 往下藏

    [Header("Animation Settings")]
    [SerializeField] private float _standardScale = 1.0f;
    [SerializeField] private float _subtleScale = 0.7f;
    [SerializeField] private float _transitionDuration = 0.3f;
    [SerializeField] private Ease _transitionEase = Ease.OutCubic;
    #endregion

    #region QuestPanel
    [Header("Quest Panel References")]
    [SerializeField] private RectTransform _questPanelRect;
    [SerializeField] private CanvasGroup _questCanvasGroup;
    [SerializeField] private HeadupHoverZone _questHoverZone;

    [Header("Quest Panel Positions")]
    [SerializeField] private Vector2 _questStandardPos = Vector2.zero;
    [SerializeField] private Vector2 _questSubtlePos = new Vector2(200, 0);
    #endregion

    // 資源面板判定
    public event Action OnPointerEntered;
    public event Action OnPointerExited;

    // 任務面板判定（獨立的 HeadupHoverZone）
    public event Action OnQuestPointerEntered;
    public event Action OnQuestPointerExited;

    // 兩組各自一條 Sequence，互不干擾
    private Sequence _resourceSequence;
    private Sequence _questSequence;

    private CanvasGroup Group => _canvasGroup ??= GetComponent<CanvasGroup>();


    private void OnEnable()
    {
        if (_questHoverZone == null) return;
        _questHoverZone.PointerEntered += HandleQuestZoneEntered;
        _questHoverZone.PointerExited += HandleQuestZoneExited;
    }

    private void OnDisable()
    {
        if (_questHoverZone == null) return;
        _questHoverZone.PointerEntered -= HandleQuestZoneEntered;
        _questHoverZone.PointerExited -= HandleQuestZoneExited;
    }
    private void OnDestroy()
    {
        _resourceSequence?.Kill();
        _questSequence?.Kill();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        OnPointerEntered?.Invoke();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        OnPointerExited?.Invoke();
    }
    private void HandleQuestZoneEntered() => OnQuestPointerEntered?.Invoke();
    private void HandleQuestZoneExited() => OnQuestPointerExited?.Invoke();


    #region Transitions
    public void TransitionResourcesTo(UIVisibilityHeadupMode mode, bool immediate = false)
    {
        _resourceSequence?.Kill();

        bool isStandard = mode == UIVisibilityHeadupMode.Standard;

        Vector2 targetTopPos = isStandard ? _topStandardPos : _topSubtlePos;
        Vector2 targetBottomPos = isStandard ? _bottomStandardPos : _bottomSubtlePos;
        float targetAlpha = isStandard ? 1f : 0.4f;

        if (immediate)
        {
            _topRowContainer.anchoredPosition = targetTopPos;
            _bottomRowContainer.anchoredPosition = targetBottomPos;
            Group.alpha = targetAlpha;
            return;
        }

        _resourceSequence = DOTween.Sequence();
        _resourceSequence.Join(_topRowContainer.DOAnchorPos(targetTopPos, _transitionDuration).SetEase(_transitionEase));
        _resourceSequence.Join(_bottomRowContainer.DOAnchorPos(targetBottomPos, _transitionDuration).SetEase(_transitionEase));
        _resourceSequence.Join(Group.DOFade(targetAlpha, _transitionDuration).SetEase(_transitionEase));
    }

    public void TransitionQuestTo(UIVisibilityHeadupMode mode, bool immediate = false)
    {
        if (_questPanelRect == null || _questCanvasGroup == null) return;

        _questSequence?.Kill();

        bool isStandard = mode == UIVisibilityHeadupMode.Standard;

        Vector2 targetQuestPos = isStandard ? _questStandardPos : _questSubtlePos;
        float targetQuestAlpha = isStandard ? 1f : 0.2f;

        if (immediate)
        {
            _questPanelRect.anchoredPosition = targetQuestPos;
            _questCanvasGroup.alpha = targetQuestAlpha;
            return;
        }

        _questSequence = DOTween.Sequence();
        _questSequence.Join(_questPanelRect.DOAnchorPos(targetQuestPos, _transitionDuration).SetEase(_transitionEase));
        _questSequence.Join(_questCanvasGroup.DOFade(targetQuestAlpha, _transitionDuration).SetEase(_transitionEase));
    }
    #endregion
}
