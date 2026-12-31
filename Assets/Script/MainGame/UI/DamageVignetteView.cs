using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public interface IDamageVignetteView
{
    void PlayPulse(float intensityScale);
    void StopAndHide();
}

/// <summary>
/// 掛載於場景中的空物件（例如 ---UI---/UIManager/DamageVignetteController），
/// 透過 Inspector 參考純 UI 物件 DamageVignette 的 Image，讓 UI 本身不帶程式碼。
/// </summary>
public class DamageVignetteView : MonoBehaviour, IDamageVignetteView
{
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    [Header("純 UI 目標（Canvas_Overlay 下的 DamageVignette）")]
    [SerializeField] private Image _vignetteImage;

    [Header("視覺強度（對應 UIDamageVignette_Material 的 _Intensity）")]
    [SerializeField, Range(0f, 1.5f)] private float _basePeakIntensity = 0.8f;

    [Header("脈衝節奏")]
    [SerializeField] private float _attackDuration = 0.06f; // 快進：瞬間爆出痛感
    [SerializeField] private float _decayDuration = 1.55f;  // 慢出：餘韻退散

    private Material _instancedMaterial;
    private bool _hasIntensityProp;
    private Sequence _pulseSeq;

    private void Awake()
    {
        if (_vignetteImage == null)
        {
            Debug.LogWarning("[DamageVignetteView] 尚未指派 _vignetteImage，重傷紅框效果將不生效。");
            return;
        }

        // 防呆：確保全螢幕紅框絕對不會攔截棋盤或按鈕點擊
        _vignetteImage.raycastTarget = false;
        _vignetteImage.maskable = false;

        if (_vignetteImage.material != null && _vignetteImage.material != _vignetteImage.defaultMaterial)
        {
            _instancedMaterial = new Material(_vignetteImage.material);
            _vignetteImage.material = _instancedMaterial;
            _hasIntensityProp = _instancedMaterial.HasProperty(IntensityId);
        }

        ApplyVisual(0f, 0f);
        _vignetteImage.enabled = false;
    }

    public void PlayPulse(float intensityScale)
    {
        if (_vignetteImage == null) return;

        float peakIntensity = _basePeakIntensity * intensityScale;
        float peakAlpha = Mathf.Clamp01(intensityScale);

        _pulseSeq?.Kill();
        _vignetteImage.enabled = true;

        // SetUpdate(true) 確保 Checkmate 慢動作 (timeScale = 0.3f) 時演出依然流暢
        _pulseSeq = DOTween.Sequence()
            .SetUpdate(true)
            .SetLink(gameObject);

        // 快進到峰值
        _pulseSeq.Append(_vignetteImage.DOFade(peakAlpha, _attackDuration).SetEase(Ease.OutQuad));
        if (_hasIntensityProp)
        {
            _pulseSeq.Join(_instancedMaterial.DOFloat(peakIntensity, IntensityId, _attackDuration).SetEase(Ease.OutQuad));
        }

        // 慢出歸零
        _pulseSeq.Append(_vignetteImage.DOFade(0f, _decayDuration).SetEase(Ease.OutCubic));
        if (_hasIntensityProp)
        {
            _pulseSeq.Join(_instancedMaterial.DOFloat(0f, IntensityId, _decayDuration).SetEase(Ease.OutCubic));
        }

        _pulseSeq.OnComplete(() =>
        {
            ApplyVisual(0f, 0f);
            _vignetteImage.enabled = false;
        });
    }

    public void StopAndHide()
    {
        _pulseSeq?.Kill();
        _pulseSeq = null;

        if (_vignetteImage == null) return;

        ApplyVisual(0f, 0f);
        _vignetteImage.enabled = false;
    }

    private void ApplyVisual(float alpha, float shaderIntensity)
    {
        Color c = _vignetteImage.color;
        c.a = alpha;
        _vignetteImage.color = c;

        if (_hasIntensityProp && _instancedMaterial != null)
        {
            _instancedMaterial.SetFloat(IntensityId, shaderIntensity);
        }
    }

    private void OnDestroy()
    {
        _pulseSeq?.Kill();

        if (_instancedMaterial != null)
        {
            Destroy(_instancedMaterial);
        }
    }
}