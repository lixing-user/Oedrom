using UnityEngine;
using UnityEngine.UI;

public class StaggeredGridLayoutGroup : LayoutGroup
{
    [Header("格子設定")]
    public Vector2 cellSize = new Vector2(160f, 160f);
    [Tooltip("Y 設為負值（例如 -CellSize.y 的一半）即可讓菱形上下嵌合")]
    public Vector2 spacing = new Vector2(10f, -80f);
    [Min(1)] public int columnsPerRow = 3;

    [Header("錯開設定")]
    [Tooltip("勾選後，第 2、4... 排會自動向右錯開半格")]
    public bool autoHalfStagger = true;
    public float customOddRowOffsetX = 0f;

    public override void CalculateLayoutInputHorizontal()
    {
        base.CalculateLayoutInputHorizontal();
    }

    public override void CalculateLayoutInputVertical() { }

    public override void SetLayoutHorizontal()
    {
        float staggerX = autoHalfStagger
            ? (cellSize.x + spacing.x) * 0.5f
            : customOddRowOffsetX;

        for (int i = 0; i < rectChildren.Count; i++)
        {
            int row = i / columnsPerRow;
            int col = i % columnsPerRow;
            float rowOffset = (row % 2 == 1) ? staggerX : 0f;

            float posX = padding.left + col * (cellSize.x + spacing.x) + rowOffset;
            SetChildAlongAxis(rectChildren[i], 0, posX, cellSize.x);
        }
    }

    public override void SetLayoutVertical()
    {
        for (int i = 0; i < rectChildren.Count; i++)
        {
            int row = i / columnsPerRow;
            float posY = padding.top + row * (cellSize.y + spacing.y);
            SetChildAlongAxis(rectChildren[i], 1, posY, cellSize.y);
        }
    }
}