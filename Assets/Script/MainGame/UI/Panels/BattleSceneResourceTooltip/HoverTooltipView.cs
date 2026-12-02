using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class HoverTooltipView : MonoBehaviour
{
    #region Field & Property
    [Header("Hover Targets（場景中的四個資源物件）")]
    [SerializeField] private ResourceHoverTarget[] _targets;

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

    private Canvas _rootCanvas;
    private ResourceHoverTarget _hovered;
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
        // 初始隱藏由 PanelView.Awake 負責（它會呼叫 Hide），這裡不重複呼叫，
        // 避免兩個 Awake 的執行順序造成 PanelView 的 canvasGroup 尚未取得
    }

    // 用具名方法訂閱，才能正確取消（BoardGView 用 lambda 取消是無效的）
    private void OnEnable()
    {
        if (_targets == null) return;

        foreach (var target in _targets)
        {
            if (target == null) continue;

            target.OnHoverEntered += HandleHoverEntered;
            target.OnHoverExited += HandleHoverExited;

            // 重新啟用時，滑鼠可能本來就停在物件上（不會再收到 Enter），補回目前狀態
            if (target.IsHovered) _hovered = target;
        }
    }

    private void OnDisable()
    {
        if (_targets != null)
        {
            foreach (var target in _targets)
            {
                if (target == null) continue;

                target.OnHoverEntered -= HandleHoverEntered;
                target.OnHoverExited -= HandleHoverExited;
            }
        }

        _hovered = null;
        HidePanel();
    }

    private void LateUpdate()
    {
        // _hovered 是 MonoBehaviour，被銷毀時 != null 會回傳 false，不需要額外處理
        // 條件由左到右短路：沒有 hover 目標時不會做 UI 射線
        bool shouldShow = _hovered != null && !_suppressed && !IsPointerOverUI();

        if (!shouldShow)
        {
            HidePanel();
            return;
        }

        if (!_shown || _contentDirty) ApplyContent();

        UpdatePosition(Input.mousePosition);
    }
    #endregion

    #region Public API（給 Presenter）
    /// <summary>推送某種資源的最新數值；hover 中的那一個會即時更新。</summary>
    public void SetValue(VariableType type, float current, float max)
    {
        if (_targets == null) return;

        foreach (var target in _targets)
        {
            if (target == null || target.Type != type) continue;

            target.SetValue(current, max);
            if (target == _hovered) _contentDirty = true;
        }
    }

    /// <summary>拖曳卡牌 / 棋子時由 Presenter 設為 true，暫時隱藏 Tooltip。</summary>
    public void SetSuppressed(bool suppressed)
    {
        _suppressed = suppressed;
    }
    #endregion

    #region Hover Events
    private void HandleHoverEntered(ResourceHoverTarget target)
    {
        _hovered = target;
        _contentDirty = true;
    }

    private void HandleHoverExited(ResourceHoverTarget target)
    {
        // 從 A 移到相鄰的 B 時，若 B 的 Enter 先於 A 的 Exit，不能把 B 清掉
        if (_hovered == target) _hovered = null;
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

        // 面板在隱藏時仍是啟用狀態（只是 alpha = 0），所以尺寸隨時可以重算。
        // 必須在內容更新之後重算，後面的邊界判斷才準
        LayoutRebuilder.ForceRebuildLayoutImmediate(_panel);

        _panelView.Show();
        _shown = true;
    }

    private void HidePanel()
    {
        if (!_shown) return;
        _shown = false;
        if (_panelView != null) _panelView.Hide(); // 場景卸載時 PanelView 可能已被銷毀
    }

    private void UpdatePosition(Vector2 screenPosition)
    {
        // Overlay 模式下 RectTransform.position 就是螢幕像素座標，不需要座標轉換
        float scale = _rootCanvas.scaleFactor;
        Vector2 offset = _cursorOffset * scale;
        float pad = _screenPadding * scale;
        Vector2 size = Vector2.Scale(_panel.rect.size, _panel.lossyScale); // 螢幕像素尺寸

        // 預設出現在滑鼠右下方（pivot 在左上角）；放不下就翻到左方 / 上方
        bool flipX = screenPosition.x + offset.x + size.x + pad > Screen.width;
        bool flipY = screenPosition.y - offset.y - size.y - pad < 0f;

        Vector2 pivot = new Vector2(flipX ? 1f : 0f, flipY ? 0f : 1f);
        Vector2 pos = new Vector2(
            screenPosition.x + (flipX ? -offset.x : offset.x),
            screenPosition.y + (flipY ? offset.y : -offset.y));

        // 最後再夾限一次，處理兩側都放不下的極端情況（小視窗、大面板）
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

    /// <summary>
    /// OnMouse* 事件不會被 uGUI 擋住，所以由 View 自己判斷滑鼠是否在 UI 上。
    /// 不能用 EventSystem.IsPointerOverGameObject()：相機上若有 PhysicsRaycaster，
    /// 滑鼠下的任何 3D collider（包含我們自己的四個物件）都會讓它回傳 true，Tooltip 永遠不會顯示。
    /// 這裡自己做 RaycastAll，只認 GraphicRaycaster（uGUI）的命中結果。
    /// </summary>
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

    /// <summary>
    /// Tooltip 絕不能擋住滑鼠，否則會讓 IsPointerOverUI 自己誤判成 true，造成閃爍。
    /// CanvasGroup 由 PanelView 管理，而 PanelView.Show() 會把 blocksRaycasts 設為 true，
    /// 所以不能靠 CanvasGroup；改為關閉所有 Graphic 的 Raycast Target。
    /// 面板底下沒有任何可被射線擊中的 Graphic，就不會擋住滑鼠，與 blocksRaycasts 無關。
    /// </summary>
    private void MakeNonBlocking()
    {
        foreach (var graphic in _panel.GetComponentsInChildren<Graphic>(true))
        {
            graphic.raycastTarget = false;
        }
    }
    #endregion
}