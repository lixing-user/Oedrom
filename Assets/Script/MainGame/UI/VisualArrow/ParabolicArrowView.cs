using UnityEngine;

/// <summary>
/// 模型長度軸 / 朝上軸的選項（以「模型 Mesh 本身的區域座標」為準）
/// </summary>
public enum ModelAxis
{
    PositiveX, NegativeX,
    PositiveY, NegativeY,
    PositiveZ, NegativeZ
}

public class ParabolicArrowView : MonoBehaviour
{
    [Header("視覺元件")]
    public MeshFilter BodyMeshFilter;


    [Header("模型軸向設定")]
    [Tooltip("模型『尖端』所指的方向（Mesh 區域座標）。你的模型尖端朝上，請選 PositiveY")]
    public ModelAxis ForwardAxis = ModelAxis.PositiveY;
    [Tooltip("模型『平面法線』方向，彎曲後會朝向世界上方。必須與 ForwardAxis 垂直")]
    public ModelAxis UpAxis = ModelAxis.PositiveX;
    [Tooltip("箭頭頭部佔模型總長的比例（從尖端往回算）。頭部不會被拉伸")]
    [Range(0f, 0.9f)] public float HeadLengthRatio = 0.25f;
    [Tooltip("模型最終大小倍率（世界單位 / Mesh 單位）。同時影響箭身寬度與頭部長度")]
    public float ModelScale = 1f;
    [Tooltip("路徑很短時，頭部最多佔曲線長度的比例，避免頭部比整條路徑還長")]
    [Range(0.1f, 0.9f)] public float MaxHeadFraction = 0.5f;
    [Tooltip("是否把模型截面置中到曲線上（Pivot 不在中心時很有用）")]
    public bool CenterCrossSection = true;


    [Header("曲線參數")]
    [Tooltip("拋物線的高度")]
    public float ArcHeight = 2.0f;
    [Tooltip("弧長查表的取樣數，越大越準確（影響不大，64 足夠）")]
    [Range(16, 256)] public int ArcLengthSamples = 64;


    [Header("動態特效")]
    [Tooltip("材質 UV 滾動的速度")]
    public float UvScrollSpeed = 1.0f;
    [Tooltip("UV 滾動方向")]
    public Vector2 UvScrollDirection = new Vector2(-1f, 0f);
    [Tooltip("3D 箭身材質是否也要滾動 UV（LineRenderer 材質固定會滾動）")]
    public bool ScrollBodyUV = false;


    [Header("地形貼齊設定")]
    [Tooltip("地形的 Layer，用於射線檢測高度")]
    public LayerMask SurfaceLayerMask;
    [Tooltip("箭頭起終點距離地面的額外高度")]
    public float HeightOffset = 0.5f;


    [Header("測試（僅限把 Prefab 直接放進場景測試時使用）")]
    [SerializeField] private bool _testOnStart = false;
    [SerializeField] private Vector3 _testEndOffset = new Vector3(4f, 0f, 3f);


    private Vector3 _startPos;
    private Vector3 _endPos;
    private Vector3 _controlPoint;
    private float[] _lenTable;      // 累積弧長表，長度 = 取樣數 + 1
    private float _curveLength;

    // Mesh 快取
    private Mesh _sourceMesh;
    private Mesh _bentMesh;
    private Vector3[] _srcVertices;
    private Vector3[] _srcNormals;
    private Vector4[] _srcTangents;
    private Vector3[] _dstVertices;
    private Vector3[] _dstNormals;
    private Vector4[] _dstTangents;

    private Material _bodyMaterial;
    private bool _isSetup;


    #region Unity Lifecycle
    private void Awake()
    {
        if (BodyMeshFilter != null)
        {
            InitBodyMesh();

            var bodyRenderer = BodyMeshFilter.GetComponent<MeshRenderer>();
            if (bodyRenderer != null && ScrollBodyUV)
            {
                _bodyMaterial = bodyRenderer.material;
            }
        }

        if (SurfaceLayerMask == 0) SurfaceLayerMask = LayerMask.GetMask("Terrain", "Board");
    }
    private void Start()
    {
        if (_testOnStart && !_isSetup)
        {
            Setup(transform.position, transform.position + _testEndOffset);
        }
    }

