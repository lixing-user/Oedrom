using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Zenject;

public class Shop3DView : MonoBehaviour
{
    #region Field and Property
    [Header("Buy Area")]
    [SerializeField] private Transform[] ItemPedestals;

    [Header("Sell Area")]
    [SerializeField] private Collider _sellAreaBounds;
    [Tooltip("棋子底部離區域底面的額外高度（世界單位）。0 = 剛好貼在 collider 底面")]
    [SerializeField] private float _sellFloorOffset = 0f;
    [Tooltip("隨機傾斜角度上限。0 = 棋子保持直立，只隨機轉向")]
    [SerializeField, Range(0f, 45f)] private float _sellTiltRange = 0f;
    [Tooltip("每次生成時嘗試的候選位置數，越多越不容易重疊")]
    [SerializeField, Min(1)] private int _sellPlacementAttempts = 12;

    [Header("Repair Area")]
    [SerializeField] private Collider _repairAreaBounds;

    [Header("Drop Zone Highlights")]
    [SerializeField] private DropZoneHighlight _battleHighlight;
    [SerializeField] private DropZoneHighlight _sellHighlight;

    [Inject] private ShopItemSpawner _itemSpawner;

    public event System.Action<string> OnItem3DClicked;
    private Dictionary<string, GameObject> _spawned3DItems = new Dictionary<string, GameObject>();

    private List<GameObject> _pendingSell3DItems = new List<GameObject>();

    private List<GameObject> _pendingRepair3DItems = new List<GameObject>();
    #endregion

    #region Buy Area 視覺邏輯
    public void Spawn3DItems(List<ShopItemDisplayData> displayItems)
    {
        for (int i = 0; i < displayItems.Count && i < ItemPedestals.Length; i++)
        {
            var data = displayItems[i];
            var pedestal = ItemPedestals[i];

            // 1. 直接實體化專屬的 Prefab
            GameObject itemObj = _itemSpawner.Spawn(data, pedestal);

            // 2. 掛上點擊事件的 Proxy，確保能被玩家點擊
            // 記得確保你的 previewPrefab 身上有 Collider，否則點擊無效
            var clickableProxy = itemObj.AddComponent<ShopItem3DClickProxy>();
            clickableProxy.ItemId = data.ItemId;
            clickableProxy.OnClicked += (id) => OnItem3DClicked?.Invoke(id);

            _spawned3DItems.Add(data.ItemId, itemObj);
        }
    }

    public void Remove3DItem(string itemId)
    {
        if (_spawned3DItems.TryGetValue(itemId, out GameObject obj))
        {
            Destroy(obj);
            _spawned3DItems.Remove(itemId);
        }
    }
    #endregion

    #region Sell Area 視覺邏輯
    public void SpawnPendingSellItem(ChessPieceType pieceType)
    {
        var box = _sellAreaBounds as BoxCollider;
        if (box == null)
        {
            Debug.LogError("[Shop3DView] SellAreaBounds 尚未綁定，或不是 BoxCollider!");
            return;
        }

        // 1. 先在區域底面中心生成，才能量到模型實際尺寸。
        //    只隨機轉 Y 軸（棋子保持直立）；要散落感再調 _sellTiltRange。
        Quaternion rot = Quaternion.Euler(
            Random.Range(-_sellTiltRange, _sellTiltRange),
            Random.Range(0f, 360f),
            Random.Range(-_sellTiltRange, _sellTiltRange));

        // 2. 呼叫 Spawner 生成
        GameObject itemObj = _itemSpawner.SpawnSellPreview(pieceType, GetBoxFloorCenter(box), rot);
        if (itemObj == null) return;


        // 2. 量模型的世界包圍盒，取水平半徑當作「邊緣留白」
        Bounds itemBounds = GetRendererBounds(itemObj);
        float radius = Mathf.Max(itemBounds.extents.x, itemBounds.extents.z);

        // 3. 在區域內多取幾個候選點，挑離既有棋子最遠的那個（避免疊在一起）
        Vector3 floorPoint = FindBestFloorPoint(box, radius, _pendingSell3DItems, _sellPlacementAttempts);

        // 4. 把模型「底部中心」對齊到該點（不依賴 prefab 的 pivot 位置）
        PlaceOnFloor(itemObj, itemBounds, floorPoint + Vector3.up * _sellFloorOffset);

        _pendingSell3DItems.Add(itemObj);
        Debug.Log($"[Shop3DView] Spawned pending sell item: {pieceType} at {itemObj.transform.position}");
    }

    public void ClearPendingSellItems()
    {
        foreach (var item in _pendingSell3DItems)
        {
            if (item != null) Destroy(item);
        }
        _pendingSell3DItems.Clear();
    }

    #region Sell Area 生成輔助
    /// <summary>BoxCollider 底面中心（世界座標），用 local 數值計算，不受旋轉 / 縮放 / collider 是否啟用影響。</summary>
    private static Vector3 GetBoxFloorCenter(BoxCollider box)
    {
        Vector3 localFloor = box.center + Vector3.down * (box.size.y * 0.5f);
        return box.transform.TransformPoint(localFloor);
    }

