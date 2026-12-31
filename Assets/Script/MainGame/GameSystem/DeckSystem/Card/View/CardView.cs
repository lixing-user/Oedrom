using ChessPieceCardProduction;
using DG.Tweening;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// Presentation/Hand/CardView.cs (純 UI 組件，無注入)
public class CardView : MonoBehaviour
{
    #region Fields & Properties
    public CardID PieceId { get; private set; }

    private GameObject brokenOverlay;
    private Renderer _cardRenderer;
    private Material _instanceMaterial;

    public CardConfig chessPieceData;
    public ChessPieceType[] types;

    public Image[] typeImage;

    [SerializeField] private Renderer[] glowRenderers;   // 在 prefab 裡指定；留空則抓全部啟用中的子 Renderer
    [SerializeField, ColorUsage(false, true)]            // 讓 Inspector 出現 HDR 色票
    private Color hoverEmission = new Color(0.3f, 0.3f, 0.3f);

    [SerializeField, Range(0f, 1f)] private float dimBrightness = 0.45f;
    [SerializeField, Min(0f)] private float dimFadeDuration = 0.25f;
    private float _dimAmount;      // 實際顯示用：0 = 正常，1 = 完全變暗
    private Tween _dimTween;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private Color[] _baseColors = System.Array.Empty<Color>();

    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    private Material[] _materials = System.Array.Empty<Material>();
    private bool _hovered, _dimmed;

    #endregion

    private void Awake()
    {
        var src = (glowRenderers != null && glowRenderers.Length > 0)
            ? glowRenderers
            : GetComponentsInChildren<Renderer>(false);

        _materials = src.SelectMany(r => r.materials).ToArray();
        foreach (var m in _materials)
            if (m.HasProperty(EmissionId)) m.EnableKeyword("_EMISSION");


        _baseColors = _materials
            .Select(m => m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.white)
            .ToArray();

        if (_hovered || _dimmed) ApplyVisual();
    }

    private void Start()
    {
        _cardRenderer = GetComponent<Renderer>();
        if (_cardRenderer != null)
        {
            _instanceMaterial = _cardRenderer.material;
        }
    }

    private void OnDestroy()
    {
        _dimTween?.Kill();
        if (_cardRenderer != null &&
            _cardRenderer.material != _cardRenderer.sharedMaterial)
        {
            Destroy(_cardRenderer.material);
        }

        foreach (var m in _materials) if (m != null) Destroy(m);
        _materials = System.Array.Empty<Material>();
        _baseColors = System.Array.Empty<Color>();
    }

    public void Initialize(HandCard handCard)
    {
        UpdateCardDisplay(handCard);
    }

    public void UpdateCardDisplay(HandCard handCard)
    {
    }

    public void SetHovered(bool on)
    {
        if (_hovered == on) return;
        _hovered = on;
        ApplyVisual();
    }

    public void SetDimmed(bool on, bool immediate = false)
    {
        bool changed = _dimmed != on;
        _dimmed = on;
        float target = on ? 1f : 0f;

        // 立即套用：新生成的牌、Awake 之前被呼叫、或把時間設為 0
        if (immediate || _materials.Length == 0 || dimFadeDuration <= 0f)
        {
            _dimTween?.Kill();
            _dimAmount = target;
            ApplyVisual();
            return;
        }

        if (!changed) return;   // 已經朝同一個目標在跑，不要重開

        _dimTween?.Kill();
        // 中途反向時，依剩餘距離縮短時間，速度才一致
        float duration = dimFadeDuration * Mathf.Abs(target - _dimAmount);
        _dimTween = DOTween.To(() => _dimAmount, v => { _dimAmount = v; ApplyVisual(); }, target, duration)
            .SetEase(Ease.OutQuad)
            .SetUpdate(true)      // 不受 timeScale 影響，和 HandCardContainer 的 tween 一致
            .SetLink(gameObject);
    }

    private void ApplyVisual()
    {
        // 優先順序：Dimmed > Hovered > Normal
        Color emission = _hovered ? Color.Lerp(hoverEmission, Color.black, _dimAmount) : Color.black;
        float k = Mathf.Lerp(1f, dimBrightness, _dimAmount);

        for (int i = 0; i < _materials.Length; i++)
        {
            var m = _materials[i];
            if (m == null) continue;
            if (m.HasProperty(EmissionId)) m.SetColor(EmissionId, emission);
            if (m.HasProperty(BaseColorId) && i < _baseColors.Length)
            {
                var c = _baseColors[i];
                m.SetColor(BaseColorId, new Color(c.r * k, c.g * k, c.b * k, c.a));
            }
        }
    }

    private void ApplyStatusVisuals(CardStatus status)
    {
        Color statusColor = (status == CardStatus.broken)
            ? Color.yellow
            : Color.white;

        if (_instanceMaterial != null)
            _instanceMaterial.color = statusColor;

        if (brokenOverlay != null)
            brokenOverlay.SetActive(status == CardStatus.broken);
    }
}