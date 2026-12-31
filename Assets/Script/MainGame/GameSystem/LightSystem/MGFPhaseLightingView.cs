using DG.Tweening;
using UnityEngine;

public interface IMGFPhaseLightingView
{
    /// <summary>供 Director 透過 PieceView.SetActivePieceLight 開關棋子專屬光層</summary>
    uint ActivePieceLayerBit { get; }

    // --- 場景主光 / 手牌光 / 火盆光 狀態切換 ---
    void ApplyWhiteTurnIdle();
    void ApplyReturnToCardChoice();
    void PlayPostCardGuidancePulse();
    void ApplyPieceHeldFocus(bool isCardLocked);
    void ApplyMovementFocus(bool isCardLocked);
    void ApplyNonInteractivePlayer();
    void ApplyEnemyTurn();

    // --- ActivePiece 專屬光呼吸控制 ---
    void StartWeakBreath();
    void StartStrongBreath();
    void SetActivePieceSteady();
    void FadeActivePieceOff();

    void StopAllEffects();
}

public class MGFPhaseLightingView : MonoBehaviour, IMGFPhaseLightingView
{
    #region Light References
    [Header("場景光源引用")]
    [SerializeField] private Light _mainLight;              // 棋盤主聚光燈 (Spot)
    [SerializeField] private Light _cardDirectionalLight;   // 手牌專屬平行光 (Rendering Layer: CardUI)
    [SerializeField] private Light _activePieceLight;       // 棋子專屬平行光 (Rendering Layer: ActivePiece)
    [SerializeField] private Light[] _cornerPointLights;    // 四角火盆 Point Light01~04

    [Header("URP Rendering Layer 名稱")]
    [SerializeField] private string _activePieceLayerName = "ActivePiece";
    #endregion

    #region Tuning Parameters
    [Header("MainLight 強度與聚光設定（以 1000 為基準）")]
    [SerializeField] private float _mainBaseIntensity = 800f;
    [SerializeField] private float _mainPulsePeakIntensity = 1250f;
    [SerializeField] private float _mainFocusIntensity = 1050f;
    [SerializeField] private float _mainEnemyIntensity = 700f;
    [SerializeField, Range(0.7f, 1f)] private float _mainFocusSpotAngleRatio = 0.88f;
    [SerializeField] private float _pulseRiseDuration = 0.22f;
    [SerializeField] private float _pulseSettleDuration = 0.38f;
    [SerializeField] private float _defaultFadeDuration = 0.35f;

    [Header("手牌 DirectionalLight 強度（以 0.9 為基準）")]
    [SerializeField] private float _cardActiveIntensity = 0.9f;
    [SerializeField] private float _cardSoftDimIntensity = 0.5f;
    [SerializeField] private float _cardLockedIntensity = 0.2f;

    [Header("ActivePieceLight 呼吸引導參數")]
    [SerializeField] private float _weakBreathMin = 0.08f;
    [SerializeField] private float _weakBreathMax = 0.28f; 
    [SerializeField] private float _weakBreathHalfPeriod = 1.1f;

    [SerializeField] private float _strongBreathMin = 0.22f;
    [SerializeField] private float _strongBreathMax = 0.85f;
    [SerializeField] private float _strongBreathHalfPeriod = 0.65f;

    [SerializeField] private float _heldSteadyIntensity = 0.45f;

    [Header("四角火盆 Point Lights 聚焦壓暗比例")]
    [SerializeField, Range(0.5f, 1f)] private float _cornerFocusRatio = 0.8f;
    #endregion

    #region Runtime Cache
    private bool _initialized;
    private uint _activePieceLayerBit;
    private float _initialMainSpotAngle;
    private float[] _initialCornerIntensities;

    private Sequence _mainLightSeq;
    private Tween _activePieceTween;

    public uint ActivePieceLayerBit
    {
        get
        {
            EnsureInitialized();
            return _activePieceLayerBit;
        }
    }
    #endregion

    #region Unity Lifecycle
    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnDestroy()
    {
        StopAllEffects();
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        ResolveRenderingLayerBit();
        CacheInitialLightValues();

        if (_activePieceLight != null)
            _activePieceLight.intensity = 0f;
    }

