using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class HoverTooltipView : MonoBehaviour
{
    #region Field & Property
    [Header("Tooltip Panel（Overlay Canvas 底下的面板）")]
    [SerializeField] private RectTransform _panel;
    [SerializeField] private TMP_Text _labelText;
    [SerializeField] private TMP_Text _valueText;
    [Tooltip("必須與 Panel 在同一個物件上；該物件需要 CanvasGroup，且預設要是啟用狀態")]
    [SerializeField] private PanelView _panelView;

    [Header("Position")]
    [Tooltip("相對滑鼠的偏移（參考解析度像素，會乘上 canvas.scaleFactor）")]
    [SerializeField] private Vector2 _cursorOffset = new Vector2(16f, 16f);
    [Tooltip("與螢幕邊緣保留的距離（參考解析度像素）")]
    [SerializeField] private float _screenPadding = 8f;

    private readonly HashSet<ITooltipTarget> _targets = new HashSet<ITooltipTarget>();

    private Canvas _rootCanvas;
    private ITooltipTarget _hovered;
    private bool _suppressed;
    private bool _shown;
    private bool _contentDirty;

    // 重複使用，避免 hover 期間每幀產生 GC
    private readonly List<RaycastResult> _raycastResults = new List<RaycastResult>();
    private PointerEventData _pointerData;
    #endregion

    #region Unity Lifecycle
    private void Awake()
    {
        if (_panel == null || _valueText == null || _panelView == null)
        {
            Debug.LogError("[HoverTooltipView] 缺少 Panel、ValueText 或 PanelView 參考，已停用", this);
            enabled = false;
            return;
        }

        var canvas = _panel.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("[HoverTooltipView] Panel 不在任何 Canvas 底下，已停用", this);
            enabled = false;
            return;
        }

        _rootCanvas = canvas.rootCanvas;
        if (_rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            Debug.LogWarning("[HoverTooltipView] 定位邏輯是為 Screen Space - Overlay 寫的，其他模式位置會不準", this);
        }

        MakeNonBlocking();
    }

    private void OnDisable()
    {
        _hovered = null;
        HidePanel();
    }

    private void OnDestroy()
    {
        foreach (var target in _targets)
        {
            UnsubscribeTarget(target);
        }
        _targets.Clear();
    }

    private void LateUpdate()
    {
        // 介面型別不會觸發 UnityEngine.Object 的 == null 多載，需補上底層物件存活檢查
        if (_hovered is UnityEngine.Object unityObj && unityObj == null)
        {
            _hovered = null;
        }

        // 只有 3D 目標（!IsUI）才受 uGUI 遮擋；2D UI 目標直接顯示
        bool blockedByUI = _hovered != null && !_hovered.IsUI && IsPointerOverUI();
        bool shouldShow = _hovered != null && !_suppressed && !blockedByUI;

        if (!shouldShow)
        {
            HidePanel();
            return;
        }

        if (!_shown || _contentDirty) ApplyContent();

        UpdatePosition(Input.mousePosition);
    }
    #endregion

    #region Public API
    /// <summary>註冊 Tooltip 目標（冪等，重複呼叫安全）。</summary>
    public void Register(ITooltipTarget target)
    {
        if (target == null || !_targets.Add(target)) return;

        target.OnHoverEntered += HandleHoverEntered;
        target.OnHoverExited += HandleHoverExited;
        target.OnContentChanged += HandleContentChanged;

        if (target.IsHovered)
        {
            _hovered = target;
            _contentDirty = true;
        }
    }

    /// <summary>取消註冊 Tooltip 目標。</summary>
    public void Unregister(ITooltipTarget target)
    {
        if (target == null || !_targets.Remove(target)) return;

        UnsubscribeTarget(target);

        if (_hovered == target)
        {
            _hovered = null;
            HidePanel();
        }
    }

    /// <summary>拖曳卡牌 / 棋子時由 Presenter 設為 true，暫時隱藏 Tooltip。</summary>
    public void SetSuppressed(bool suppressed)
    {
        _suppressed = suppressed;
    }
    #endregion

    #region Hover Events
    private void UnsubscribeTarget(ITooltipTarget target)
    {
        target.OnHoverEntered -= HandleHoverEntered;
        target.OnHoverExited -= HandleHoverExited;
        target.OnContentChanged -= HandleContentChanged;
    }

    private void HandleHoverEntered(ITooltipTarget target)
    {
        _hovered = target;
        _contentDirty = true;
    }

    private void HandleHoverExited(ITooltipTarget target)
    {
        if (_hovered == target) _hovered = null;
    }

    private void HandleContentChanged(ITooltipTarget target)
    {
        if (_hovered == target) _contentDirty = true;
    }
    #endregion

    #region Display
    private void ApplyContent()
    {
        _contentDirty = false;

        if (_labelText != null)
        {
            _labelText.text = _hovered.Label;
            _labelText.ForceMeshUpdate();
        }

        _valueText.text = _hovered.ValueText;
        _valueText.ForceMeshUpdate();

        LayoutRebuilder.ForceRebuildLayoutImmediate(_panel);

        _panelView.Show();
        _shown = true;
    }

    private void HidePanel()
    {
        if (!_shown) return;
        _shown = false;
        if (_panelView != null) _panelView.Hide();
    }

    private void UpdatePosition(Vector2 screenPosition)
    {
        float scale = _rootCanvas.scaleFactor;
        Vector2 offset = _cursorOffset * scale;
        float pad = _screenPadding * scale;
        Vector2 size = Vector2.Scale(_panel.rect.size, _panel.lossyScale);

        bool flipX = screenPosition.x + offset.x + size.x + pad > Screen.width;
        bool flipY = screenPosition.y - offset.y - size.y - pad < 0f;

        Vector2 pivot = new Vector2(flipX ? 1f : 0f, flipY ? 0f : 1f);
        Vector2 pos = new Vector2(
            screenPosition.x + (flipX ? -offset.x : offset.x),
            screenPosition.y + (flipY ? offset.y : -offset.y));

        Vector2 min = pos - Vector2.Scale(pivot, size);
        float maxX = Mathf.Max(pad, Screen.width - size.x - pad);
        float maxY = Mathf.Max(pad, Screen.height - size.y - pad);
        Vector2 clamped = new Vector2(
            Mathf.Clamp(min.x, pad, maxX),
            Mathf.Clamp(min.y, pad, maxY));
        pos += clamped - min;

        if (_panel.pivot != pivot) _panel.pivot = pivot;
        _panel.position = pos;
    }

    private bool IsPointerOverUI()
    {
        var eventSystem = EventSystem.current;
        if (eventSystem == null) return false;

        if (_pointerData == null) _pointerData = new PointerEventData(eventSystem);
        _pointerData.position = Input.mousePosition;

        _raycastResults.Clear();
        eventSystem.RaycastAll(_pointerData, _raycastResults);

        foreach (var result in _raycastResults)
        {
            if (result.module is GraphicRaycaster) return true;
        }
        return false;
    }

    private void MakeNonBlocking()
    {
        foreach (var graphic in _panel.GetComponentsInChildren<Graphic>(true))
        {
            graphic.raycastTarget = false;
        }
    }
    #endregion
}