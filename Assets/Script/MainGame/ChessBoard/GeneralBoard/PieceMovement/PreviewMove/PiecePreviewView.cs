using DG.Tweening;
using UnityEngine;

public interface IPiecePreviewView
{
    int PathSampleCount { get; }
    float PathHeightOffset { get; }

    void ShowFreeDrag(GameObject prefab, Material teamMaterial, Vector3 targetWorldPos);
    void ShowSnapped(GameObject prefab, Material teamMaterial, Vector3 worldPos);
    void ShowMovePath(Vector3[] points, int count);
    void ClearMovePath();
    void SetDangerWarning(bool isDangerous);
    void ClearDragging();
    void ClearSnapped();
    void ClearAll();
}

public class PiecePreviewView : MonoBehaviour, IPiecePreviewView
{
    [Header("預覽棋子設定")]
    [SerializeField] private float _smoothSpeed = 20f;
    [SerializeField] private float _previewScale = 1.0f;
    [SerializeField] private float _previewAlpha = 0.6f;

    [Header("危險預警設定")]
    [SerializeField] private GameObject _dangerIconPrefab;
    [SerializeField] private float _dangerIconYOffset = 1.6f;
    [SerializeField] private float _iconBobAmplitude = 0.08f;
    [SerializeField] private float _iconBobSpeed = 5f;
    [SerializeField] private float _shakeAngle = 4f;
    [SerializeField] private float _shakeSpeed = 28f;

    [Header("移動路徑線設定（複用推薦路線材質）")]
    [SerializeField] private LineRenderer _movePathLine;
    [SerializeField, Min(2)] private int _pathSamples = 6;
    [SerializeField] private float _pathHeightOffset = 0.35f;

    private GameObject _freeDragInstance;
    private GameObject _snappedInstance;
    private GameObject _currentFreeDragPrefab;
    private GameObject _currentSnappedPrefab;
    private Vector3 _targetDragPosition;
    private bool _isFreeDragging;

    private GameObject _dangerIconInstance;
    private Vector3 _dangerIconBaseScale = Vector3.one;
    private Quaternion _basePreviewRotation = Quaternion.identity;
    private bool _isDangerous;

    public int PathSampleCount => Mathf.Max(2, _pathSamples);
    public float PathHeightOffset => _pathHeightOffset;

    #region Unity Lifecycle
    private void Awake()
    {
        if (_movePathLine != null)
        {
            _movePathLine.enabled = false;
            _movePathLine.useWorldSpace = true;
            SetLayerRecursive(_movePathLine.gameObject, LayerMask.NameToLayer("Ignore Raycast"));
        }
    }

    private void Update()
    {
        if (_isFreeDragging && _freeDragInstance != null)
        {
            _freeDragInstance.transform.position = Vector3.Lerp(
                _freeDragInstance.transform.position,
                _targetDragPosition,
                Time.deltaTime * _smoothSpeed
            );
        }

        UpdateDangerWarningVisuals();
    }

    private void OnDestroy()
    {
        ClearAll();
        DestroyInstance(ref _dangerIconInstance);
    }
    #endregion

    #region IPiecePreviewView
    public void ShowFreeDrag(GameObject prefab, Material teamMaterial, Vector3 targetWorldPos)
    {
        ClearSnappedInstanceOnly();

        if (_freeDragInstance == null || _currentFreeDragPrefab != prefab)
        {
            DestroyInstance(ref _freeDragInstance);
            _currentFreeDragPrefab = prefab;
            _freeDragInstance = CreatePreviewInstance(prefab, teamMaterial);

            if (_freeDragInstance != null)
                _freeDragInstance.transform.position = targetWorldPos;
        }

        if (_freeDragInstance != null)
        {
            _isFreeDragging = true;
            _targetDragPosition = targetWorldPos;
        }
    }

    public void ShowSnapped(GameObject prefab, Material teamMaterial, Vector3 worldPos)
    {
        _isFreeDragging = false;
        ClearFreeDragInstanceOnly();

        if (_snappedInstance == null || _currentSnappedPrefab != prefab)
        {
            DestroyInstance(ref _snappedInstance);
            _currentSnappedPrefab = prefab;
            _snappedInstance = CreatePreviewInstance(prefab, teamMaterial);
        }

        if (_snappedInstance != null)
        {
            _snappedInstance.transform.position = worldPos;
        }
    }

    public void ShowMovePath(Vector3[] points, int count)
    {
        if (_movePathLine == null || points == null || count < 2)
        {
            ClearMovePath();
            return;
        }

        _movePathLine.positionCount = count;
        for (int i = 0; i < count; i++)
        {
            _movePathLine.SetPosition(i, points[i]);
        }

        _movePathLine.enabled = true;
    }

    public void ClearMovePath()
    {
        if (_movePathLine != null)
            _movePathLine.enabled = false;
    }

    public void SetDangerWarning(bool isDangerous)
    {
        if (_isDangerous == isDangerous)
            return;

        _isDangerous = isDangerous;

        if (_isDangerous)
        {
            ShowDangerIcon();
        }
        else
        {
            HideDangerIcon();
            ResetActivePreviewRotation();
        }
    }

