using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "BoardImpactProfile", menuName = "ChessGame/Board Impact Profile")]
public class BoardImpactProfile : ScriptableObject
{
    [Serializable]
    public struct PieceWeightEntry
    {
        public ChessPieceType PieceType;
        [Range(0.2f, 2.5f)] public float Weight;
    }

    [Header("兵種重量倍率")]
    [SerializeField]
    private List<PieceWeightEntry> _pieceWeights = new()
    {
        new PieceWeightEntry { PieceType = ChessPieceType.Pawn,   Weight = 0.65f },
        new PieceWeightEntry { PieceType = ChessPieceType.Knight, Weight = 1.05f },
        new PieceWeightEntry { PieceType = ChessPieceType.Bishop, Weight = 1.0f  },
        new PieceWeightEntry { PieceType = ChessPieceType.Rook,   Weight = 1.35f },
        new PieceWeightEntry { PieceType = ChessPieceType.Queen,  Weight = 1.45f },
        new PieceWeightEntry { PieceType = ChessPieceType.King,   Weight = 1.55f },
    };

    [Header("力道加權")]
    [SerializeField] private float _minDistanceFactor = 0.75f; // 走 1 格仍保有基本重量感
    [SerializeField] private float _maxDistanceFactor = 1.25f; // 走 7 格以上的棋子會有更強的撞擊感
    [SerializeField] private float _captureMultiplier = 1.6f; // 吃子時的力道倍率

    [Header("盤面震波（周圍棋子跳動）")]
    [SerializeField] private float _shockwaveRadius = 3.5f;     // 世界單位（依 GridSpacing 調整）
    [SerializeField] private float _waveDelayPerUnit = 0.035f;  // 每單位距離的擴散延遲（秒）
    [SerializeField] private float _maxJoltHeight = 0.28f;      // 最高彈跳高度
    [SerializeField] private float _maxTiltAngle = 6.5f;        // 最大微傾角度（度）
    [SerializeField] private float _joltDuration = 0.22f;       // 單次彈跳回落總時長
    [SerializeField] private float _minEffectiveFalloff = 0.12f;// 低於此衰減比例不觸發跳動

    [Header("鏡頭震動 & 塵土倍率")]
    [Tooltip("一般移動的基礎微幅震動")]
    [SerializeField] private float _normalMoveShakeForce = 0.06f;

    [Tooltip("吃子時的重擊震動（建議設為一般移動的 4~6 倍，拉開體感落差）")]
    [SerializeField] private float _captureShakeForce = 0.35f;

    [Tooltip("兵種重量對鏡頭震動的影響比例（0 = 完全不看兵種，1 = 完整乘上兵種重量）")]
    [Range(0f, 1f)]
    [SerializeField] private float _cameraWeightInfluence = 0.25f;

    [Tooltip("吃子時額外混入的水平頓挫比例（讓吃子比一般垂直輕叩更有撞擊感）")]
    [Range(0f, 1f)]
    [SerializeField] private float _captureHorizontalMix = 0.35f;

    [SerializeField] private float _dustScaleBase = 0.85f;
    [SerializeField] private float _dustScalePerForce = 0.35f;

    public float ShockwaveRadius => _shockwaveRadius;
    public float WaveDelayPerUnit => _waveDelayPerUnit;
    public float MaxJoltHeight => _maxJoltHeight;
    public float MaxTiltAngle => _maxTiltAngle;
    public float JoltDuration => _joltDuration;
    public float MinEffectiveFalloff => _minEffectiveFalloff;
    public float NormalMoveShakeForce => _normalMoveShakeForce;
    public float CaptureShakeForce => _captureShakeForce;
    public float CameraWeightInfluence => _cameraWeightInfluence;
    public float CaptureHorizontalMix => _captureHorizontalMix;

    public float GetWeight(ChessPieceType type)
    {
        for (int i = 0; i < _pieceWeights.Count; i++)
        {
            if (_pieceWeights[i].PieceType == type)
                return _pieceWeights[i].Weight;
        }
        return 1f;
    }

    /// <summary>計算最終衝擊力道（通常落在 ~0.5 到 ~3.0 之間）</summary>
    public float CalculateForce(ChessPieceType type, float moveIntensity, bool isCapture)
    {
        float weight = GetWeight(type);
        float distFactor = Mathf.Lerp(_minDistanceFactor, _maxDistanceFactor, Mathf.Clamp01(moveIntensity));
        float captureFactor = isCapture ? _captureMultiplier : 1f;
        return weight * distFactor * captureFactor;
    }
    /// <summary>
    /// 計算鏡頭震動向量：一般移動維持微幅向下輕叩，吃子放大力道並混入微幅水平頓挫
    /// </summary>
    public Vector3 CalculateCameraShakeVelocity(ChessPieceType type, bool isCapture)
    {
        float baseForce = isCapture ? _captureShakeForce : _normalMoveShakeForce;
        float weightFactor = Mathf.Lerp(1f, GetWeight(type), _cameraWeightInfluence);
        float finalForce = baseForce * weightFactor;

        if (!isCapture)
            return Vector3.down * finalForce;

        // 吃子時加入隨機水平分量，體感上更像「砸碎」而非單純「放下」
        float sideX = UnityEngine.Random.value > 0.5f ? 1f : -1f;
        Vector3 dir = new Vector3(sideX * _captureHorizontalMix, -1f, 0f).normalized;
        return dir * finalForce;
    }

    public float CalculateDustScale(float force)
        => _dustScaleBase + force * _dustScalePerForce;
}