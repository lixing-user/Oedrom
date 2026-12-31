using DG.Tweening;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class HandCardDeckLayout : MonoBehaviour
{
    #region Fields
    [Header("HorizontalLayoutGroup Equivalent Settings")]
    [SerializeField] private bool _controlChildWidth = true;
    [SerializeField] private bool _controlChildHeight = true;
    [SerializeField] private bool _useChildScaleWidth = true;
    [SerializeField] private bool _useChildScaleHeight = false;
    [SerializeField] private bool _childForceExpandWidth = false;
    [SerializeField] private bool _childForceExpandHeight = false;
    [SerializeField] private bool _reverseArrangement = false;
    [Tooltip("同物件上有 HorizontalLayoutGroup（可停用）時，沿用該場景原本的勾選設定")]
    [SerializeField] private bool _copySettingsFromLayoutGroup = true;

    [Tooltip("不論張數，整排手牌的中點都固定在 SetLayoutConfig 傳入的 centerX")]
    [SerializeField] private bool _keepGroupCentered = true;

    [Header("Dynamic Spacing Settings")]
    [SerializeField] private int _maxUncompressedCards = 6;
    [SerializeField] private float _relayoutDuration = 0.25f;

    [Header("Card Entrance Animation")]
    [SerializeField] private float _popInDuration = 0.22f;          // 畫面中心彈出時長
    [SerializeField] private float _showcaseHoldDuration = 0.45f;   // 中心停頓讓玩家看清卡牌
    [SerializeField] private float _flyToHandDuration = 0.35f;      // 飛入手牌槽位時長
    [SerializeField] private float _showcaseScale = 1.2f;           // 中心展示倍率（以畫面原始比例計）
    [SerializeField] private float _batchStagger = 0.12f;           // 同幀連抽時的錯開間隔
    [SerializeField] private float _batchSpreadX = 120f;            // 同幀連抽時在中心橫向錯開距離
    #endregion

    #region State
    private RectTransform _deckRect;
    private RectTransform _rootCanvasRect;
    private bool _initialized;

    // 直接沿用與 HorizontalLayoutGroup 相同的參數
    private float _defaultSpacing = 75f;
    private RectOffset _padding;
    private float _centerX;
    private TextAnchor _childAlignment = TextAnchor.MiddleCenter;

    private readonly List<Transform> _orderedCards = new();
    private readonly HashSet<Transform> _entranceCards = new();
    private readonly Dictionary<Transform, Vector3> _baseScales = new();
    private readonly Dictionary<Transform, float> _baseLocalZ = new();

    private int _lastAddFrame = -1;
    private int _addBatchIndex = 0;

    public event Action OnLayoutReady;
    #endregion

    #region Unity Lifecycle
    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnDestroy()
    {
        Clear();
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;

        _deckRect = GetComponent<RectTransform>();
        Canvas parentCanvas = GetComponentInParent<Canvas>();
        if (parentCanvas != null)
            _rootCanvasRect = parentCanvas.rootCanvas.GetComponent<RectTransform>();

        // RectOffset 不能在欄位初始化時 new，放在這裡避免尚未 SetLayoutConfig 就排版時 NRE
        _padding ??= new RectOffset();

        if (_copySettingsFromLayoutGroup && TryGetComponent(out HorizontalLayoutGroup group))
        {
            _controlChildWidth = group.childControlWidth;
            _controlChildHeight = group.childControlHeight;
            _useChildScaleWidth = group.childScaleWidth;
            _useChildScaleHeight = group.childScaleHeight;
            _childForceExpandWidth = group.childForceExpandWidth;
            _childForceExpandHeight = group.childForceExpandHeight;
            _reverseArrangement = group.reverseArrangement;
        }

        _initialized = true;
    }
    #endregion

    #region Public API
    /// <summary>
    /// 直接套用與原本 HorizontalLayoutGroup 完全相同的 spacing / padding / childAlignment
    /// </summary>
    public void SetLayoutConfig(
        float defaultSpacing,
        RectOffset padding,
        TextAnchor childAlignment,
        bool relayoutImmediately = false,
        float centerX = 0f)
    {
        EnsureInitialized();
        _defaultSpacing = defaultSpacing;
        _padding = padding ?? new RectOffset();
        _childAlignment = childAlignment;
        _centerX = centerX;

        if (relayoutImmediately)
            Relayout(animate: false);
    }

    public void AddCardWithEntrance(Transform cardTransform)
    {
        if (cardTransform == null) return;
        EnsureInitialized();

        RegisterCardTransform(cardTransform);

        if (Time.frameCount != _lastAddFrame)
        {
            _lastAddFrame = Time.frameCount;
            _addBatchIndex = 0;
        }
        int batchIndex = _addBatchIndex++;

        Relayout(animate: true, exclude: cardTransform);
        PlayCardEntranceAnimation(cardTransform, batchIndex);
    }

    public void AddCardImmediate(Transform cardTransform)
    {
        if (cardTransform == null) return;
        EnsureInitialized();

        RegisterCardTransform(cardTransform);
    }

    public void RemoveCard(Transform cardTransform, bool animate = true)
    {
        if (cardTransform == null) return;

        cardTransform.DOKill();
        _orderedCards.Remove(cardTransform);
        _entranceCards.Remove(cardTransform);
        _baseScales.Remove(cardTransform);
        _baseLocalZ.Remove(cardTransform);

        Relayout(animate);
    }

    public void Clear()
    {
        foreach (var card in _orderedCards)
        {
            if (card != null) card.DOKill();
        }
        _orderedCards.Clear();
        _entranceCards.Clear();
        _baseScales.Clear();
        _baseLocalZ.Clear();
    }

    public bool IsPlayingEntrance(Transform cardTransform) => _entranceCards.Contains(cardTransform);

    public void Relayout(bool animate, Transform exclude = null)
    {
        EnsureInitialized();
        _orderedCards.RemoveAll(c => c == null);

        int count = _orderedCards.Count;
        if (count == 0)
        {
            OnLayoutReady?.Invoke();
            return;
        }

        Vector3[] targetPositions = CalculateAllCardLocalPositions();

        for (int i = 0; i < count; i++)
        {
            Transform card = _orderedCards[i];
            if (card == exclude || _entranceCards.Contains(card))
                continue;

            Vector3 targetPos = targetPositions[i];
            Vector3 targetScale = GetBaseScale(card);
            card.DOKill();

            if (animate)
            {
                card.DOLocalMove(targetPos, _relayoutDuration)
                    .SetEase(Ease.OutCubic)
                    .SetUpdate(true)
                    .SetLink(card.gameObject);

                card.DOScale(targetScale, _relayoutDuration)
                    .SetEase(Ease.OutCubic)
                    .SetUpdate(true)
                    .SetLink(card.gameObject);
            }
            else
            {
                card.localPosition = targetPos;
                card.localScale = targetScale;
            }
        }

        OnLayoutReady?.Invoke();
    }
    #endregion

    #region Entrance Animation
    private void PlayCardEntranceAnimation(Transform cardTransform, int batchIndex)
    {
        cardTransform.DOKill();
        _entranceCards.Add(cardTransform);

        Vector3 baseScale = GetBaseScale(cardTransform);
        float baseZ = GetBaseLocalZ(cardTransform);

        // 1. 取得畫面中心點（換算為 HandCardDeck 本地座標，保留原本 Z 軸）
        Vector3 centerLocalPos = GetScreenCenterInDeckLocalSpace(baseZ);

        float spreadOffsetX = (batchIndex == 0)
            ? 0f
            : ((batchIndex % 2 == 1 ? 1 : -1) * Mathf.Ceil(batchIndex * 0.5f) * _batchSpreadX);
        centerLocalPos.x += spreadOffsetX;

        // 2. 以卡牌原本的 baseScale 為基準補償容器縮放，避免覆寫 3D 卡牌原始尺寸
        float deckScale = _deckRect != null ? Mathf.Max(Mathf.Abs(_deckRect.localScale.x), 0.01f) : 1f;
        Vector3 compensatedShowcaseScale = baseScale * (_showcaseScale / deckScale);

        // 3. 初始狀態
        cardTransform.localPosition = centerLocalPos;
        cardTransform.localScale = Vector3.zero;
        cardTransform.SetAsLastSibling();

        float delay = batchIndex * _batchStagger;

        Sequence seq = DOTween.Sequence()
            .SetTarget(cardTransform)
            .SetUpdate(true)
            .SetLink(cardTransform.gameObject);

        if (delay > 0f)
            seq.AppendInterval(delay);

        // 階段一：中心彈出
        seq.Append(cardTransform.DOScale(compensatedShowcaseScale, _popInDuration).SetEase(Ease.OutBack));

        // 階段二：停頓展示
        seq.AppendInterval(_showcaseHoldDuration);

        // 階段三：起飛瞬間重算最新槽位，飛入手牌並縮回 baseScale
        seq.AppendCallback(() =>
        {
            int latestIndex = _orderedCards.IndexOf(cardTransform);
            if (latestIndex < 0) return;

            Vector3[] positions = CalculateAllCardLocalPositions();
            Vector3 targetPos = positions[latestIndex];
            cardTransform.SetSiblingIndex(latestIndex);

            cardTransform.DOLocalMove(targetPos, _flyToHandDuration)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true)
                .SetLink(cardTransform.gameObject);

            cardTransform.DOScale(baseScale, _flyToHandDuration)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true)
                .SetLink(cardTransform.gameObject);
        });

        seq.AppendInterval(_flyToHandDuration);
        seq.OnComplete(() =>
        {
            _entranceCards.Remove(cardTransform);
            OnLayoutReady?.Invoke();
        });
        seq.OnKill(() => _entranceCards.Remove(cardTransform));
    }

    private Vector3 GetScreenCenterInDeckLocalSpace(float preserveZ)
    {
        if (_rootCanvasRect == null || _deckRect == null)
            return new Vector3(0f, 0f, preserveZ);

        Vector3 canvasCenterWorld = _rootCanvasRect.TransformPoint(_rootCanvasRect.rect.center);
        Vector3 localPos = _deckRect.InverseTransformPoint(canvasCenterWorld);
        localPos.z = preserveZ;
        return localPos;
    }
    #endregion

    #region Layout Math (1:1 還原 HorizontalLayoutGroup)
    private void RegisterCardTransform(Transform cardTransform)
    {
        if (!_baseScales.ContainsKey(cardTransform))
            _baseScales[cardTransform] = cardTransform.localScale;

        if (!_baseLocalZ.ContainsKey(cardTransform))
            _baseLocalZ[cardTransform] = cardTransform.localPosition.z;

        if (!_orderedCards.Contains(cardTransform))
            _orderedCards.Add(cardTransform);
    }

    private struct ChildSize
    {
        public float Min, Preferred, Flexible, Scale;
    }

    // 對應 HorizontalOrVerticalLayoutGroup.GetChildSizes（axis: 0 = 寬, 1 = 高）
    private ChildSize GetChildSize(Transform card, int axis)
    {
        bool control = axis == 0 ? _controlChildWidth : _controlChildHeight;
        bool useScale = axis == 0 ? _useChildScaleWidth : _useChildScaleHeight;
        bool forceExpand = axis == 0 ? _childForceExpandWidth : _childForceExpandHeight;

        ChildSize size = new ChildSize { Scale = useScale ? GetBaseScale(card)[axis] : 1f };

        if (card is RectTransform rt)
        {
            if (control)
            {
                size.Min = LayoutUtility.GetMinSize(rt, axis);
                size.Preferred = LayoutUtility.GetPreferredSize(rt, axis);
                size.Flexible = LayoutUtility.GetFlexibleSize(rt, axis);
            }
            else
            {
                size.Min = size.Preferred = rt.sizeDelta[axis];
            }
        }

        if (forceExpand)
            size.Flexible = Mathf.Max(size.Flexible, 1f);

        return size;
    }

    private Vector3[] CalculateAllCardLocalPositions()
    {
        int count = _orderedCards.Count;
        Vector3[] result = new Vector3[count];
        if (count == 0 || _deckRect == null) return result;

        Rect rect = _deckRect.rect;
        float alignX = GetHorizontalAlignmentFactor(_childAlignment);
        float alignY = GetVerticalAlignmentFactor(_childAlignment);

        ChildSize[] widths = new ChildSize[count];
        float sumMin = 0f, sumPreferred = 0f, sumFlexible = 0f;

        for (int i = 0; i < count; i++)
        {
            widths[i] = GetChildSize(_orderedCards[i], 0);
            sumMin += widths[i].Min * widths[i].Scale;
            sumPreferred += widths[i].Preferred * widths[i].Scale;
            sumFlexible += widths[i].Flexible * widths[i].Scale;
        }

        float spacing = CalculateCurrentSpacing(count, sumPreferred / count);
        float fixedSize = _padding.horizontal + spacing * (count - 1);
        float totalMin = fixedSize + sumMin;
        float totalPreferred = Mathf.Max(totalMin, fixedSize + sumPreferred);

        // 重點：只有「放得下」時才依對齊方式置中；超出時一律從 padding.left 往右排
        float cursorX = _padding.left;
        float flexMultiplier = 0f;
        float surplus = rect.width - totalPreferred;
        if (surplus > 0f)
        {
            // 置中靠攏時不做水平 Force Expand，否則牌越少反而攤得越開
            if (sumFlexible > 0f && !_keepGroupCentered) flexMultiplier = surplus / sumFlexible;
            else cursorX += surplus * alignX;
        }

        float minMaxLerp = 0f;
        if (!Mathf.Approximately(totalMin, totalPreferred))
            minMaxLerp = Mathf.Clamp01((rect.width - totalMin) / (totalPreferred - totalMin));

        float innerHeight = rect.height - _padding.vertical;

        for (int n = 0; n < count; n++)
        {
            int i = _reverseArrangement ? count - 1 - n : n;
            Transform card = _orderedCards[i];
            RectTransform rt = card as RectTransform;
            Vector2 pivot = rt != null ? rt.pivot : new Vector2(0.5f, 0.5f);

            ChildSize w = widths[i];
            ChildSize h = GetChildSize(card, 1);

            float cellWidth = Mathf.Lerp(w.Min, w.Preferred, minMaxLerp) + w.Flexible * flexMultiplier;
            float cellHeight = Mathf.Clamp(innerHeight, h.Min, h.Flexible > 0f ? rect.height : h.Preferred);

            float width = cellWidth;
            float height = cellHeight;
            if (rt != null)
            {
                if (_controlChildWidth)
                    rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, cellWidth);
                else
                    width = rt.sizeDelta.x;

                if (_controlChildHeight)
                    rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, cellHeight);
                else
                    height = rt.sizeDelta.y;
            }

            float left = cursorX + (cellWidth - width) * alignX;
            float top = _padding.top + (innerHeight - cellHeight * h.Scale) * alignY
                        + (cellHeight - height) * alignY;

            result[i] = new Vector3(
                rect.xMin + left + width * pivot.x * w.Scale,
                rect.yMax - top - height * (1f - pivot.y) * h.Scale,
                GetBaseLocalZ(card));

            cursorX += cellWidth * w.Scale + spacing;
        }

        if (_keepGroupCentered)
        {
            float shift = _centerX - (result[0].x + result[count - 1].x) * 0.5f;
            for (int i = 0; i < count; i++)
                result[i].x += shift;
        }

        return result;
    }

    private float CalculateCurrentSpacing(int cardCount, float averageWidth)
    {
        if (cardCount <= _maxUncompressedCards)
            return _defaultSpacing;

        float targetSpacingRatio;
        if (cardCount <= 8)
        {
            float t = (cardCount - 6f) / (8f - 6f);
            targetSpacingRatio = Mathf.Lerp(1f, 65f / 95f, t);
        }
        else if (cardCount <= 10)
        {
            float t = (cardCount - 8f) / (10f - 8f);
            targetSpacingRatio = Mathf.Lerp(65f / 95f, 53.5f / 95f, t);
        }
        else
        {
            float t = (cardCount - 10f) / 4f;
            targetSpacingRatio = Mathf.Lerp(53.5f / 95f, 40f / 95f, Mathf.Clamp01(t));
        }

        // 壓縮「卡距 = 寬度 + spacing」而非 spacing 本身，負值 spacing 才不會越多張越鬆
        return (averageWidth + _defaultSpacing) * targetSpacingRatio - averageWidth;
    }

    private Vector3 GetBaseScale(Transform card)
    {
        return _baseScales.TryGetValue(card, out Vector3 scale) ? scale : card.localScale;
    }

    private float GetBaseLocalZ(Transform card)
    {
        return _baseLocalZ.TryGetValue(card, out float z) ? z : card.localPosition.z;
    }

    private static float GetHorizontalAlignmentFactor(TextAnchor anchor)
    {
        return anchor switch
        {
            TextAnchor.UpperLeft or TextAnchor.MiddleLeft or TextAnchor.LowerLeft => 0f,
            TextAnchor.UpperCenter or TextAnchor.MiddleCenter or TextAnchor.LowerCenter => 0.5f,
            _ => 1f
        };
    }

    private static float GetVerticalAlignmentFactor(TextAnchor anchor)
    {
        return anchor switch
        {
            TextAnchor.UpperLeft or TextAnchor.UpperCenter or TextAnchor.UpperRight => 0f,
            TextAnchor.MiddleLeft or TextAnchor.MiddleCenter or TextAnchor.MiddleRight => 0.5f,
            _ => 1f
        };
    }
    #endregion
}