    private void Update()
    {
        if (UvScrollSpeed == 0f || _bodyMaterial == null) return;

        _bodyMaterial.mainTextureOffset = UvScrollDirection * (Time.time * UvScrollSpeed);
    }

    private void OnDestroy()
    {
        // 執行期複製出來的資源需要手動釋放，否則會累積在記憶體
        if (_bentMesh != null) Destroy(_bentMesh);
        if (_bodyMaterial != null) Destroy(_bodyMaterial);
    }
    #endregion

    #region Public API
    // 由 Service 呼叫：初始化箭頭的起點與終點
    public void Setup(Vector3 startWorldPos, Vector3 endWorldPos)
    {
        Vector3 startGround = AdjustHeightToTerrain(startWorldPos);
        Vector3 endGround = AdjustHeightToTerrain(endWorldPos);

        _startPos = startGround + Vector3.up * HeightOffset;
        _endPos = endGround + Vector3.up * HeightOffset;
        _controlPoint = (_startPos + _endPos) * 0.5f + Vector3.up * ArcHeight;

        BuildArcTable();

        if (_bentMesh != null) BendMesh();

        _isSetup = true;
    }
    #endregion

    #region Mesh Bending
    private void InitBodyMesh()
    {
        _sourceMesh = BodyMeshFilter.sharedMesh;
        if (_sourceMesh == null)
        {
            Debug.LogError("[ParabolicArrowView] BodyMeshFilter 沒有 Mesh。", this);
            return;
        }

        if (!_sourceMesh.isReadable)
        {
            Debug.LogError($"[ParabolicArrowView] Mesh「{_sourceMesh.name}」未開啟 Read/Write，無法彎曲。" +
                           "請到模型的 Import Settings > Model 勾選 Read/Write，並把 Mesh Compression 設為 Off。", this);
            return;
        }

        Vector3[] meshVertices = _sourceMesh.vertices;
        Vector3[] meshNormals = _sourceMesh.normals;
        Vector4[] meshTangents = _sourceMesh.tangents;
        int count = meshVertices.Length;

        // 把「箭頭模型物件相對於根物件的 Transform」（含旋轉與非等比縮放）烘進頂點。
        // 這樣腳本看到的形狀 = 你在 Prefab 編輯畫面中看到的形狀，
        // 不會因為模型物件上的 Scale (例如 0.13, 6.3, 2.7) 被忽略而變形。
        Matrix4x4 rel = transform.worldToLocalMatrix * BodyMeshFilter.transform.localToWorldMatrix;
        Matrix4x4 relNormal = rel.inverse.transpose;    // 法線需用反轉置矩陣，非等比縮放下才正確

        _srcVertices = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            _srcVertices[i] = rel.MultiplyPoint3x4(meshVertices[i]);
        }

