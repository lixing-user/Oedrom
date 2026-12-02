using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Zenject;


[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class MarchingCubes : MonoBehaviour
{
    [Inject] private BoardSettings _settings;
    [Inject] private ITerrainDataService _terrainDataService;
    [Inject] private readonly BoardDimensions _dimensions;

    private List<Vector3> vertices = new List<Vector3>();
    private List<int> triangles = new List<int>();
    public float[,,] heights;

    private MeshFilter meshFilter;
    private MeshCollider meshCollider;

    private Vector3 gridCenter;
    private Vector3 gridBounds;

    // 重複使用，避免每個方塊都 new 一次陣列
    private readonly float[] _cubeCorners = new float[8];

    #region Properties
    [SerializeField] private MarchingCubeSetting _marchingCubeSetting;
    [SerializeField] private bool visualizeNoise;

    [Header("Mesh Detail（新增欄位，不影響任何既有參數）")]
    [Tooltip("每個原始方塊在三個軸向各再切成 N 份。\n1 = 與原本完全相同\n2 = 階梯高度與水平步距都減半（三角形約 4 倍）\n3 = 約 9 倍")]
    [SerializeField, Range(1, 4)] private int subdivision = 2;

    private int width;
    private int height;
    private float resolution;
    private float noiseScale;
    private float heightThreshold;
    private bool use3DNoise;

    [Inject]
    private void Init(BoardSettings settings)
    {
        width = _marchingCubeSetting.width;
        height = _marchingCubeSetting.height;
        resolution = _marchingCubeSetting.resolution;
        noiseScale = _marchingCubeSetting.noiseScale;
        heightThreshold = _marchingCubeSetting.heightThreshold;
        use3DNoise = _marchingCubeSetting.use3DNoise;

        heights = _marchingCubeSetting.heights;
    }
    #endregion


    #region Initialize
    void Start()
    {
        gameObject.layer = LayerMask.NameToLayer("Terrain");
        meshFilter = GetComponent<MeshFilter>();
        meshCollider = GetComponent<MeshCollider>();

        gridCenter = _settings.BoardCenter;
        gridBounds = _dimensions.GridBounds;

        SetHeights();   // 未更動：粗網格 heights 仍照舊產生，其他系統讀它不受影響
        MarchCubes();
        SetMesh();
    }



    private void SetMesh()
    {
        Mesh mesh = new Mesh();
        mesh.name = "MarchingCubes Generated Terrain";

        // 預設 16 位元索引最多 65535 個頂點；細分後很容易超過，所以固定用 32 位元
        mesh.indexFormat = IndexFormat.UInt32;

        mesh.vertices = vertices.ToArray();
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateNormals();

        meshFilter.mesh = mesh;
        if (meshCollider != null)
            meshCollider.sharedMesh = mesh;
    }

    private void SetHeights()
    {
        heights = new float[width + 1, height + 1, width + 1];
        for (int x = 0; x < width + 1; x++)
        {
            for (int y = 0; y < height + 1; y++)
            {
                for (int z = 0; z < width + 1; z++)
                {
                    if (use3DNoise)
                    {
                        float currentHeight = PerlinNoise3D((float)x / width * noiseScale, (float)y / height * noiseScale, (float)z / width * noiseScale);
                        heights[x, y, z] = currentHeight;
                    }
                    else
                    {
                        float currentHeight = height * Mathf.PerlinNoise(x * noiseScale, z * noiseScale);
                        float distToSufrace;
                        if (y <= currentHeight - 0.5f)
                            distToSufrace = 0f;
                        else if (y > currentHeight + 0.5f)
                            distToSufrace = 1f;
                        else if (y > currentHeight)
                            distToSufrace = y - currentHeight;
                        else
                            distToSufrace = currentHeight - y;
                        heights[x, y, z] = distToSufrace;
                    }
                }
            }
        }
    }

    private void MarchCubes()
    {
        vertices.Clear();
        triangles.Clear();

        int n = Mathf.Max(1, subdivision);
        int fineWidth = width * n;
        int fineHeight = height * n;
        float step = resolution / n;    // 細分後每個小方塊的邊長（local 單位）

        // n == 1 直接沿用 heights，輸出與原本逐頂點相同
        float[,,] density = (n == 1) ? heights : BuildFineDensity(n);

        for (int x = 0; x < fineWidth; x++)
        {
            for (int y = 0; y < fineHeight; y++)
            {
                for (int z = 0; z < fineWidth; z++)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3Int c = MarchingTable.Corners[i];
                        _cubeCorners[i] = density[x + c.x, y + c.y, z + c.z];
                    }
                    MarchCube(new Vector3(x, y, z), _cubeCorners, step);
                }
            }
        }

        Debug.Log($"[MarchingCubes] subdivision={n}, vertices={vertices.Count}, triangles={triangles.Count / 3}");
    }

    /// <summary>
    /// 在 N 倍密度的格點上重新取樣同一個密度函數（公式與 SetHeights 相同，只是座標取到小數）。
    /// 不寫入 heights，所以其他讀取 heights 的程式不受影響。
    /// </summary>
    private float[,,] BuildFineDensity(int n)
    {
        int fineWidth = width * n;
        int fineHeight = height * n;
        float inv = 1f / n;

        var fine = new float[fineWidth + 1, fineHeight + 1, fineWidth + 1];

        for (int x = 0; x <= fineWidth; x++)
        {
            float cx = x * inv;     // 換回原始格點座標
            for (int z = 0; z <= fineWidth; z++)
            {
                float cz = z * inv;

                // 2D 模式下，表面高度只跟 (x, z) 有關，每一欄只算一次
                float surface = use3DNoise ? 0f : height * Mathf.PerlinNoise(cx * noiseScale, cz * noiseScale);

                for (int y = 0; y <= fineHeight; y++)
                {
                    float cy = y * inv;

                    if (use3DNoise)
                    {
                        fine[x, y, z] = PerlinNoise3D(cx / width * noiseScale, cy / height * noiseScale, cz / width * noiseScale);
                    }
                    else
                    {
                        float distToSurface;
                        if (cy <= surface - 0.5f)
                            distToSurface = 0f;
                        else if (cy > surface + 0.5f)
                            distToSurface = 1f;
                        else if (cy > surface)
                            distToSurface = cy - surface;
                        else
                            distToSurface = surface - cy;
                        fine[x, y, z] = distToSurface;
                    }
                }
            }
        }
        return fine;
    }
    #endregion


    #region Sub Methods
    private float PerlinNoise3D(float x, float y, float z)
    {
        float xy = Mathf.PerlinNoise(x, y);
        float xz = Mathf.PerlinNoise(x, z);
        float yz = Mathf.PerlinNoise(y, z);
        float yx = Mathf.PerlinNoise(y, x);
        float zx = Mathf.PerlinNoise(z, x);
        float zy = Mathf.PerlinNoise(z, y);
        return (xy + xz + yz + yx + zx + zy) / 6;
    }

    private int GetConfigIndex(float[] cubeCorners)
    {
        int configIndex = 0;
        for (int i = 0; i < 8; i++)
        {
            if (cubeCorners[i] > heightThreshold)
                configIndex |= 1 << i;
        }
        return configIndex;
    }

    private void OnDrawGizmosSelected()
    {
        if (!visualizeNoise || !Application.isPlaying)
            return;

        for (int x = 0; x < width + 1; x++)
        {
            for (int y = 0; y < height + 1; y++)
            {
                for (int z = 0; z < width + 1; z++)
                {
                    Gizmos.color = new Color(heights[x, y, z], heights[x, y, z], heights[x, y, z], 1);
                    Vector3 point = new Vector3(x * resolution, y * resolution, z * resolution) - _terrainDataService.gridBounds + _terrainDataService.gridCenter;
                    Gizmos.DrawSphere(point, 0.2f * resolution);
                }
            }
        }
    }
    #endregion


    // step = 小方塊邊長。n == 1 時 step == resolution，與原本相同。
    // 頂點仍取邊的中點（不做線性內插），所以階梯風格保留。
    private void MarchCube(Vector3 position, float[] cubeCorners, float step)
    {
        int configIndex = GetConfigIndex(cubeCorners);
        if (configIndex == 0 || configIndex == 255)
            return;

        int edgeIndex = 0;
        for (int t = 0; t < 5; t++)
        {
            for (int v = 0; v < 3; v++)
            {
                int triTableValue = MarchingTable.Triangles[configIndex, edgeIndex];
                if (triTableValue == -1)
                    return;

                Vector3 edgeStart = position * step + MarchingTable.Edges[triTableValue, 0] * step;
                Vector3 edgeEnd = position * step + MarchingTable.Edges[triTableValue, 1] * step;
                Vector3 vertex = (edgeStart + edgeEnd) / 2;

                vertex = vertex - gridBounds + gridCenter;

                vertices.Add(vertex);
                triangles.Add(vertices.Count - 1);
                edgeIndex++;
            }
        }
    }
}