    /// <summary>在 BoxCollider 底面上隨機取一點，四周扣掉 radius 的留白（世界單位換算回 local 時要除以 lossyScale）。</summary>
    private static Vector3 SampleFloorPoint(BoxCollider box, float radius)
    {
        Vector3 scale = box.transform.lossyScale;
        float halfX = Mathf.Max(0f, box.size.x * 0.5f - radius / Mathf.Max(Mathf.Abs(scale.x), 0.0001f));
        float halfZ = Mathf.Max(0f, box.size.z * 0.5f - radius / Mathf.Max(Mathf.Abs(scale.z), 0.0001f));

        Vector3 local = new Vector3(
            box.center.x + Random.Range(-halfX, halfX),
            box.center.y - box.size.y * 0.5f,
            box.center.z + Random.Range(-halfZ, halfZ));

        return box.transform.TransformPoint(local);
    }

    /// <summary>Best-candidate 取樣：抽 attempts 個點，回傳離既有物件最遠的那個。</summary>
    private static Vector3 FindBestFloorPoint(BoxCollider box, float radius, List<GameObject> existing, int attempts)
    {
        Vector3 best = SampleFloorPoint(box, radius);
        if (existing.Count == 0) return best;

        float bestScore = MinDistanceXZ(best, existing);
        for (int i = 1; i < attempts; i++)
        {
            Vector3 candidate = SampleFloorPoint(box, radius);
            float score = MinDistanceXZ(candidate, existing);
            if (score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }
        return best;
    }

    private static float MinDistanceXZ(Vector3 point, List<GameObject> others)
    {
        float min = float.MaxValue;
        Vector2 p = new Vector2(point.x, point.z);

        foreach (var other in others)
        {
            if (other == null) continue;
            Vector3 c = GetRendererBounds(other).center;
            min = Mathf.Min(min, Vector2.Distance(p, new Vector2(c.x, c.z)));
        }
        return min;
    }

    /// <summary>把物件移動到：包圍盒底部中心 == floorPoint。bounds 必須是移動前量到的。</summary>
    private static void PlaceOnFloor(GameObject obj, Bounds boundsBeforeMove, Vector3 floorPoint)
    {
        Vector3 bottomCenter = new Vector3(boundsBeforeMove.center.x, boundsBeforeMove.min.y, boundsBeforeMove.center.z);
        Vector3 pivotToBottom = bottomCenter - obj.transform.position;
        obj.transform.position = floorPoint - pivotToBottom;
    }

    private static Bounds GetRendererBounds(GameObject obj)
    {
        Bounds result = new Bounds(obj.transform.position, Vector3.zero);
        bool hasBounds = false;

        foreach (var r in obj.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;   // 粒子特效的 bounds 不代表模型大小

            if (!hasBounds)
            {
                result = r.bounds;
                hasBounds = true;
            }
            else
            {
                result.Encapsulate(r.bounds);
            }
        }
        return result;
    }
    #endregion

    #endregion

    #region Repair Area 視覺邏輯
    public void SpawnPendingRepairItem(ChessPieceType pieceType)
    {
        if (_repairAreaBounds == null)
        {
            Debug.LogError("[Shop3DView] 尚未綁定 RepairAreaBounds!");
            return;
        }

        Bounds bounds = _repairAreaBounds.bounds;

        // 1. 空間內隨機座標 (Y軸也給予一定範圍，讓模型像是堆在空間裡)
        Vector3 randomPos = new Vector3(
            Random.Range(bounds.min.x, bounds.max.x),
            Random.Range(bounds.min.y, bounds.max.y),
            Random.Range(bounds.min.z, bounds.max.z)
        );

        // 2. 三軸隨機旋轉，讓棋子呈現隨意散落的感覺
        Quaternion randomRot = Quaternion.Euler(
            Random.Range(0, 0f),
            Random.Range(0, 0f),
            Random.Range(0, 0f)
        );

        // 3. 呼叫更新後的 Spawner 生成
        GameObject itemObj = _itemSpawner.SpawnSellPreview(pieceType, randomPos, randomRot);
        Debug.Log($"[Shop3DView] Spawned pending sell item: {pieceType} at {randomPos} with rotation {randomRot.eulerAngles}");

        if (itemObj != null)
        {
            _pendingRepair3DItems.Add(itemObj);
        }
    }

    public void ClearPendingRepairItems()
    {
        foreach (var item in _pendingRepair3DItems)
        {
            if (item != null) Destroy(item);
        }
        _pendingRepair3DItems.Clear();
    }
    #endregion

    #region Drop Zone 視覺邏輯
    public void ShowDropZones(bool battleAvailable)
    {
        SetZone(_battleHighlight, battleAvailable);
        SetZone(_sellHighlight, true);
    }

    public void HideDropZones()
    {
        SetZone(_battleHighlight, false);
        SetZone(_sellHighlight, false);
    }

    public void SetHoveredZone(ShopDropZone zone)
    {
        if (_battleHighlight != null) _battleHighlight.SetHovered(zone == ShopDropZone.Battle);
        if (_sellHighlight != null) _sellHighlight.SetHovered(zone == ShopDropZone.Sell);
    }

    private static void SetZone(DropZoneHighlight h, bool visible) { if (h != null) h.Show(visible); }
    #endregion
}
