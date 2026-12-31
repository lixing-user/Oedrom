using System;
using UnityEngine;

[Serializable]
public class BoardSettings
{
    [Header("Board Dimensions")]
    public int BoardSizeX = 8;
    public int BoardSizeY = 8;
    public float GridSpacing = 1.0f;
    public Vector3 BoardCenter = Vector3.zero;

    [Header("Visual Settings")]
    public float PieceVisualSize = 1.0f;
    public float TileVisualSize = 0.95f;
    public float YOffset = 0.25f;
    public float DragOffset = 1.25f;
    public Material TileMaterial;
    public Material[] TeamMaterials;
    public GameObject[] ChessPiecePrefabs;

    [Header("Piece Move Animation")]
    public PieceMoveAnimSettings MoveAnim = new PieceMoveAnimSettings();
}


[Serializable]
public class TerrainBoardSettings
{
    [Header("Terrain Specific")]
    public Material[] TerrainMaterials;
    public Material[] LandmarkMaterials;
    public GameObject[] LandmarkPrefabs;
    public float HeightOffset = 0f;
}

[Serializable]
public class PieceMoveAnimSettings
{
    [Header("速度設定（越遠越快）")]
    public float MinSpeed = 4.0f;
    public float MaxSpeed = 12.0f;
    public float MinDistance = 1.0f;
    public float MaxDistance = 8.0f;
    public float MinDuration = 0.25f;
    public float MaxDuration = 0.9f;
    [Tooltip("敵方移動速度倍率（略慢以方便鏡頭追蹤）")]
    public float EnemySpeedMultiplier = 0.8f;


    [Header("高度與地形採樣（越遠越高）")]
    public float BaseArcHeight = 0.35f;
    public float HeightPerUnit = 0.2f;
    public float MaxArcHeight = 2.5f;
    [Tooltip("設為 0 表示平面地圖不採樣，純依距離決定高度；地形地圖建議設 3~5")]
    [Min(0)] public int TerrainSampleCount = 4;
    [Tooltip("跨越地形最高點時的額外安全淨空")]
    public float TerrainClearance = 0.2f;

    [Header("著地節奏（比例越高，下落越快越重）")]
    [Range(0.5f, 0.85f)] public float MinRiseRatio = 0.58f;
    [Range(0.5f, 0.85f)] public float MaxRiseRatio = 0.72f;


    [Header("吃子演出（延長滯空 + 空中停頓 + 重擊著陸）")]
    [Tooltip("吃子時額外拉高的弧頂高度，確保走 1 格吃子也有足夠落差")]
    public float CaptureExtraHeight = 0.65f;

    [Tooltip("吃子上升時間倍率（>1 延長起跳與滯空感）")]
    public float CaptureRiseMultiplier = 1.2f;

    [Tooltip("抵達目標正上方後的空中停頓秒數")]
    public float CaptureHangDuration = 0.14f;

    [Tooltip("重擊下落的固定秒數（越短砸地越重）")]
    public float CaptureSlamDuration = 0.12f;
}