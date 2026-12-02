using TMPro;
using UnityEngine;

/// <summary>
/// 掛在 TMP_Text 同一個物件上，數字會滾動到新值，並帶有縮放脈衝與增減閃色。
/// Coin / Supply 共用。沒有動畫要跑時會自動關閉 Update。
/// </summary>
[RequireComponent(typeof(TMP_Text))]
public class CountUpText : MonoBehaviour
{
    [SerializeField] private float _smoothTime = 0.2f;
    [Tooltip("顯示格式，{0} 是數值。例如 \"{0} / 500\"")]
    [SerializeField] private string _format = "{0}";

    [Header("Feedback")]
    [SerializeField] private float _punchScale = 0.15f;
    [SerializeField] private float _punchDuration = 0.2f;
    [SerializeField] private Color _gainColor = new Color(0.6f, 1f, 0.6f);
    [SerializeField] private Color _lossColor = new Color(1f, 0.45f, 0.45f);
    [SerializeField] private float _flashDuration = 0.3f;

    private TMP_Text _text;
    private float _current, _target, _vel;
    private int _shownInt = int.MinValue;
    private float _punchTimer, _flashTimer;
    private Color _baseColor, _flashColor;
    private Vector3 _baseScale = Vector3.one;
    private bool _initialized, _hasValue;

    private void Awake() => EnsureInit();

    private void EnsureInit()
    {
        if (_initialized) return;
        _initialized = true;

        _text = GetComponent<TMP_Text>();
        _baseColor = _text.color;
        _baseScale = _text.rectTransform.localScale;
        enabled = false;
    }

    public void SetValue(float value, bool instant = false)
    {
        EnsureInit();

        if (instant || !_hasValue)
        {
            _hasValue = true;
            _current = _target = value;
            _vel = 0f;
            _punchTimer = _flashTimer = 0f;
            _text.color = _baseColor;
            _text.rectTransform.localScale = _baseScale;
            Refresh();
            enabled = false;
            return;
        }

        if (Mathf.Approximately(value, _target)) return;

        _flashColor = value > _target ? _gainColor : _lossColor;
        _target = value;
        _flashTimer = _flashDuration;
        _punchTimer = _punchDuration;
        enabled = true;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        _current = Mathf.SmoothDamp(_current, _target, ref _vel, Mathf.Max(0.0001f, _smoothTime), Mathf.Infinity, dt);
        if (Mathf.Abs(_current - _target) < 0.5f)
        {
            _current = _target;
            _vel = 0f;
        }
        Refresh();

        if (_punchTimer > 0f)
        {
            _punchTimer -= dt;
            float k = Mathf.Clamp01(_punchTimer / _punchDuration);
            _text.rectTransform.localScale = _baseScale * (1f + _punchScale * k * k);
        }

        if (_flashTimer > 0f)
        {
            _flashTimer -= dt;
            float k = Mathf.Clamp01(_flashTimer / _flashDuration);
            _text.color = Color.Lerp(_baseColor, _flashColor, k);
        }

        if (_current == _target && _punchTimer <= 0f && _flashTimer <= 0f)
            enabled = false;
    }

    // 只有整數值改變時才重設字串，避免每幀產生 GC
    private void Refresh()
    {
        int shown = Mathf.FloorToInt(_current);
        if (shown == _shownInt) return;
        _shownInt = shown;
        _text.text = string.Format(_format, shown);
    }
}
