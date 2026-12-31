using DG.Tweening;
using UnityEngine;

public class BoardLightingView : MonoBehaviour, IBoardLightingView
{
    #region Light References
    [Header("場景光源引用（未使用的可留空）")]
    [SerializeField] private Light _mainLight;              // 棋盤主聚光燈 (Spot，需為 Realtime)
    [SerializeField] private Light _cardDirectionalLight;   // 手牌專屬平行光 (Rendering Layer: CardUI，建議 Realtime)
    [SerializeField] private Light _activePieceLight;       // 棋子專屬平行光 (Rendering Layer: ActivePiece，Realtime)
    [SerializeField] private Light[] _cornerPointLights;    // 場景火盆/點綴點光源

    [Header("URP Rendering Layer 名稱")]
    [SerializeField] private string _activePieceLayerName = "ActivePiece";
    #endregion

    #region Tuning Parameters
    [Header("MainLight 強度與聚光設定（依各場景基準調整）")]
    [SerializeField] private float _mainBaseIntensity = 800f;
    [SerializeField] private float _mainPulsePeakIntensity = 1250f;
    [SerializeField] private float _mainFocusIntensity = 1050f;
    [SerializeField] private float _mainSetupDimIntensity = 250f;
    [SerializeField] private float _mainEnemyIntensity = 700f;
    [SerializeField, Range(0.7f, 1f)] private float _mainFocusSpotAngleRatio = 0.88f;
    [SerializeField] private float _pulseRiseDuration = 0.22f;
    [SerializeField] private float _pulseSettleDuration = 0.38f;
    [SerializeField] private float _defaultFadeDuration = 0.35f;

    [Header("手牌 DirectionalLight 強度")]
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

    [Header("角落 Point Lights 壓暗比例")]
    [SerializeField, Range(0f, 1f)] private float _cornerFocusRatio = 0.8f;
    [SerializeField, Range(0f, 1f)] private float _cornerSetupRatio = 0.5f;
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
                $"[BoardLightingView] 找不到 URP Rendering Layer '{_activePieceLayerName}'，" +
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

    #region IBoardLightingView
    public void SetMood(BoardLightingMood mood)
    {
        EnsureInitialized();

        float targetIntensity = GetMainIntensity(mood);
        float targetAngle = GetSpotAngle(mood);
        float cornerRatio = GetCornerRatio(mood);
        float duration = GetMoodFadeDuration(mood);

        FadeMainLight(targetIntensity, targetAngle, duration);
        FadeCornerLights(cornerRatio, duration);
    }

    public void PlayMainLightPulse(BoardLightingMood settleMood = BoardLightingMood.FocusBoard)
    {
        EnsureInitialized();

        float settleIntensity = GetMainIntensity(settleMood);
        float settleAngle = GetSpotAngle(settleMood);
        float cornerRatio = GetCornerRatio(settleMood);

        FadeCornerLights(cornerRatio, _pulseRiseDuration + _pulseSettleDuration);

        if (_mainLight == null) return;

        _mainLightSeq?.Kill();
        _mainLight.DOKill();

        _mainLightSeq = DOTween.Sequence().SetLink(gameObject);
        _mainLightSeq.Append(
            _mainLight.DOIntensity(_mainPulsePeakIntensity, _pulseRiseDuration).SetEase(Ease.OutCubic));
        _mainLightSeq.Join(
            DOTween.To(() => _mainLight.spotAngle, v => _mainLight.spotAngle = v, settleAngle,
                    _pulseRiseDuration + _pulseSettleDuration)
                .SetEase(Ease.OutQuad));
        _mainLightSeq.Append(
            _mainLight.DOIntensity(settleIntensity, _pulseSettleDuration).SetEase(Ease.InOutQuad));
    }

    public void SetCardLight(CardLightMode mode)
    {
        EnsureInitialized();

        float target = mode switch
        {
            CardLightMode.Active => _cardActiveIntensity,
            CardLightMode.SoftDim => _cardSoftDimIntensity,
            CardLightMode.Locked => _cardLockedIntensity,
            _ => _cardActiveIntensity
        };

        FadeCardLight(target, 0.25f);
    }

    public void SetActivePieceBreath(ActivePieceBreathMode mode)
    {
        EnsureInitialized();

        switch (mode)
        {
            case ActivePieceBreathMode.WeakBreath:
                StartActivePieceBreath(_weakBreathMin, _weakBreathMax, _weakBreathHalfPeriod);
                break;

            case ActivePieceBreathMode.StrongBreath:
                StartActivePieceBreath(_strongBreathMin, _strongBreathMax, _strongBreathHalfPeriod);
                break;

            case ActivePieceBreathMode.Steady:
                FadeActivePieceLight(_heldSteadyIntensity, 0.2f);
                break;

            case ActivePieceBreathMode.Off:
            default:
                FadeActivePieceLight(0f, 0.25f);
                break;
        }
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

    #region Mood Mapping
    private float GetMainIntensity(BoardLightingMood mood) => mood switch
    {
        BoardLightingMood.FocusBoard => _mainFocusIntensity,
        BoardLightingMood.SetupDim => _mainSetupDimIntensity,
        BoardLightingMood.EnemyTurn => _mainEnemyIntensity,
        _ => _mainBaseIntensity
    };

    private float GetSpotAngle(BoardLightingMood mood) => mood == BoardLightingMood.FocusBoard
        ? _initialMainSpotAngle * _mainFocusSpotAngleRatio
        : _initialMainSpotAngle;

    private float GetCornerRatio(BoardLightingMood mood) => mood switch
    {
        BoardLightingMood.FocusBoard => _cornerFocusRatio,
        BoardLightingMood.SetupDim => _cornerSetupRatio,
        _ => 1f
    };

    private float GetMoodFadeDuration(BoardLightingMood mood) => mood switch
    {
        BoardLightingMood.FocusBoard => 0.25f,
        BoardLightingMood.EnemyTurn => 0.45f,
        _ => _defaultFadeDuration
    };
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