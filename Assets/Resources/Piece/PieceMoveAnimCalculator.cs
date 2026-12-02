using UnityEngine;
using Zenject;

public readonly struct MoveAnimParams
{
    public float Duration { get; }
    public float ApexY { get; }
    public float RiseRatio { get; }

    public MoveAnimParams(float duration, float apexY, float riseRatio)
    {
        Duration = duration;
        ApexY = apexY;
        RiseRatio = riseRatio;
    }
}

public class PieceMoveAnimCalculator
{
    [Inject] private BoardSettings _settings;
    [InjectOptional] private ITerrainHeightSampler _heightSampler;

    public MoveAnimParams Calculate(Vector3 startPos, Vector3 targetPos, bool isEnemy)
    {
        var cfg = _settings != null && _settings.MoveAnim != null
            ? _settings.MoveAnim
            : new PieceMoveAnimSettings();

        // 1. 計算水平移動距離與標準化比例 (0 ~ 1)
        float dist = Vector2.Distance(
            new Vector2(startPos.x, startPos.z),
            new Vector2(targetPos.x, targetPos.z)
        );
        float t = Mathf.InverseLerp(cfg.MinDistance, cfg.MaxDistance, dist);

        // 2. 動態速度 -> 反推時間（越遠越快）
        float speed = Mathf.Lerp(cfg.MinSpeed, cfg.MaxSpeed, t);
        if (isEnemy) speed *= cfg.EnemySpeedMultiplier;
        float duration = Mathf.Clamp(dist / Mathf.Max(speed, 0.01f), cfg.MinDuration, cfg.MaxDuration);

        // 3. 計算路徑基準最高點（TerrainSampleCount == 0 時跳過射線採樣）
        float maxGroundY = Mathf.Max(startPos.y, targetPos.y);
        if (cfg.TerrainSampleCount > 0 && _heightSampler != null)
        {
            for (int i = 1; i <= cfg.TerrainSampleCount; i++)
            {
                float ratio = (float)i / (cfg.TerrainSampleCount + 1);
                Vector3 samplePoint = Vector3.Lerp(startPos, targetPos, ratio);
                float sampledY = _heightSampler.GetTerrainHeightAt(samplePoint);
                if (sampledY > maxGroundY)
                {
                    maxGroundY = sampledY;
                }
            }
            maxGroundY += cfg.TerrainClearance;
        }

        // 4. 拋物線頂點高度（越遠越高）
        float arcBonus = Mathf.Min(cfg.BaseArcHeight + dist * cfg.HeightPerUnit, cfg.MaxArcHeight);
        float apexY = maxGroundY + arcBonus;

        // 5. 著地擠壓強度（越遠越用力）
        float riseRatio = Mathf.Lerp(cfg.MinRiseRatio, cfg.MaxRiseRatio, t);

        return new MoveAnimParams(duration, apexY, riseRatio);
    }
}
