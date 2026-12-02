#ifndef TERRAIN_BLOCK_BLEND_INCLUDED
#define TERRAIN_BLOCK_BLEND_INCLUDED

// Shader Graph Custom Function（Type = File，Name = TerrainBlockBlend）
//
// Inputs
//   Weights : Vector3  取樣 _TerrainMap 的 RGB（R=山, G=森林, B=水；平原 = 1 - R - G - B）
//   Cell    : Vector2  色塊編號（整數，同一個色塊內相同）
//   Jitter  : Float    隨機抖動幅度。必須小於 1 / Levels，否則地形內部會冒出雜點
//   Levels  : Float    量化階數。1 = 純硬邊色塊；2~3 = 交界多出過渡色塊
// Output
//   Out     : Vector4  (平原, 山, 森林, 水) 四個權重，加總為 1

void TerrainBlockBlend_float(float3 Weights, float2 Cell, float Jitter, float Levels, out float4 Out)
{
    float wP = saturate(1.0 - (Weights.x + Weights.y + Weights.z));
    float4 w = float4(wP, saturate(Weights.x), saturate(Weights.y), saturate(Weights.z));

    // 每個色塊、每種地形各一個 0~1 的穩定隨機數
    float4 h = frac(sin(float4(
        dot(Cell, float2(127.1, 311.7)),
        dot(Cell, float2(269.5, 183.3)),
        dot(Cell, float2(419.2, 371.9)),
        dot(Cell, float2( 57.3, 631.1)))) * 43758.5453);

    // 加抖動：讓交界變成不規則的色塊，而不是整齊的漸層
    float4 j = saturate(w + (h - 0.5) * Jitter);

    // 量化成 Levels 階，再正規化讓四個權重加總為 1
    float L = max(Levels, 1.0);
    float4 q = floor(j * L + 0.5) / L;
    float s = q.x + q.y + q.z + q.w;

    // 保險：若全部被量化成 0，改選抖動後最強的那一類
    float4 best = step(max(max(j.x, j.y), max(j.z, j.w)), j);
    best /= dot(best, float4(1.0, 1.0, 1.0, 1.0));

    Out = lerp(best, q / max(s, 1e-4), step(1e-3, s));
}

void TerrainBlockBlend_half(half3 Weights, half2 Cell, half Jitter, half Levels, out half4 Out)
{
    float4 o;
    TerrainBlockBlend_float(Weights, Cell, Jitter, Levels, o);
    Out = o;
}

#endif
