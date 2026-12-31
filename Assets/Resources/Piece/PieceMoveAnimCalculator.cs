using UnityEngine;
using Zenject;

public readonly struct MoveAnimParams
{
    public float RiseDuration { get; }
    public float HangDuration { get; }
    public float FallDuration { get; }
    public float ApexY { get; }
    public bool IsCaptureSlam { get; }

    public float TotalDuration => RiseDuration + HangDuration + FallDuration;

    public MoveAnimParams(
        float riseDuration,
        float hangDuration,
        float fallDuration,
        float apexY,
        bool isCaptureSlam)
    {
        RiseDuration = riseDuration;
        HangDuration = hangDuration;
        FallDuration = fallDuration;
        ApexY = apexY;
        IsCaptureSlam = isCaptureSlam;
    }
}

public class PieceMoveAnimCalculator
{
    [Inject] private BoardSettings _settings;
    [InjectOptional] private ITerrainHeightSampler _heightSampler;

    public MoveAnimParams Calculate(
        Vector3 startPos,
        Vector3 targetPos,
        bool isEnemy,
        bool isCapture = false)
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

        // 2. 動態速度 -> 反推基礎總時間（越遠越快）
        float speed = Mathf.Lerp(cfg.MinSpeed, cfg.MaxSpeed, t);
        if (isEnemy) speed *= cfg.EnemySpeedMultiplier;
        float baseDuration = Mathf.Clamp(dist / Mathf.Max(speed, 0.01f), cfg.MinDuration, cfg.MaxDuration);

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

        // 5. 拆分三段時間
        float riseRatio = Mathf.Clamp(Mathf.Lerp(cfg.MinRiseRatio, cfg.MaxRiseRatio, t), 0.5f, 0.85f);
        float riseDuration = baseDuration * riseRatio;
        float fallDuration = baseDuration - riseDuration;
        float hangDuration = 0f;

        if (isCapture)
        {
            apexY += cfg.CaptureExtraHeight;
            riseDuration *= cfg.CaptureRiseMultiplier;
            hangDuration = Mathf.Max(0f, cfg.CaptureHangDuration);
            fallDuration = Mathf.Max(0.06f, cfg.CaptureSlamDuration);
        }

        return new MoveAnimParams(riseDuration, hangDuration, fallDuration, apexY, isCapture);
    }
}
