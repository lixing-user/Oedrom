using UnityEngine;
using Zenject;

public class TerrainPrefabView : MonoBehaviour
{
    public TerrainType Type { get; private set; }
    public PiecePosition Position { get; private set; }

    [Inject]
    public void Construct(TerrainType type, PiecePosition position, Vector3 worldPosition)
    {
        Type = type;
        Position = position;

        transform.position = worldPosition;
        gameObject.name = $"TerrainDecorator_{type}_{position.X}_{position.Y}";

        // 為了效能，生成的靜態裝飾物建議開啟靜態批次處理
        gameObject.isStatic = true;
    }

    // 建立 Zenject 工廠
    public class Factory : PlaceholderFactory<TerrainType, PiecePosition, Vector3, TerrainPrefabView> { }
}
