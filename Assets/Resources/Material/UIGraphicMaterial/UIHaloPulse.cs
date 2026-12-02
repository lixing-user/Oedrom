using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 驅動 UIHaloShader：光圈由外向內收縮，開頭淡入、結尾淡出。
/// 掛在使用 UIHaloShader 材質的 Image 上。
/// </summary>
[RequireComponent(typeof(Image))]
public class UIHaloPulse : MonoBehaviour
{
    static readonly int RadiusId = Shader.PropertyToID("_Radius");
    static readonly int FadeAlphaId = Shader.PropertyToID("_FadeAlpha");

    [Header("半徑（UV 空間，0.5 = 剛好碰到圖片邊緣）")]
    [SerializeField] float startRadius = 0.5f;
    [SerializeField] float endRadius = 0.1f;

    [Header("時間")]
    [Tooltip("單次收縮的時間（秒）")]
    [SerializeField] float duration = 1.2f;
    [Tooltip("兩次收縮之間的停頓（秒）")]
    [SerializeField] float interval = 0.4f;
    [SerializeField] bool useUnscaledTime = true;

    [Header("緩進緩出（佔單次收縮時間的比例）")]
    [SerializeField, Range(0f, 0.5f)] float fadeInRatio = 0.25f;
    [SerializeField, Range(0f, 0.5f)] float fadeOutRatio = 0.35f;
    [SerializeField] AnimationCurve radiusCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    Material mat;
    float timer;

    void Awake()
    {
        // 複製材質實例，避免多個 UI 共用同一個材質互相影響
        var image = GetComponent<Image>();
        mat = Instantiate(image.material);
        image.material = mat;

        if (!mat.HasProperty(RadiusId) || !mat.HasProperty(FadeAlphaId))
            Debug.LogError($"[{name}] 材質 {mat.shader.name} 沒有 _Radius/_FadeAlpha，腳本可能掛錯物件", this);
    }

    void OnEnable()
    {
        timer = 0f;
        Apply(0f);
    }

    void Update()
    {
        timer += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;

        float cycle = duration + interval;
        float t = (timer % cycle) / duration; // t >= 1 代表停頓期間

        if (t >= 1f)
        {
            mat.SetFloat(FadeAlphaId, 0f);
            return;
        }

        Apply(t);
    }

    void Apply(float t)
    {
        float radius = Mathf.Lerp(startRadius, endRadius, radiusCurve.Evaluate(t));

        // Mathf.SmoothStep 會自動把 t 限制在 0~1
        float fadeIn = fadeInRatio > 0f ? Mathf.SmoothStep(0f, 1f, t / fadeInRatio) : 1f;
        float fadeOut = fadeOutRatio > 0f ? Mathf.SmoothStep(0f, 1f, (1f - t) / fadeOutRatio) : 1f;

        mat.SetFloat(RadiusId, radius);
        mat.SetFloat(FadeAlphaId, fadeIn * fadeOut);
    }

    void OnDestroy()
    {
        if (mat != null) Destroy(mat);
    }
}
