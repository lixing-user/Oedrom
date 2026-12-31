using DG.Tweening;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PieceInfoView : MonoBehaviour
{
    [Header("GameObject")]
    [SerializeField] private GameObject panel;
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private RectTransform _panelRect;

    [Header("Property")]
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text positionText;
    [SerializeField] private TMP_Text terrainText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Image iconImage;

    [Header("Event Status List")]
    [SerializeField] private Transform _statusContainer;
    [SerializeField] private StatusItemView _statusItemPrefab;

    [Header("Animation Settings")]
    [SerializeField] private float _transitionDuration = 0.3f;
    [SerializeField] private Ease _transitionEase = Ease.OutCubic;

    [Header("Position Settings")]
    [SerializeField] private Vector2 _standardPos = Vector2.zero;
    [SerializeField] private Vector2 _subtlePos = new Vector2(-200, 0);

    private readonly List<StatusItemView> _activeStatusItems = new List<StatusItemView>();
    private Sequence _activeSequence;
    private bool _isShown;

    public event Action OnRightClickRequested;

    void Awake()
    {
        Hide(immediate: true);
    }

    void Update()
    {
        if (_isShown && Input.GetMouseButtonDown(1) && _canvasGroup != null && _canvasGroup.alpha > 0)
        {
            OnRightClickRequested?.Invoke();
        }
    }

    void OnDestroy()
    {
        if (_activeSequence != null)
        {
            _activeSequence.Kill();
            _activeSequence = null;
        }
    }

    public void Show()
    {
        if (_canvasGroup == null || _panelRect == null) return;

        // 已經在顯示狀態時不重播滑入動畫，直接保留面板呈現新內容
        if (_isShown) return;
        _isShown = true;

        _canvasGroup.interactable = true;
        _canvasGroup.blocksRaycasts = true;

        _activeSequence?.Kill();
        _activeSequence = DOTween.Sequence().SetUpdate(true);
        _activeSequence.Join(_canvasGroup.DOFade(1f, _transitionDuration));
        _activeSequence.Join(_panelRect.DOAnchorPos(_standardPos, _transitionDuration));
        _activeSequence.SetEase(_transitionEase);
    }

    public void Hide(bool immediate = false)
    {
        if (_canvasGroup == null || _panelRect == null) return;

        _isShown = false;
        _canvasGroup.interactable = false;
        _canvasGroup.blocksRaycasts = false;

        _activeSequence?.Kill();

        if (immediate)
        {
            _canvasGroup.alpha = 0f;
            _panelRect.anchoredPosition = _subtlePos;
            return;
        }

        _activeSequence = DOTween.Sequence().SetUpdate(true);
        _activeSequence.Join(_canvasGroup.DOFade(0f, _transitionDuration));
        _activeSequence.Join(_panelRect.DOAnchorPos(_subtlePos, _transitionDuration));
        _activeSequence.SetEase(_transitionEase);
    }

    public void UpdatePieceInfo(
        string pieceName,
        Sprite icon,
        string position,
        string terrain,
        string subInfo = null)
    {
        if (nameText != null) nameText.text = pieceName;
        if (iconImage != null) iconImage.sprite = icon;

        SetOptionalText(positionText, string.IsNullOrEmpty(position) ? null : $"位置：{position}");
        SetOptionalText(terrainText, string.IsNullOrEmpty(terrain) ? null : $"地形：{terrain}");
        SetOptionalText(statusText, subInfo);
    }

    public void UpdateStatuses(List<EventStatusUIData> statuses)
    {
        if (_statusContainer == null) return;

        foreach (Transform child in _statusContainer)
        {
            Destroy(child.gameObject);
        }
        _activeStatusItems.Clear();

        if (statuses == null || statuses.Count == 0 || _statusItemPrefab == null)
            return;

        foreach (var statusData in statuses)
        {
            var newItem = Instantiate(_statusItemPrefab, _statusContainer);
            newItem.Setup(statusData);
            _activeStatusItems.Add(newItem);
        }
    }

    private void SetOptionalText(TMP_Text target, string content)
    {
        if (target == null) return;

        bool hasContent = !string.IsNullOrEmpty(content);
        target.gameObject.SetActive(hasContent);
        if (hasContent)
        {
            target.text = content;
        }
    }
}