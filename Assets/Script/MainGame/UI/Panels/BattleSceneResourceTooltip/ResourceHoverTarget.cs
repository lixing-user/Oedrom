using System;
using UnityEngine;

/// <summary>
/// 掛在場景中的資源物件上（必須與其 Collider 同一個 GameObject，OnMouse* 只會送到該物件）。
/// 作用等同 ShopItem3DClickProxy：把 OnMouseEnter / OnMouseExit 轉成事件。
/// 同時存放這個物件的顯示設定（名稱、圖示、是否顯示上限），不使用 ScriptableObject。
/// </summary>
public class ResourceHoverTarget : MonoBehaviour
{
    [SerializeField] private VariableType _type;
    [SerializeField] private string _label;

    [Tooltip("勾選：顯示「目前 / 上限」；不勾：只顯示目前值（例如金幣）")]
    [SerializeField] private bool _showMax = true;

    public VariableType Type => _type;
    public string Label => _label;


    /// <summary>已格式化的數值文字，由 SetValue 更新。</summary>
    public string ValueText { get; private set; } = string.Empty;

    public bool IsHovered { get; private set; }

    public event Action<ResourceHoverTarget> OnHoverEntered;
    public event Action<ResourceHoverTarget> OnHoverExited;

    /// <summary>數值一律 Floor 成整數，與 CoinContainer 及資源條的規則一致。</summary>
    public void SetValue(float current, float max)
    {
        int cur = Mathf.FloorToInt(current);
        ValueText = _showMax ? $"{cur} / {Mathf.FloorToInt(max)}" : cur.ToString();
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

    // 物件被停用或銷毀時引擎不會補送 OnMouseExit，這裡自己補
    private void OnDisable()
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
