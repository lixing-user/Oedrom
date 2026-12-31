using ChessPieceCardProduction;
using DG.Tweening;
using System;
using System.Collections.Generic;
using Systems.SceneManagement;
using UnityEngine;
using Zenject;

// Interfaces Layer
public class HandCardContainer : MonoBehaviour, IHandCardContainer
{
    [Inject] private ICardSpawner _cardSpawner;
    [Inject] private ICardInputManager _inputManager;

    #region Fields
    [SerializeField] public GameObject handCardDeck;
    [SerializeField] private HandCardDeckLayout _deckLayout;
    [SerializeField] private bool use2DUI = true;

    [Header("Mode Layout Settings (取代原本 HorizontalLayoutGroup.padding)")]
    [SerializeField] private float _spacingCentered = 75f; // 手牌在畫面中央時的間距
    [SerializeField] private float _spacingBottomRight = 70f; // 手牌在畫面右下角時的間距

    [SerializeField] private float _centerXCentered = 0f; // 中央模式的手牌中點 X（HandCardDeck 本地座標）
    [SerializeField] private float _centerXBottomRight = -407.5f; // 右下模式的手牌中點 X（從右下錨點起算，縮放前）

    [Header("Visibility Settings")]
    [SerializeField] private float _yStandard = 0f; // 手牌在畫面中時的 Y 座標（相對於父物件右下角），用於顯示手牌 UI
    [SerializeField] private float _ySubtle = -125f; // 手牌在畫面右下角時的 Y 座標（相對於父物件右下角），用於隱藏手牌 UI
    [SerializeField] private float _transitionDuration = 0.3f; // 手牌 UI 位置/縮放過渡動畫的持續時間
    [SerializeField] private Ease _transitionEase = Ease.OutCubic;
    #endregion

    #region Properties
    private RectTransform _handCardDeckRect;
    private Sequence _transition;
    private HandDisplayMode? _displayMode;  // null 代表尚未設定過模式
    private float _targetY;

    public event Action OnVisualLayoutReady;

    private readonly Dictionary<CardID, CardFacade> _cardViews = new();

    private bool ShouldDim => _inputManager.DimWhenDisabled && !_inputManager.IsCardInputEnabled;
    #endregion

    #region Unity Lifecycle
    private void Awake()
    {
        if (handCardDeck == null)
            handCardDeck = GameObject.Find("HandCardDeck");
        if (handCardDeck != null)
        {
            _handCardDeckRect = handCardDeck.GetComponent<RectTransform>();
            if (_deckLayout == null)
                _deckLayout = handCardDeck.GetComponent<HandCardDeckLayout>();
        }

        if (_deckLayout != null)
            _deckLayout.OnLayoutReady += HandleDeckLayoutReady;
    }

    private void Start()
    {
        _deckLayout?.Relayout(animate: false);
        _inputManager.OnCardInputEnabledChanged += HandleInputEnabledChanged;
    }

    private void OnDestroy()
    {
        _transition?.Kill();

        if (_deckLayout != null)
            _deckLayout.OnLayoutReady -= HandleDeckLayoutReady;

        if (_inputManager != null)
            _inputManager.OnCardInputEnabledChanged -= HandleInputEnabledChanged;
    }

#if UNITY_EDITOR
    // Play 模式中修改 Inspector 數值時立即套用（SetHandMode 在模式沒變時不會重排）
    private bool _settingsDirty;

    private void OnValidate() => _settingsDirty = true;

    private void Update()
    {
        if (!_settingsDirty) return;
        _settingsDirty = false;

        if (_handCardDeckRect != null && _displayMode != null)
            TransitionLayout(immediate: true);
    }
#endif

    private void HandleDeckLayoutReady() => OnVisualLayoutReady?.Invoke();

    private void HandleInputEnabledChanged(bool enabled)
    {
        foreach (var f in _cardViews.Values)
            if (f != null) f.SetDimmed(ShouldDim);
    }
    #endregion

    #region Card Management
    public void AddCard(HandCard handCard)
    {
        if (AddCardInternal(handCard, out CardFacade cardFacade))
        {
            _deckLayout?.AddCardWithEntrance(cardFacade.transform);
        }
    }

    public bool AddCardInternal(HandCard handCard, out CardFacade cardFacade)
    {
        cardFacade = null;
        if (_cardViews.ContainsKey(handCard.CardId))
        {
            Debug.LogWarning($"卡牌 {handCard.CardId} 已存在於 UI 中");
            return false;
        }

        GameMode mode = use2DUI ? GameMode.Mode2D : GameMode.Mode3D;

        cardFacade = _cardSpawner.SpawnCardView(handCard, mode);
        cardFacade.transform.SetParent(handCardDeck.transform, false);

        _cardViews[handCard.CardId] = cardFacade;
        cardFacade.SetDimmed(ShouldDim, immediate: true);
        return true;
    }

    public void RemoveCard(CardID cardId)
    {
        if (_cardViews.TryGetValue(cardId, out CardFacade cardFacade))
        {
            _cardViews.Remove(cardId);

            if (cardFacade != null)
            {
                _deckLayout?.RemoveCard(cardFacade.transform, animate: true);
                cardFacade.gameObject.SetActive(false);
                Destroy(cardFacade.gameObject);
            }
        }
    }

    public void RefreshAllCards(IReadOnlyList<HandCard> handCards)
    {
        ClearAllCardsInternal();

        foreach (var handCard in handCards)
        {
            if (AddCardInternal(handCard, out CardFacade cardFacade))
                _deckLayout?.AddCardImmediate(cardFacade.transform);
        }

        _deckLayout?.Relayout(animate: false);
    }