        if (meshNormals.Length == count)
        {
            _srcNormals = new Vector3[count];
            _dstNormals = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                _srcNormals[i] = relNormal.MultiplyVector(meshNormals[i]).normalized;
            }
        }

        if (meshTangents.Length == count)
        {
            _srcTangents = new Vector4[count];
            _dstTangents = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                Vector4 t4 = meshTangents[i];
                Vector3 t = rel.MultiplyVector(new Vector3(t4.x, t4.y, t4.z)).normalized;
                _srcTangents[i] = new Vector4(t.x, t.y, t.z, t4.w);
            }
        }

        _dstVertices = new Vector3[count];

        // 每個箭頭實例使用自己的 Mesh 副本，避免互相影響或改到原始資產
        _bentMesh = Instantiate(_sourceMesh);
        _bentMesh.name = _sourceMesh.name + " (Bent)";
        _bentMesh.MarkDynamic();
        BodyMeshFilter.sharedMesh = _bentMesh;
    }

    private void BendMesh()
    {
        if (_curveLength < 1e-4f) return;

        Vector3 axF = AxisToVector(ForwardAxis);   // 模型長度方向（尖端）
        Vector3 axU = AxisToVector(UpAxis);        // 模型朝上方向
        if (Mathf.Abs(Vector3.Dot(axF, axU)) > 0.01f)
        {
            Debug.LogError("[ParabolicArrowView] ForwardAxis 與 UpAxis 必須互相垂直。", this);
            return;
        }
        Vector3 axR = Vector3.Cross(axU, axF);     // 模型右方向（左手座標系）

        int count = _srcVertices.Length;

        // ── Pass 1：統計模型在各軸上的範圍 ──
        float minF = float.MaxValue, maxF = float.MinValue;
        float minU = float.MaxValue, maxU = float.MinValue;
        float minS = float.MaxValue, maxS = float.MinValue;
        for (int i = 0; i < count; i++)
        {
            Vector3 v = _srcVertices[i];
            float f = Vector3.Dot(v, axF);
            float u = Vector3.Dot(v, axU);
            float s = Vector3.Dot(v, axR);
            if (f < minF) minF = f; if (f > maxF) maxF = f;
            if (u < minU) minU = u; if (u > maxU) maxU = u;
            if (s < minS) minS = s; if (s > maxS) maxS = s;
        }

        float modelLength = maxF - minF;
        if (modelLength < 1e-5f)
        {
            Debug.LogError("[ParabolicArrowView] 模型在 ForwardAxis 上的長度為 0，請檢查軸向設定。", this);
            return;
        }

        float uCenter = CenterCrossSection ? (minU + maxU) * 0.5f : 0f;
        float sCenter = CenterCrossSection ? (minS + maxS) * 0.5f : 0f;

        // ── 計算箭身 / 箭頭在曲線上各佔多長 ──
        float headModelLen = modelLength * HeadLengthRatio;
        float headStartF = maxF - headModelLen;
        float bodyModelLen = headStartF - minF;

        float scale = Mathf.Max(0.0001f, ModelScale);
        if (headModelLen > 1e-5f)
        {
            // 路徑太短時，等比縮小整支箭，讓頭部不超過上限
            float maxHeadWorld = _curveLength * MaxHeadFraction;
            if (headModelLen * scale > maxHeadWorld) scale = maxHeadWorld / headModelLen;
        }
        float headWorldLen = headModelLen * scale;
        float bodyWorldLen = Mathf.Max(0f, _curveLength - headWorldLen);

        // ── Pass 2：把每個頂點放到曲線上 ──
        Matrix4x4 worldToLocal = BodyMeshFilter.transform.worldToLocalMatrix;

        for (int i = 0; i < count; i++)
        {
            Vector3 v = _srcVertices[i];
            float f = Vector3.Dot(v, axF);
            float u = (Vector3.Dot(v, axU) - uCenter) * scale;
            float s = (Vector3.Dot(v, axR) - sCenter) * scale;

            // 沿曲線的弧長距離：箭身依比例拉伸，箭頭維持原比例
            float d;
            if (f <= headStartF)
            {
                d = bodyModelLen > 1e-5f ? (f - minF) / bodyModelLen * bodyWorldLen : 0f;
            }
            else
            {
                d = bodyWorldLen + (f - headStartF) * scale;
            }

            SampleCurve(d, out Vector3 pos, out Vector3 tangent);

            // 曲線上該點的座標系：tangent = 前進方向，right = 水平側向，up = 垂直於前兩者
            Vector3 right = Vector3.Cross(Vector3.up, tangent);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(tangent, right);

            Vector3 world = pos + right * s + up * u;
            _dstVertices[i] = worldToLocal.MultiplyPoint3x4(world);

            if (_dstNormals != null)
            {
                Vector3 n = _srcNormals[i];
                Vector3 nw = right * Vector3.Dot(n, axR) + up * Vector3.Dot(n, axU) + tangent * Vector3.Dot(n, axF);
                _dstNormals[i] = worldToLocal.MultiplyVector(nw).normalized;
            }

            if (_dstTangents != null)
            {
                Vector4 t4 = _srcTangents[i];
                Vector3 t3 = new Vector3(t4.x, t4.y, t4.z);
                Vector3 tw = right * Vector3.Dot(t3, axR) + up * Vector3.Dot(t3, axU) + tangent * Vector3.Dot(t3, axF);
                Vector3 tl = worldToLocal.MultiplyVector(tw).normalized;
                _dstTangents[i] = new Vector4(tl.x, tl.y, tl.z, t4.w);
            }
        }

        _bentMesh.vertices = _dstVertices;
        if (_dstNormals != null) _bentMesh.normals = _dstNormals;
        if (_dstTangents != null) _bentMesh.tangents = _dstTangents;
        _bentMesh.RecalculateBounds();
    }

    private static Vector3 AxisToVector(ModelAxis axis)
    {
        switch (axis)
        {
            case ModelAxis.PositiveX: return Vector3.right;
            case ModelAxis.NegativeX: return Vector3.left;
            case ModelAxis.PositiveY: return Vector3.up;
            case ModelAxis.NegativeY: return Vector3.down;
            case ModelAxis.PositiveZ: return Vector3.forward;
            default: return Vector3.back;
        }
    }
    #endregion

    private Vector3 AdjustHeightToTerrain(Vector3 flatPosition)
    {
        Vector3 rayStart = new Vector3(flatPosition.x, 100f, flatPosition.z);

        if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 200f, SurfaceLayerMask))
        {
            return hit.point; // 回傳打到地形的真實 3D 座標
        }

        // 如果沒打到（例如場景外），就回傳原本的座標
        return flatPosition;
    }

    //private void DrawArc()
    //{
    //    // 計算控制點 (Control Point)，決定拋物線的頂點
    //    Vector3 midPoint = (_startPos + _endPos) / 2f;
    //    Vector3 controlPoint = midPoint + Vector3.up * ArcHeight;

    //    // 計算貝茲曲線上的所有頂點
    //    for (int i = 0; i < Resolution; i++)
    //    {
    //        float t = i / (float)(Resolution - 1);
    //        Vector3 pointOnCurve = CalculateBezierPoint(t, _startPos, controlPoint, _endPos);
    //        LineRenderer.SetPosition(i, pointOnCurve);
    //    }

    //    // 處理箭頭頭部 (ArrowHead) 的位置與旋轉
    //    if (ArrowHead != null)
    //    {
    //        // 將箭頭放在最後一個點
    //        ArrowHead.position = _endPos;

    //        // 計算最後一小段的方向，讓箭頭指向終點
    //        Vector3 direction = (_endPos - LineRenderer.GetPosition(Resolution - 2)).normalized;
    //        if (direction != Vector3.zero)
    //        {
    //            ArrowHead.rotation = Quaternion.LookRotation(direction);
    //        }
    //    }
    //}
    #region Curve (Quadratic Bezier + Arc Length)
    // 建立累積弧長表，讓「沿曲線走 d 公尺」可以反查出 t，避免貝茲曲線 t 分佈不均造成箭身拉伸不均勻
    private void BuildArcTable()
    {
        int n = Mathf.Max(8, ArcLengthSamples);
        if (_lenTable == null || _lenTable.Length != n + 1) _lenTable = new float[n + 1];

        _lenTable[0] = 0f;
        Vector3 prev = _startPos;
        for (int i = 1; i <= n; i++)
        {
            Vector3 p = CalculateBezierPoint(i / (float)n);
            _lenTable[i] = _lenTable[i - 1] + Vector3.Distance(prev, p);
            prev = p;
        }
        _curveLength = _lenTable[n];
    }

    // 取得曲線上「距離起點 distance」處的位置與單位切線
    private void SampleCurve(float distance, out Vector3 position, out Vector3 tangent)
    {
        int n = _lenTable.Length - 1;
        distance = Mathf.Clamp(distance, 0f, _curveLength);

        int idx = System.Array.BinarySearch(_lenTable, distance);
        if (idx < 0) idx = ~idx;
        idx = Mathf.Clamp(idx, 1, n);

        float l0 = _lenTable[idx - 1];
        float l1 = _lenTable[idx];
        float segT = (l1 - l0) > 1e-6f ? (distance - l0) / (l1 - l0) : 0f;
        float t = (idx - 1 + segT) / n;

        position = CalculateBezierPoint(t);
        tangent = CalculateBezierTangent(t);
        if (tangent.sqrMagnitude < 1e-8f) tangent = Vector3.forward;
        tangent.Normalize();
    }

    private Vector3 CalculateBezierPoint(float t)
    {
        float u = 1f - t;
        return u * u * _startPos + 2f * u * t * _controlPoint + t * t * _endPos;
    }

    private Vector3 CalculateBezierTangent(float t)
    {
        return 2f * (1f - t) * (_controlPoint - _startPos) + 2f * t * (_endPos - _controlPoint);
    }
    #endregion
}
