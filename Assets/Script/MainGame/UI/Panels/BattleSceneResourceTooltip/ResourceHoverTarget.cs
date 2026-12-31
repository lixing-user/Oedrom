using System;
using UnityEngine;
using Zenject;

/// <summary>
/// 掛在場景中的資源物件上（必須與其 Collider 同一個 GameObject，OnMouse* 只會送到該物件）。
/// 作用等同 ShopItem3DClickProxy：把 OnMouseEnter / OnMouseExit 轉成事件。
/// 同時存放這個物件的顯示設定（名稱、圖示、是否顯示上限），不使用 ScriptableObject。
/// </summary>
public class ResourceHoverTarget : MonoBehaviour, ITooltipTarget
{
    [InjectOptional] private HoverTooltipView _tooltipView;

    [SerializeField] private VariableType _type;
    [SerializeField] private string _label;

    [Tooltip("勾選：顯示「目前 / 上限」；不勾：只顯示目前值（例如金幣）")]
    [SerializeField] private bool _showMax = true;

    public VariableType Type => _type;
    public string Label => _label;


    /// <summary>已格式化的數值文字，由 SetValue 更新。</summary>
    public string ValueText { get; private set; } = string.Empty;
    public bool IsUI => false;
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
        _tooltipView?.Register(this);
    }

    private void OnDisable()
    {
        ClearHover();
        _tooltipView?.Unregister(this);
    }

    /// <summary>數值一律 Floor 成整數，與 CoinContainer 及資源條的規則一致。</summary>
    public void SetValue(float current, float max)
    {
        int cur = Mathf.FloorToInt(current);
        ValueText = _showMax ? $"{cur} / {Mathf.FloorToInt(max)}" : cur.ToString();
        OnContentChanged?.Invoke(this);
    }

    // 依賴舊版 Input Manager 與 Collider，與 ShopItem3DClickProxy 的前提相同。
    // 引擎每幀都會重新判斷滑鼠下的物件，所以滑鼠不動、物件移動時也會觸發。
    private void OnMouseEnter()
    {
        IsHovered = true;
        OnHoverEntered?.Invoke(this);
        Debug.Log($"[{name}] OnMouseEnter, IsHovered = {IsHovered}, ValueText = {ValueText}");
    }

    private void OnMouseExit()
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
