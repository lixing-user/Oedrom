using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "MGF/Recommended Route Config")]
public class RecommendedRouteConfig : ScriptableObject
{
    [Header("推薦路線節點（依序從起點到終點 Boss）")]
    public List<Vector2Int> RouteNodes = new();

    [Header("貼地線條參數")]
    [Min(2)] public int SamplesPerSegment = 6;
    public float TerrainHeightOffset = 0.35f;

    [Header("濾鏡轉場")]
    public float FilterFadeDuration = 0.25f;
}