    private void ResolveRenderingLayerBit()
    {
        int layerIndex = RenderingLayerMask.NameToRenderingLayer(_activePieceLayerName);
        if (layerIndex < 0)
        {
            Debug.LogError(
                $"[MGFPhaseLightingView] 找不到 URP Rendering Layer '{_activePieceLayerName}'，" +
                "請至 Project Settings > Tags & Layers > Rendering Layers 新增該層。", this);
            _activePieceLayerBit = 0u;
            return;
        }

        _activePieceLayerBit = 1u << layerIndex;
    }

    private void CacheInitialLightValues()
    {
        if (_mainLight != null)
            _initialMainSpotAngle = _mainLight.spotAngle;

        if (_cardDirectionalLight != null && _cardActiveIntensity <= 0f)
            _cardActiveIntensity = _cardDirectionalLight.intensity;

        if (_cornerPointLights != null)
        {
            _initialCornerIntensities = new float[_cornerPointLights.Length];
            for (int i = 0; i < _cornerPointLights.Length; i++)
            {
                _initialCornerIntensities[i] = _cornerPointLights[i] != null
                    ? _cornerPointLights[i].intensity
                    : 0f;
            }
        }
    }
    #endregion

    #region Public Presets
    public void ApplyWhiteTurnIdle()
    {
        EnsureInitialized();
        FadeCardLight(_cardActiveIntensity, _defaultFadeDuration);
        FadeMainLight(_mainBaseIntensity, _initialMainSpotAngle, _defaultFadeDuration);
        FadeCornerLights(1f, _defaultFadeDuration);
    }

    public void ApplyReturnToCardChoice()
    {
        EnsureInitialized();
        FadeCardLight(_cardActiveIntensity, 0.25f);
        FadeMainLight(_mainBaseIntensity, _initialMainSpotAngle, 0.3f);
        FadeCornerLights(1f, 0.3f);
    }

    public void PlayPostCardGuidancePulse()
    {
        EnsureInitialized();
        FadeCardLight(_cardLockedIntensity, 0.25f);
        PlayMainLightPulseToFocus();
        FadeCornerLights(_cornerFocusRatio, 0.35f);
    }

    public void ApplyPieceHeldFocus(bool isCardLocked)
    {
        EnsureInitialized();
        FadeMainLight(_mainFocusIntensity, _initialMainSpotAngle * _mainFocusSpotAngleRatio, 0.25f);
        FadeCornerLights(_cornerFocusRatio, 0.25f);
        FadeCardLight(isCardLocked ? _cardLockedIntensity : _cardSoftDimIntensity, 0.2f);
    }

    public void ApplyMovementFocus(bool isCardLocked)
    {
        EnsureInitialized();
        FadeCardLight(isCardLocked ? _cardLockedIntensity : _cardSoftDimIntensity, 0.25f);
        FadeMainLight(_mainFocusIntensity, _initialMainSpotAngle * _mainFocusSpotAngleRatio, 0.3f);
        FadeCornerLights(_cornerFocusRatio, 0.3f);
    }

    public void ApplyNonInteractivePlayer()
    {
        EnsureInitialized();
        FadeCardLight(_cardLockedIntensity, 0.25f);
        FadeMainLight(_mainBaseIntensity, _initialMainSpotAngle, 0.35f);
        FadeCornerLights(1f, 0.35f);
        FadeActivePieceOff();
    }

    public void ApplyEnemyTurn()
    {
        EnsureInitialized();
        FadeCardLight(_cardLockedIntensity, 0.3f);
        FadeMainLight(_mainEnemyIntensity, _initialMainSpotAngle, 0.45f);
        FadeCornerLights(1f, 0.4f);
        FadeActivePieceOff();
    }
    #endregion

    #region ActivePiece Light Controls
    public void StartWeakBreath()
    {
        EnsureInitialized();
        StartActivePieceBreath(_weakBreathMin, _weakBreathMax, _weakBreathHalfPeriod);
    }

    public void StartStrongBreath()
    {
        EnsureInitialized();
        StartActivePieceBreath(_strongBreathMin, _strongBreathMax, _strongBreathHalfPeriod);
    }

    public void SetActivePieceSteady()
    {
        EnsureInitialized();
        FadeActivePieceLight(_heldSteadyIntensity, 0.2f);
    }