    public void ClearDragging()
    {
        _isFreeDragging = false;
        ClearFreeDragInstanceOnly();
        SyncWarningVisibilityWithPreview();
    }

    public void ClearSnapped()
    {
        ClearSnappedInstanceOnly();
        SyncWarningVisibilityWithPreview();
    }

    public void ClearAll()
    {
        _isFreeDragging = false;
        ClearFreeDragInstanceOnly();
        ClearSnappedInstanceOnly();
        ClearMovePath();
        SetDangerWarning(false);
    }
    #endregion

    #region 危險預警表現
    private GameObject GetActivePreview()
    {
        return _freeDragInstance != null ? _freeDragInstance : _snappedInstance;
    }

    private void UpdateDangerWarningVisuals()
    {
        if (!_isDangerous)
            return;

        GameObject activePreview = GetActivePreview();
        if (activePreview == null)
        {
            HideDangerIcon();
            return;
        }

        float angleZ = Mathf.Sin(Time.time * _shakeSpeed) * _shakeAngle;
        float angleX = Mathf.Cos(Time.time * _shakeSpeed * 1.37f) * (_shakeAngle * 0.5f);
        activePreview.transform.rotation = _basePreviewRotation * Quaternion.Euler(angleX, 0f, angleZ);

        if (_dangerIconInstance != null)
        {
            if (!_dangerIconInstance.activeSelf)
                ShowDangerIcon();

            float bobOffset = Mathf.Sin(Time.time * _iconBobSpeed) * _iconBobAmplitude;
            _dangerIconInstance.transform.position =
                activePreview.transform.position + Vector3.up * (_dangerIconYOffset + bobOffset);

            Camera cam = Camera.main;
            if (cam != null)
                _dangerIconInstance.transform.rotation = cam.transform.rotation;
        }
    }

    private void ShowDangerIcon()
    {
        if (_dangerIconPrefab == null || GetActivePreview() == null)
            return;

        if (_dangerIconInstance == null)
        {
            _dangerIconInstance = Instantiate(_dangerIconPrefab);
            _dangerIconBaseScale = _dangerIconInstance.transform.localScale;
            SetLayerRecursive(_dangerIconInstance, LayerMask.NameToLayer("Ignore Raycast"));

            foreach (var col in _dangerIconInstance.GetComponentsInChildren<Collider>())
                col.enabled = false;
        }

        _dangerIconInstance.SetActive(true);
        _dangerIconInstance.transform.DOKill();
        _dangerIconInstance.transform.localScale = Vector3.zero;
        _dangerIconInstance.transform
            .DOScale(_dangerIconBaseScale, 0.18f)
            .SetEase(Ease.OutBack)
            .SetLink(_dangerIconInstance);
    }

    private void HideDangerIcon()
    {
        if (_dangerIconInstance == null)
            return;

        _dangerIconInstance.transform.DOKill();
        _dangerIconInstance.SetActive(false);
    }

    private void ResetActivePreviewRotation()
    {
        GameObject activePreview = GetActivePreview();
        if (activePreview != null)
            activePreview.transform.rotation = _basePreviewRotation;
    }

    private void SyncWarningVisibilityWithPreview()
    {
        if (GetActivePreview() == null)
            SetDangerWarning(false);
    }
    #endregion

    #region 預覽實例建立與清理
    private GameObject CreatePreviewInstance(GameObject prefab, Material teamMaterial)
    {
        if (prefab == null) return null;

        GameObject instance = Instantiate(prefab);
        instance.transform.localScale = Vector3.one * _previewScale;
        _basePreviewRotation = instance.transform.rotation;
        SetupPreviewVisuals(instance, teamMaterial);
        return instance;
    }

    private void SetupPreviewVisuals(GameObject instance, Material teamMaterial)
    {
        SetLayerRecursive(instance, LayerMask.NameToLayer("Ignore Raycast"));

        foreach (var col in instance.GetComponentsInChildren<Collider>())
            col.enabled = false;

        foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>())
        {
            if (teamMaterial != null)
                renderer.material = teamMaterial;

            foreach (var material in renderer.materials)
            {
                material.SetFloat("_Mode", 3);
                material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.DisableKeyword("_ALPHATEST_ON");
                material.EnableKeyword("_ALPHABLEND_ON");
                material.renderQueue = 3000;

                Color color = material.color;
                color.a = 0f;
                material.color = color;

                material.DOFade(_previewAlpha, 0.2f).SetLink(instance);
            }
        }
    }

    private void ClearFreeDragInstanceOnly()
    {
        DestroyInstance(ref _freeDragInstance);
        _currentFreeDragPrefab = null;
    }

    private void ClearSnappedInstanceOnly()
    {
        DestroyInstance(ref _snappedInstance);
        _currentSnappedPrefab = null;
    }

    private static void DestroyInstance(ref GameObject instance)
    {
        if (instance != null)
        {
            Destroy(instance);
            instance = null;
        }
    }

    private static void SetLayerRecursive(GameObject obj, int newLayer)
    {
        obj.layer = newLayer;
        foreach (Transform child in obj.transform)
            SetLayerRecursive(child.gameObject, newLayer);
    }
    #endregion
}