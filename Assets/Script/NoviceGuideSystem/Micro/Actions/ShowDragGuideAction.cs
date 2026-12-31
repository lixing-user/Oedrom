using NaughtyAttributes;
using UnityEngine;

[CreateAssetMenu(menuName = "Tutorial/Action/Micro/ShowDragGuide")]
public class ShowDragGuideAction : MicroActionSO
{
    public enum GuideType
    {
        TileToTile,      // 棋盤格 → 棋盤格
        UITargetToTile   // 標靶 UI（如手牌位置）→ 棋盤格
    }

    [BoxGroup("引導類型")]
    [Label("拖拽模式")]
    public GuideType Type = GuideType.TileToTile;

    [BoxGroup("起點設定")]
    [ShowIf(nameof(IsTileToTile))]
    [Label("起點棋盤格")]
    public Vector2Int FromTile;

    [BoxGroup("起點設定")]
    [ShowIf(nameof(IsUITargetToTile))]
    [Label("起點標靶 ID")]
    public string StartTargetID;

    [BoxGroup("終點設定")]
    [Label("目標棋盤格")]
    public Vector2Int ToTile;

    [Header("按住停頓秒數（卡牌建議 0.4，棋子建議 0.2）")]
    public float PressHoldDuration = 0.2f;

    private bool IsTileToTile => Type == GuideType.TileToTile;
    private bool IsUITargetToTile => Type == GuideType.UITargetToTile;

    public override void Execute(SceneGameActionContext context)
    {
        if (context.TutorialHighlightService == null)
        {
            Debug.LogWarning("[ShowDragGuideAction] 找不到 TutorialHighlightService，略過拖拽引導。");
            return;
        }

        PiecePosition targetPos = new PiecePosition(ToTile.x, ToTile.y);

        switch (Type)
        {
            case GuideType.TileToTile:
                PiecePosition fromPos = new PiecePosition(FromTile.x, FromTile.y);
                context.TutorialHighlightService.ShowTileToTileDragGuide(fromPos, targetPos);
                break;

            case GuideType.UITargetToTile:
                RectTransform startUI = context.TargetRegistry?.GetTarget(StartTargetID);
                if (startUI != null)
                {
                    context.TutorialHighlightService.ShowUIToTileDragGuide(startUI, targetPos, PressHoldDuration);
                }
                else
                {
                    Debug.LogError($"[ShowDragGuideAction] 找不到 ID 為 {StartTargetID} 的標靶！");
                }
                break;
        }
    }
}