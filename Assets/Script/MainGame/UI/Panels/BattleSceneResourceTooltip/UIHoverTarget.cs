using System;
using UnityEngine;
using UnityEngine.EventSystems;
using Zenject;

/// <summary>
/// 掛在需要顯示 Tooltip 的 uGUI 物件上（該物件或其子物件需開啟 Raycast Target）。
/// </summary>
public class UIHoverTarget : MonoBehaviour, ITooltipTarget, IPointerEnterHandler, IPointerExitHandler
{
    [InjectOptional] private HoverTooltipView _tooltipView;

    [SerializeField] private string _label;
    [TextArea(2, 4)]
    [SerializeField] private string _description;

    public string Label => _label;
    public string ValueText => _description;
    public bool IsUI => true;
    public bool IsHovered { get; private set; }

    public event Action<ITooltipTarget> OnHoverEntered;
    public event Action<ITooltipTarget> OnHoverExited;
    public event Action<ITooltipTarget> OnContentChanged;

    private void OnEnable()
    {
        _tooltipView?.Register(this);
    }

    private void Start()
    {
        // 防呆：若物件在 Zenject 注入前就已 OnEnable，於 Start 補註冊（Register 為冪等操作）
        _tooltipView?.Register(this);
    }

    private void OnDisable()
    {
        ClearHover();
        _tooltipView?.Unregister(this);
    }

    /// <summary>若未來有需要動態修改 UI 說明文字，可呼叫此方法並自動刷新顯示。</summary>
    public void SetContent(string label, string description)
    {
        _label = label;
        _description = description;
        OnContentChanged?.Invoke(this);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        IsHovered = true;
        OnHoverEntered?.Invoke(this);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        ClearHover();
    }

    private void ClearHover()
    {
        if (!IsHovered) return;
        IsHovered = false;
        OnHoverExited?.Invoke(this);
    }
}