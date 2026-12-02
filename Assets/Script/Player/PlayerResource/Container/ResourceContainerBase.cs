using UnityEngine;
using UnityEngine.UI;
using Zenject;

public abstract class ResourceContainerBase : MonoBehaviour
{
    [SerializeField] protected Image _resourceBar;
    [SerializeField] protected int _segmentCount = 10;
    [SerializeField] protected float _gapWidth = 0.03f;

    protected IResourceManager _resourceManager;
    protected SignalBus _signalBus;

    protected abstract VariableType ResourceType { get; }
    protected abstract float MaxValue { get; }

    // ───── 子類別可覆寫的擴充點 ─────

    /// <summary>true = 分格 Shader 材質；false = 原生 Image.fillAmount</summary>
    protected virtual bool UseSegmentedShader => true;

    /// <summary>把 0~1 的比例轉成實際顯示的填充值。預設為分格階梯，可覆寫成連續值。</summary>
    protected virtual float QuantizeFill(float pct)
    {
        // +0.0001f 避免浮點誤差造成少一格（例如 5.9999 → 5）
        int blocks = Mathf.FloorToInt(pct * _segmentCount + 0.0001f);
        return (float)blocks / _segmentCount;
    }

    /// <summary>
    /// 把算好的 fill (0~1) 套到畫面上。子類別可覆寫成動畫版本。
    /// instant = true 代表不要播動畫（初次顯示、面板重新開啟）。
    /// </summary>
    protected virtual void ApplyFill(float fill, bool instant)
    {
        if (_useShaderPath)
        {
            _instancedMaterial.SetFloat(SegmentCountID, _segmentCount);
            _instancedMaterial.SetFloat(FillAmountID, fill);
            _instancedMaterial.SetFloat(GapWidthID, _gapWidth);
        }
        else if (_resourceBar != null)
        {
            _resourceBar.fillAmount = fill;
        }
    }

    /// <summary>數值更新完成後的通知，用來更新數字欄位等附屬 UI。</summary>
    protected virtual void OnValueUpdated(float currentValue, bool instant) { }

    // ──────────────────────────────────

    private Material _instancedMaterial;
    private bool _useShaderPath;
    private bool _snapNextUpdate; // OnEnable 時為 true：第一次更新不播動畫

    private static readonly int SegmentCountID = Shader.PropertyToID("_SegmentCount");
    private static readonly int FillAmountID = Shader.PropertyToID("_FillAmount");
    private static readonly int GapWidthID = Shader.PropertyToID("_GapWidth");
    private static readonly int SpriteUVRectID = Shader.PropertyToID("_SpriteUVRect");

    [Inject]
    public void Construct(IResourceManager resourceManager, SignalBus signalBus)
    {
        _resourceManager = resourceManager;
        _signalBus = signalBus;
    }

    protected virtual void Awake()
    {
        _useShaderPath = UseSegmentedShader && TryCreateMaterialInstance();

        if (!_useShaderPath)
            SetupImageFill();
    }

    private bool TryCreateMaterialInstance()
    {
        if (_resourceBar == null) return false;

        var baseMat = _resourceBar.material;
        // Graphic.material 永遠不為 null，必須用 HasProperty 判斷是不是分格材質
        if (baseMat == null || !baseMat.HasProperty(FillAmountID))
        {
            Debug.LogWarning(
                $"[{name}] 材質 '{baseMat?.shader.name}' 沒有 _FillAmount，改用 Image.fillAmount", this);
            return false;
        }

        _instancedMaterial = new Material(baseMat);
        _resourceBar.material = _instancedMaterial;

        if (_resourceBar.sprite != null)
        {
            Vector4 uvRect = UnityEngine.Sprites.DataUtility.GetOuterUV(_resourceBar.sprite);
            _instancedMaterial.SetVector(SpriteUVRectID, uvRect);
        }
        return true;
    }

    private void SetupImageFill()
    {
        if (_resourceBar == null) return;

        if (_resourceBar.sprite == null)
            Debug.LogWarning($"[{name}] Image 沒有 Source Image，Filled 模式在沒有 Sprite 時不會生效", this);

        if (_resourceBar.type != Image.Type.Filled)
        {
            Debug.LogWarning($"[{name}] Image Type 不是 Filled，已自動改為 Filled / Horizontal / Left", this);
            _resourceBar.type = Image.Type.Filled;
            _resourceBar.fillMethod = Image.FillMethod.Horizontal;
            _resourceBar.fillOrigin = (int)Image.OriginHorizontal.Left;
        }
    }

    protected virtual void OnDestroy()
    {
        if (_instancedMaterial != null)
            Destroy(_instancedMaterial);
    }

    protected virtual void OnEnable()
    {
        _snapNextUpdate = true;
        UpdateResourceBar(_resourceManager.GetVariable(ResourceType));
        _signalBus.Subscribe<ResourceChangedSignal>(OnResourceChanged);
    }

    protected virtual void OnDisable()
    {
        _signalBus.TryUnsubscribe<ResourceChangedSignal>(OnResourceChanged);
    }

    protected virtual void OnResourceChanged(ResourceChangedSignal signal)
    {
        if (signal.Type == ResourceType)
            UpdateResourceBar(signal.Value);
    }

    // 簽章刻意維持 (float)，避免破壞 Morale / Popularity 若已有的覆寫
    protected virtual void UpdateResourceBar(float currentValue)
    {
        bool instant = _snapNextUpdate;
        _snapNextUpdate = false;

        float max = MaxValue;
        if (max <= 0f)
        {
            Debug.LogWarning($"[{name}] MaxValue 為 0 或負數，無法計算比例！", this);
            return;
        }

        float pct = Mathf.Clamp01(currentValue / max);
        ApplyFill(QuantizeFill(pct), instant);
        OnValueUpdated(currentValue, instant);
    }
}