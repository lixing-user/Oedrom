using UnityEngine;
using Zenject;

public interface ITerrainPrefabSpawner
{
    void SpawnPrefab(TerrainType type, int x, int y);
}

public class TerrainPrefabSpawner : ITerrainPrefabSpawner
{
    [Inject] private readonly ITerrainPrefabRegistry _registry;
    [Inject] private readonly TerrainPrefabView.Factory _factory;
    [Inject] private readonly BoardDimensions _dimensions;
    [Inject] private readonly IBoardTileGenerator _tileGenerator;

    public void SpawnPrefab(TerrainType type, int x, int y)
    {
        try
        {
            // 如果是平原或水，通常不需要生成實體飾物 (除非您有水草之類的)
            if (type == TerrainType.Plain || type == TerrainType.Water)
                return;

            var position = PiecePosition.Create(x, y, _dimensions);
            Vector3 worldPosition = _tileGenerator.GetTileCenter(x, y);

            // 1. 生成視覺物件 (這裡的工廠會透過 Zenject 決定用哪個 Prefab)
            var view = _factory.Create(type, position, worldPosition);

            // 如果設定檔回傳空(機率沒中)，View 會被忽略
            if (view != null)
            {
                _registry.Register(new Vector2Int(x, y), view);
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"生成地形飾物失敗 [{type}] at ({x},{y}): {ex.Message}");
        }
    }
}