using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;
using DG.Tweening;
using Zenject;

[System.Flags]
public enum TileMarks
{
    None = 0,
    Move = 1,     // 可移動
    Attack = 2,   // 可吃子
    Danger = 4,   // 落點在敵方攻擊範圍
}

public class TileView : MonoBehaviour
{
    [Header("子物件")]
    [FormerlySerializedAs("_visual")]
    [SerializeField] private Transform _highlight;             // 新 prefab
    [SerializeField] private Transform _attack;
    [SerializeField] private Transform _danger;

    [Header("Hover")]
    [SerializeField] private GameObject _hoverIndicator;   // 沿用的 indicator
    [SerializeField] private float _hoverSizeRatio = 1f;

    [Header("Collider")]
    [SerializeField] private float _colliderHeight = 1f;

    [Header("Attack Hover 跳動")]
    [SerializeField] private float _attackPopScale = 1.18f;
    [SerializeField] private float _attackPopUpDuration = 0.08f;
    [SerializeField] private float _attackPopDownDuration = 0.14f;

    public TilePosition Position { get; private set; }

    [Inject] private BoardSettings _settings;
    [Inject] private BoardDimensions _dimensions;


    private BoxCollider _collider;
    private Vector3 _highlightBaseScale;
    private Vector3 _attackBaseScale;
    private Vector3 _dangerBaseScale;
    private Vector3 _hoverBaseScale;
    private float _highlightMeasuredSize = 1f;
    private float _hoverMeasuredSize = 1f;
    private Vector3 _attackTargetScale;
    private bool _isHovering;
    private Sequence _attackPopSeq;

    #region Lifecycle
    private void Awake()
    {
        _collider = GetComponent<BoxCollider>();

        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        // 在改動 scale 之前，先記下 prefab 的原始 scale 與實際尺寸
        _highlightBaseScale = _highlight.localScale;
        _highlightMeasuredSize = MeasureSizeXZ(_highlight);

        if (_attack != null)
        {
            _attackBaseScale = _attack.localScale;
            _attackTargetScale = _attackBaseScale;
        }
        else Debug.LogError("[TileView] 尚未指定 Attack 模型", this);

        if (_danger != null) _dangerBaseScale = _danger.localScale;
        else Debug.LogError("[TileView] 尚未指定 Danger 模型", this);

        if (_hoverIndicator != null)
        {
            _hoverBaseScale = _hoverIndicator.transform.localScale;
            _hoverMeasuredSize = MeasureSizeXZ(_hoverIndicator.transform);
            _hoverIndicator.SetActive(false);
        }

        // 常態隱身（同時會停用子物件上的 Collider）
        SetMarks(TileMarks.None);
    }

    [Inject]
    public void Construct(TilePosition position, Vector3 localPosition)
    {
        Position = position;
        transform.localPosition = localPosition;
        gameObject.name = $"Tile_{position.X}_{position.Y}";
        gameObject.layer = LayerMask.NameToLayer("Tiles");   // root 固定 Tiles
    }

    private void Start() => ApplySize();

    private void OnDestroy()
    {
        _attackPopSeq?.Kill();
    }
    #endregion

    #region Core Methods
    private void ApplySize()
    {
        float size = _settings.TileVisualSize;

        // 等比縮放：不受旋轉影響，模型比例也不會變
        // 三個標記共用同一倍率，保留 prefab 裡調好的相對大小與錯角
        float factor = size / _highlightMeasuredSize;
        _highlight.localScale = _highlightBaseScale * factor;
        if (_attack != null)
        {
            _attackTargetScale = _attackBaseScale * factor;
            _attack.localScale = _attackTargetScale;
        }
        if (_danger != null) _danger.localScale = _dangerBaseScale * factor;

        if (_hoverIndicator != null)
            _hoverIndicator.transform.localScale =
                _hoverBaseScale * (size * _hoverSizeRatio / _hoverMeasuredSize);

        _collider.size = new Vector3(_dimensions.GridSpacing, _colliderHeight, _dimensions.GridSpacing);
        _collider.center = Vector3.zero;
    }

    // 量出子樹在 Tile 本地座標下的 XZ 邊長（不需要物件啟用，也不受 Board 縮放影響）
    private float MeasureSizeXZ(Transform target)
    {
        Matrix4x4 toTile = transform.worldToLocalMatrix;
        bool found = false;
        Bounds total = default;

        foreach (var mf in target.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;

            Bounds b = mf.sharedMesh.bounds;
            Matrix4x4 m = toTile * mf.transform.localToWorldMatrix;

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + new Vector3(
                    (i & 1) == 0 ? -b.extents.x : b.extents.x,
                    (i & 2) == 0 ? -b.extents.y : b.extents.y,
                    (i & 4) == 0 ? -b.extents.z : b.extents.z);

                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!found) { total = new Bounds(p, Vector3.zero); found = true; }
                else total.Encapsulate(p);
            }
        }

        float size = found ? Mathf.Max(total.size.x, total.size.z) : 0f;
        if (size < 0.0001f)
        {
            Debug.LogWarning($"[TileView] 量不到 {target.name} 的尺寸，改用 1", this);
            return 1f;
        }
        return size;
    }


    /// <summary>設定此格的標記。只要有任何標記，Highlight 一定同時顯示。</summary>
    public void SetMarks(TileMarks marks)
    {
        bool showAttack = (marks & TileMarks.Attack) != 0;

        SetActive(_highlight, marks != TileMarks.None);
        SetActive(_attack, showAttack);
        SetActive(_danger, (marks & TileMarks.Danger) != 0);

        if (!showAttack)
            ResetAttackPop();
    }

    public void SetHoverState(bool isHovering)
    {
        if (_isHovering == isHovering) return;
        _isHovering = isHovering;

        if (_hoverIndicator != null && _hoverIndicator.activeSelf != isHovering)
            _hoverIndicator.SetActive(isHovering);

        if (isHovering && _attack != null && _attack.gameObject.activeSelf)
            PlayAttackHoverPop();
    }

    private static void SetActive(Transform target, bool on)
    {
        if (target != null && target.gameObject.activeSelf != on)
            target.gameObject.SetActive(on);
    }
#endregion

    #region Attack Hover Pop Animation
    private void PlayAttackHoverPop()
    {
        _attackPopSeq?.Kill();
        _attack.localScale = _attackTargetScale;

        _attackPopSeq = DOTween.Sequence().SetLink(gameObject);
        _attackPopSeq.Append(
            _attack.DOScale(_attackTargetScale * _attackPopScale, _attackPopUpDuration)
                .SetEase(Ease.OutQuad));
        _attackPopSeq.Append(
            _attack.DOScale(_attackTargetScale, _attackPopDownDuration)
                .SetEase(Ease.OutBack));
    }

    private void ResetAttackPop()
    {
        _attackPopSeq?.Kill();
        _attackPopSeq = null;
        if (_attack != null)
            _attack.localScale = _attackTargetScale;
    }
    #endregion

    public class Factory : PlaceholderFactory<TilePosition, Vector3, TileView> { }
}
