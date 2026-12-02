using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "TerrainVisualConfig", menuName = "ChessGame/TerrainVisualConfig")]
public class TerrainVisualConfig : ScriptableObject
{
    [System.Serializable]
    public class TerrainPrefabMapping
    {
        public TerrainType terrainType;
        // 這裡提供一個 List，讓企劃可以塞入多種樹木、石頭的 Prefab
        public List<GameObject> prefabs;

        // 額外設定：生成的機率 (例如森林不一定每格都有樹，設為 0.8 表示 80% 機率生成)
        [Range(0f, 1f)] public float spawnChance = 1.0f;
    }

    public List<TerrainPrefabMapping> mappings;

    // 提供一個方法來隨機取得 Prefab
    public GameObject GetRandomPrefab(TerrainType type)
    {
        var mapping = mappings.Find(m => m.terrainType == type);

        // 如果沒有設定，或機率沒中，回傳 null
        if (mapping == null || mapping.prefabs.Count == 0 || Random.value > mapping.spawnChance)
            return null;

        // 從 List 中隨機挑選一個
        int randomIndex = Random.Range(0, mapping.prefabs.Count);
        return mapping.prefabs[randomIndex];
    }
}