    public void ClearAllCards()
    {
        ClearAllCardsInternal();
        OnVisualLayoutReady?.Invoke();
    }

    private void ClearAllCardsInternal()
    {
        _deckLayout?.Clear();

        foreach (var cardFacade in _cardViews.Values)
        {
            if (cardFacade != null)
            {
                cardFacade.gameObject.SetActive(false);
                Destroy(cardFacade.gameObject);
            }
        }
        _cardViews.Clear();
    }
    #endregion

    #region Query Methods
    public CardFacade GetCardFacade(CardID cardId)
    {
        _cardViews.TryGetValue(cardId, out var cardFacade);
        return cardFacade;
    }

    public IEnumerable<CardFacade> GetAllCardFacades()
    {
        return _cardViews.Values;
    }
    #endregion

    #region Layout Management
    public void SetHandMode(HandDisplayMode mode)
    {
        if (_displayMode == mode) return;

        _displayMode = mode;
        TransitionLayout();
    }

    public void SetVisibilityMode(UIVisibilityHeadupMode mode, bool immediate = false)
    {
        _targetY = (mode == UIVisibilityHeadupMode.Standard) ? _yStandard : _ySubtle;
        TransitionLayout(immediate);
    }

    private void TransitionLayout(bool immediate = false)
    {
        _transition?.Kill();

        // 1. 記錄手牌目前在畫面上的位置與縮放（起點）
        Vector3 fromCenter = GetCardsCenter();
        Vector3 fromScale = _handCardDeckRect.localScale;

        // 2. 先套用目標版面，量出終點
        ApplyTargetLayout();
        if (immediate) return;

        Vector3 toCenter = GetCardsCenter();
        Vector3 toPos = _handCardDeckRect.localPosition;
        Vector3 toScale = _handCardDeckRect.localScale;

        // 3. 把容器移回「手牌看起來還在原地」的位置，再補間到終點
        _handCardDeckRect.localPosition = fromCenter - (toCenter - toPos) * (fromScale.x / toScale.x);
        _handCardDeckRect.localScale = fromScale;

        _transition = DOTween.Sequence()
            .Join(_handCardDeckRect.DOLocalMove(toPos, _transitionDuration).SetEase(_transitionEase))
            .Join(_handCardDeckRect.DOScale(toScale, _transitionDuration).SetEase(_transitionEase))
            .SetUpdate(true);
    }

    // 手牌中心點（以 handCardDeck 父物件為座標系）；排除正在畫面中心展示中的新卡，避免拉偏中心點
    private Vector3 GetCardsCenter()
    {
        Vector3 sum = Vector3.zero;
        int count = 0;

        foreach (var card in _cardViews.Values)
        {
            if (card == null || card.transform.parent != _handCardDeckRect) continue;
            if (_deckLayout != null && _deckLayout.IsPlayingEntrance(card.transform)) continue;

            sum += _handCardDeckRect.parent.InverseTransformPoint(card.transform.position);
            count++;
        }

        return count > 0 ? sum / count : _handCardDeckRect.localPosition;
    }

    private void ApplyTargetLayout()
    {
        Vector2 anchoredPos_Centered = Vector2.zero;
        Vector3 localScale_Centered = Vector3.one;
        RectOffset padding_Centered = new RectOffset(-140, 0, 0, -350);

        Vector2 anchoredPos_BottomRight = Vector2.zero;
        Vector3 localScale_BottomRight = new Vector3(0.65f, 0.65f, 0.65f);
        RectOffset padding_BottomRight = new RectOffset(-715, 0, 0, -20);

        switch (_displayMode)
        {
            case HandDisplayMode.Centered:
                _handCardDeckRect.anchorMin = new Vector2(0.5f, 0.5f);
                _handCardDeckRect.anchorMax = new Vector2(0.5f, 0.5f);
                _handCardDeckRect.pivot = new Vector2(0.5f, 0.5f);
                _handCardDeckRect.anchoredPosition = anchoredPos_Centered;
                _handCardDeckRect.localScale = localScale_Centered;
                _deckLayout?.SetLayoutConfig(
                    _spacingCentered,
                    padding_Centered,
                    TextAnchor.MiddleCenter,
                    relayoutImmediately: true,
                    centerX: _centerXCentered);
                break;

            case HandDisplayMode.BottomRight:
                _handCardDeckRect.anchorMin = new Vector2(1f, 0f);
                _handCardDeckRect.anchorMax = new Vector2(1f, 0f);
                _handCardDeckRect.pivot = new Vector2(1f, 0f);
                _handCardDeckRect.anchoredPosition = anchoredPos_BottomRight;
                _handCardDeckRect.localScale = localScale_BottomRight;
                _deckLayout?.SetLayoutConfig(
                    _spacingBottomRight,
                    padding_BottomRight,
                    TextAnchor.LowerCenter,
                    relayoutImmediately: true,
                    centerX: _centerXBottomRight);
                break;
        }

        // Y 軸一律以目前的可見度為準
        _handCardDeckRect.anchoredPosition = new Vector2(_handCardDeckRect.anchoredPosition.x, _targetY);
    }
    #endregion
}

public interface IHandCardContainer
{
    void AddCard(HandCard handCard);
    void RemoveCard(CardID cardId);
    void RefreshAllCards(IReadOnlyList<HandCard> handCards);
    void ClearAllCards();

    void SetHandMode(HandDisplayMode mode);
    void SetVisibilityMode(UIVisibilityHeadupMode mode, bool immediate = false);

    CardFacade GetCardFacade(CardID cardId);
    IEnumerable<CardFacade> GetAllCardFacades();
    event Action OnVisualLayoutReady;
}