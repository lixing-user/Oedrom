using UnityEngine;
using UnityEngine.Rendering;
using Zenject;

public class TileView : MonoBehaviour
{
    [Header("子物件")]
    [SerializeField] private Transform _visual;            // 新 prefab
    [SerializeField] private GameObject _hoverIndicator;   // 沿用的 indicator

    [Header("模型原生尺寸（scale=1 時的 XZ 邊長）")]
    [SerializeField] private float _visualNativeSize = 1f;
    [SerializeField] private float _hoverSizeRatio = 1f;

    [Header("Collider")]
    [SerializeField] private float _colliderHeight = 1f;

    public TilePosition Position { get; private set; }

    [Inject] private BoardSettings _settings;
    [Inject] private BoardDimensions _dimensions;


    private BoxCollider _collider;
    private Vector3 _visualBaseScale;
    private Vector3 _hoverBaseScale;
    private float _visualMeasuredSize = 1f;
    private float _hoverMeasuredSize = 1f;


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
        _visualBaseScale = _visual.localScale;
        _visualMeasuredSize = MeasureSizeXZ(_visual);

        if (_hoverIndicator != null)
        {
            _hoverBaseScale = _hoverIndicator.transform.localScale;
            _hoverMeasuredSize = MeasureSizeXZ(_hoverIndicator.transform);
            _hoverIndicator.SetActive(false);
        }

        // 常態隱身（同時會停用子物件上的 Collider）
        _visual.gameObject.SetActive(false);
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

    private void ApplySize()
    {
        float size = _settings.TileVisualSize;

        // 等比縮放：不受旋轉影響，模型比例也不會變
        _visual.localScale = _visualBaseScale * (size / _visualMeasuredSize);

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


    public void SetHighlight(bool on)
    {
        if (_visual.gameObject.activeSelf != on)
            _visual.gameObject.SetActive(on);
    }

    public void SetHoverState(bool isHovering)
    {
        if (_hoverIndicator != null && _hoverIndicator.activeSelf != isHovering)
            _hoverIndicator.SetActive(isHovering);
    }

    public class Factory : PlaceholderFactory<TilePosition, Vector3, TileView> { }
}
