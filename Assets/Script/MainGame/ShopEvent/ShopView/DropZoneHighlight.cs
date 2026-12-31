using UnityEngine;

public class DropZoneHighlight : MonoBehaviour
{
    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private static readonly int FadeId = Shader.PropertyToID("_Fade");
    private static readonly int HoverId = Shader.PropertyToID("_Hover");
    private static readonly int HeightMinId = Shader.PropertyToID("_HeightMin");
    private static readonly int HeightMaxId = Shader.PropertyToID("_HeightMax");

    private static readonly string[] RequiredProps =
        { "_Tint", "_Fade", "_Hover", "_HeightMin", "_HeightMax" };

    [SerializeField] private Renderer _renderer;

    [Tooltip("此區域的發光顏色（HDR，>1 的亮度配合 Bloom 才會真的「發光」）")]
    [SerializeField, ColorUsage(true, true)] private Color _tint = new Color(0.2f, 1.2f, 1.5f, 1f);

    [Tooltip("淡入淡出速度（1/秒）。6 約 0.17 秒完成")]
    [SerializeField] private float _fadeSpeed = 6f;

    [Tooltip("游標懸停強化的過渡速度（1/秒）")]
    [SerializeField] private float _hoverSpeed = 12f;

    [Header("Height Gradient")]
    [Tooltip("勾選：Awake 時讀取 Renderer.localBounds 的 Y 範圍，自動餵給 _HeightMin/_HeightMax。\n" +
             "取消勾選：改用 Material 上手動設定的值。")]
    [SerializeField] private bool _autoHeightFromMesh = true;

    [Header("Debug")]
    [SerializeField] private bool _verbose;

    [Header("Runtime Debug（唯讀，改了無效）")]
    [SerializeField] private float _dbgFadeTarget;   // 有被 Show(true) 呼叫過 → 這裡會是 1
    [SerializeField] private float _dbgFade;         // 目前實際淡入值
    [SerializeField] private float _dbgHover;
    [SerializeField] private bool _dbgRendererOn;   // Renderer.enabled 現況
    [SerializeField] private float _dbgHeightMin;
    [SerializeField] private float _dbgHeightMax;

    private MaterialPropertyBlock _mpb;
    private float _fade, _hover;
    private float _fadeTarget, _hoverTarget;
    private float _heightMin, _heightMax;

    private void Awake()
    {
        _mpb = new MaterialPropertyBlock();
        if (_renderer == null) _renderer = GetComponentInChildren<Renderer>(true);
        if (_renderer == null)
        {
            Debug.LogError($"[DropZoneHighlight] {name}: 找不到 Renderer，請在 Inspector 指定。", this);
            enabled = false;
            return;
        }

        if (_autoHeightFromMesh)
        {
            Bounds b = _renderer.localBounds;   // Renderer 本地空間 = Shader Graph 的 Object Space
            _heightMin = b.min.y;
            _heightMax = b.max.y;
            _dbgHeightMin = _heightMin;
            _dbgHeightMax = _heightMax;
        }

        _renderer.enabled = false;
        ApplyProperties();
        ValidateMaterial(logOk: false);
    }

    /// <summary>顯示／隱藏此放置區（淡入淡出）。</summary>
    public void Show(bool visible)
    {
        if (_renderer == null) return;

        _fadeTarget = visible ? 1f : 0f;
        if (!visible) _hoverTarget = 0f;
        _dbgFadeTarget = _fadeTarget;

        if (_verbose) Debug.Log($"[DropZoneHighlight] {name}: Show({visible})", this);
    }

    /// <summary>拖曳中的卡牌是否正位於此區域上方。未顯示時忽略。</summary>
    public void SetHovered(bool hovered)
    {
        if (_renderer == null) return;

        _hoverTarget = (hovered && _fadeTarget > 0f) ? 1f : 0f;

        if (_verbose) Debug.Log($"[DropZoneHighlight] {name}: SetHovered({hovered}) → target={_hoverTarget}", this);
    }

    private void Update()
    {
        if (_renderer == null) return;
        if (_fade == _fadeTarget && _hover == _hoverTarget) return;   // 已到位：閒置時幾乎零開銷

        // 用 unscaledDeltaTime：商店若有暫停 / 慢動作，高亮動畫仍正常
        float dt = Time.unscaledDeltaTime;
        _fade = Mathf.MoveTowards(_fade, _fadeTarget, _fadeSpeed * dt);
        _hover = Mathf.MoveTowards(_hover, _hoverTarget, _hoverSpeed * dt);

        bool visible = _fade > 0.001f;                 // 完全透明時不畫，省 overdraw
        if (_renderer.enabled != visible) _renderer.enabled = visible;
        ApplyProperties();

        _dbgFade = _fade;
        _dbgHover = _hover;
        _dbgRendererOn = _renderer.enabled;
    }

    private void ApplyProperties()
    {
        _renderer.GetPropertyBlock(_mpb);
        _mpb.SetColor(TintId, _tint);
        _mpb.SetFloat(FadeId, _fade);
        _mpb.SetFloat(HoverId, _hover);
        if (_autoHeightFromMesh)
        {
            _mpb.SetFloat(HeightMinId, _heightMin);
            _mpb.SetFloat(HeightMaxId, _heightMax);
        }
        _renderer.SetPropertyBlock(_mpb);
    }

    private bool ValidateMaterial(bool logOk)
    {
        Material mat = _renderer != null ? _renderer.sharedMaterial : null;
        if (mat == null)
        {
            Debug.LogError($"[DropZoneHighlight] {name}: Renderer 沒有 Material。", this);
            return false;
        }

        var missing = new System.Text.StringBuilder();
        foreach (string p in RequiredProps)
            if (!mat.HasProperty(p)) missing.Append(p).Append("  ");

        if (missing.Length > 0)
        {
            Debug.LogWarning(
                $"[DropZoneHighlight] {name}: Shader '{mat.shader.name}' 缺少屬性 → {missing}\n" +
                "MPB 設定到不存在的屬性不會報錯，只會靜默無效。\n" +
                "請到 Shader Graph 的 Blackboard 確認：Exposed 已勾選，且 Reference 與上列名稱『完全一致』。", this);
            return false;
        }

        if (logOk)
        {
            Debug.Log(
                $"[DropZoneHighlight] {name}: Shader '{mat.shader.name}' 屬性齊全。\n" +
                $"renderQueue = {mat.renderQueue}（Transparent 應為 3000；2000 代表 Surface Type 仍是 Opaque）\n" +
                $"Object-space Y 範圍 = [{_heightMin:F4}, {_heightMax:F4}]", this);
        }
        return true;
    }

    // ───────── 右鍵選單（Play Mode 下對著 Component 標題右鍵 / 點齒輪）─────────
    [ContextMenu("Debug: Show")]
    private void DebugShow() => Show(true);

    [ContextMenu("Debug: Hide")]
    private void DebugHide() => Show(false);

    [ContextMenu("Debug: Show + Hover")]
    private void DebugShowHover() { Show(true); SetHovered(true); }

    [ContextMenu("Debug: Check Material Properties")]
    private void DebugCheckMaterial() => ValidateMaterial(logOk: true);
}