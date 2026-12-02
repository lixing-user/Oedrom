using UnityEngine;
using Zenject;

public class TerrainMaterialService : ITerrainMaterialService, IInitializable
{
    private const int Supersample = 16; // 每格用幾個像素表示
    private const int BlurRadius = 1;   // 過渡寬度，愈大愈柔（建議 2~6）
    private const int BlurPasses = 2;   // 模糊次數，2 次接近高斯

    private readonly BoardDimensions _dimensions;
    private readonly GameBoard<TerrainTile> _gameBoard;
    private readonly IBoardTileGenerator _tileGenerator;

    private Texture2D _terrainMapTexture;
    private Color[] _buffer;
    private Color[] _temp;

    public TerrainMaterialService(BoardDimensions dimensions, GameBoard<TerrainTile> gameBoard, IBoardTileGenerator tileGenerator)
    {
        _dimensions = dimensions;
        _gameBoard = gameBoard;
        _tileGenerator = tileGenerator;
    }

    public void Initialize()
    {
        int texW = _dimensions.BoardSizeX * Supersample;
        int texH = _dimensions.BoardSizeY * Supersample;

        // 最後一個參數 linear: true 很重要。
        // 這張貼圖存的是「權重」不是顏色，不能被當成 sRGB，否則混合出來的數值會偏掉。
        _terrainMapTexture = new Texture2D(texW, texH, TextureFormat.RGBA32, false, true)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        _buffer = new Color[texW * texH];
        _temp = new Color[texW * texH];
    }

    public void UpdateTerrainMap()
    {
        int cellsX = _dimensions.BoardSizeX;
        int cellsY = _dimensions.BoardSizeY;
        int texW = cellsX * Supersample;
        int texH = cellsY * Supersample;

        // 1. 每格填滿 Supersample×Supersample 個像素的純色權重
        // R=Mountain, G=Forest, B=Water, 全黑=Plain（編碼與原本相同）
        for (int cy = 0; cy < cellsY; cy++)
        {
            for (int cx = 0; cx < cellsX; cx++)
            {
                var pos = PiecePosition.Create(cx, cy, _dimensions);
                var tile = _gameBoard.GetTileAt(pos);
                TerrainType terrain = tile?.Terrain ?? TerrainType.Plain;

                Color c = new Color(0, 0, 0, 1);
                if (terrain == TerrainType.Mountain) c = new Color(1, 0, 0, 1);
                else if (terrain == TerrainType.Forest) c = new Color(0, 1, 0, 1);
                else if (terrain == TerrainType.Water) c = new Color(0, 0, 1, 1);

                for (int py = 0; py < Supersample; py++)
                    for (int px = 0; px < Supersample; px++)
                        _buffer[(cy * Supersample + py) * texW + (cx * Supersample + px)] = c;
            }
        }

        // 2. 模糊，讓格子交界產生過渡
        for (int i = 0; i < BlurPasses; i++)
        {
            Blur(_buffer, _temp, texW, texH, BlurRadius, true);
            Blur(_temp, _buffer, texW, texH, BlurRadius, false);
        }

        // 3. 上傳到 GPU
        _terrainMapTexture.SetPixels(_buffer);
        _terrainMapTexture.Apply();
        Shader.SetGlobalTexture("_TerrainMap", _terrainMapTexture);

        float s = _dimensions.GridSpacing;
        Vector3 c00 = _tileGenerator.GetTileCenter(0, 0);
        Shader.SetGlobalVector("_BoardOrigin", new Vector2(c00.x - s * 0.5f, c00.z - s * 0.5f));
        Shader.SetGlobalVector("_BoardSize", new Vector2(cellsX * s, cellsY * s));
    }

    // 單方向的 Box Blur，邊緣以 Clamp 處理
    private static void Blur(Color[] src, Color[] dst, int w, int h, int radius, bool horizontal)
    {
        int count = radius * 2 + 1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                Color sum = Color.clear;
                for (int k = -radius; k <= radius; k++)
                {
                    int sx = horizontal ? Mathf.Clamp(x + k, 0, w - 1) : x;
                    int sy = horizontal ? y : Mathf.Clamp(y + k, 0, h - 1);
                    sum += src[sy * w + sx];
                }
                dst[y * w + x] = sum / count;
            }
        }
    }
}

public interface ITerrainMaterialService
{
    void UpdateTerrainMap();
}