    public void FadeActivePieceOff()
    {
        EnsureInitialized();
        FadeActivePieceLight(0f, 0.25f);
    }

    public void StopAllEffects()
    {
        _mainLightSeq?.Kill();
        _activePieceTween?.Kill();

        if (_mainLight != null) _mainLight.DOKill();
        if (_cardDirectionalLight != null) _cardDirectionalLight.DOKill();
        if (_activePieceLight != null) _activePieceLight.DOKill();

        if (_cornerPointLights != null)
        {
            foreach (var l in _cornerPointLights)
                if (l != null) l.DOKill();
        }
    }
    #endregion

    #region Internal Tween Helpers
    private void StartActivePieceBreath(float minIntensity, float maxIntensity, float halfPeriod)
    {
        if (_activePieceLight == null) return;

        _activePieceTween?.Kill();
        _activePieceLight.DOKill();

        _activePieceTween = _activePieceLight
            .DOIntensity(minIntensity, 0.2f)
            .SetEase(Ease.OutQuad)
            .SetLink(gameObject)
            .OnComplete(() =>
            {
                if (_activePieceLight == null) return;
                _activePieceTween = _activePieceLight
                    .DOIntensity(maxIntensity, halfPeriod)
                    .SetEase(Ease.InOutSine)
                    .SetLoops(-1, LoopType.Yoyo)
                    .SetLink(gameObject);
            });
    }

    private void FadeActivePieceLight(float targetIntensity, float duration)
    {
        if (_activePieceLight == null) return;

        _activePieceTween?.Kill();
        _activePieceLight.DOKill();
        _activePieceTween = _activePieceLight
            .DOIntensity(targetIntensity, duration)
            .SetEase(Ease.OutQuad)
            .SetLink(gameObject);
    }

    private void PlayMainLightPulseToFocus()
    {
        if (_mainLight == null) return;

        _mainLightSeq?.Kill();
        _mainLight.DOKill();

        float targetAngle = _initialMainSpotAngle * _mainFocusSpotAngleRatio;

        _mainLightSeq = DOTween.Sequence().SetLink(gameObject);
        _mainLightSeq.Append(
            _mainLight.DOIntensity(_mainPulsePeakIntensity, _pulseRiseDuration).SetEase(Ease.OutCubic));
        _mainLightSeq.Join(
            DOTween.To(() => _mainLight.spotAngle, v => _mainLight.spotAngle = v, targetAngle,
                    _pulseRiseDuration + _pulseSettleDuration)
                .SetEase(Ease.OutQuad));
        _mainLightSeq.Append(
            _mainLight.DOIntensity(_mainFocusIntensity, _pulseSettleDuration).SetEase(Ease.InOutQuad));
    }

    private void FadeMainLight(float targetIntensity, float targetSpotAngle, float duration)
    {
        if (_mainLight == null) return;

        _mainLightSeq?.Kill();
        _mainLight.DOKill();

        _mainLightSeq = DOTween.Sequence().SetLink(gameObject);
        _mainLightSeq.Join(_mainLight.DOIntensity(targetIntensity, duration).SetEase(Ease.InOutQuad));
        _mainLightSeq.Join(
            DOTween.To(() => _mainLight.spotAngle, v => _mainLight.spotAngle = v, targetSpotAngle, duration)
                .SetEase(Ease.InOutQuad));
    }

    private void FadeCardLight(float targetIntensity, float duration)
    {
        if (_cardDirectionalLight == null) return;

        _cardDirectionalLight.DOKill();
        _cardDirectionalLight
            .DOIntensity(targetIntensity, duration)
            .SetEase(Ease.OutQuad)
            .SetLink(gameObject);
    }

    private void FadeCornerLights(float ratio, float duration)
    {
        if (_cornerPointLights == null || _initialCornerIntensities == null) return;

        for (int i = 0; i < _cornerPointLights.Length; i++)
        {
            var lightObj = _cornerPointLights[i];
            if (lightObj == null) continue;

            lightObj.DOKill();
            lightObj
                .DOIntensity(_initialCornerIntensities[i] * ratio, duration)
                .SetEase(Ease.InOutQuad)
                .SetLink(gameObject);
        }
    }
    #endregion
}