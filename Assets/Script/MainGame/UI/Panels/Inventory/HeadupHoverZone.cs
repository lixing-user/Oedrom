using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 不可見、不繪製的滑鼠判定區：只負責接收 Pointer Enter / Exit。
/// 掛在一個空的 UI 物件上，用 RectTransform 決定判定範圍即可。
/// </summary>
[AddComponentMenu("UI/Headup Hover Zone")]
public class HeadupHoverZone : Graphic, IPointerEnterHandler, IPointerExitHandler
{
    public event Action PointerEntered;
    public event Action PointerExited;

    // 不產生任何網格，但仍可被 GraphicRaycaster 命中
    public override void SetMaterialDirty() { }
    public override void SetVerticesDirty() { }
    protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();

    public void OnPointerEnter(PointerEventData eventData) => PointerEntered?.Invoke();
    public void OnPointerExit(PointerEventData eventData) => PointerExited?.Invoke();
}