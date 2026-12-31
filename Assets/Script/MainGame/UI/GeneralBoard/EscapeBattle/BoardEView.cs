using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BoardEView : MonoBehaviour
{
    [Header("Setup")]
    [SerializeField] private PanelView setupPanel;
    [SerializeField] public ButtonView startGameButton;

    [Header("UI 元件綁定")]
    [SerializeField] private GameObject _TimerBarPrefab;
    [SerializeField] private Image _TimerBarPrefabImage;
    [SerializeField] private TMP_Text _timerText;
    private int _lastDisplayedSeconds = -1;

    [Header("Resolution")]
    [SerializeField] private PanelView EndGamePanel;
    [SerializeField] private ButtonView EndGameButton;

    [Header("Halo Shader Effect")]
    [SerializeField] private Image _haloImage;
    private Material _haloMat;

    [Header("Setup Panel Slide")]
    [SerializeField] private float _slideDistance = 1200f;
    [SerializeField] private float _slideDuration = 0.35f;
    [SerializeField] private Ease _slideEase = Ease.InBack;
    private RectTransform _setupRect;
    private Vector2 _setupOriginPos;
    private Tween _setupSlideTween;
    private bool _isSetupHiding;

    public event System.Action OnStartGameClicked;
    public event System.Action OnEndGameRequest;

    #region Unity Lifecycle
    private void Awake()
    {
        _setupRect = setupPanel.GetComponent<RectTransform>();
        _setupOriginPos = _setupRect.anchoredPosition;
    }

    private void Start()
    {
        startGameButton.OnClicked += HandleStartGameClicked;
        EndGameButton.OnClicked += HandleEndGameClicked;

        EnsureHaloMaterial();
    }

    private void OnDestroy()
    {
        startGameButton.OnClicked -= HandleStartGameClicked;
        EndGameButton.OnClicked -= HandleEndGameClicked;

        _setupSlideTween?.Kill();
        if (_haloMat != null)
        {
            _haloMat.DOKill();
            Destroy(_haloMat);
        }
    }

    private void HandleStartGameClicked()
    {
        if (_isSetupHiding) return;
        OnStartGameClicked?.Invoke();
    }

    private void HandleEndGameClicked()
    {
        OnEndGameRequest?.Invoke();
    }
    #endregion

    #region Setup Panel
    public void ShowSetupPanel()
    {
        _setupSlideTween?.Kill();
        _isSetupHiding = false;
        _setupRect.anchoredPosition = _setupOriginPos;

        setupPanel.Show();
        PlayEntranceShrinkEffect();
    }

    public void HideSetupPanel()
    {
        _isSetupHiding = true;
        PlayClickRadiateEffect();

        _setupSlideTween?.Kill();
        _setupSlideTween = _setupRect
            .DOAnchorPosX(_setupOriginPos.x - _slideDistance, _slideDuration)
            .SetEase(_slideEase)
            .OnComplete(() => setupPanel.Hide());
    }

    // --- 光環 Shader 特效實作 ---
    private void EnsureHaloMaterial()
    {
        if (_haloMat != null || _haloImage == null) return;

        _haloMat = new Material(_haloImage.material);
        _haloImage.material = _haloMat;
        _haloImage.gameObject.SetActive(false);
    }

    private void PlayEntranceShrinkEffect()
    {
        EnsureHaloMaterial();
        if (_haloMat == null) return;

        _haloImage.gameObject.SetActive(true);
        _haloMat.DOKill();

        _haloMat.SetFloat("_Radius", 0.8f);
        _haloMat.DOFloat(0.2f, "_Radius", 1.5f)
                .SetEase(Ease.OutQuad)
                .SetLoops(-1, LoopType.Restart);
    }

    private void PlayClickRadiateEffect()
    {
        EnsureHaloMaterial();
        if (_haloMat == null) return;

        _haloMat.DOKill();

        _haloMat.DOFloat(1.5f, "_Radius", 0.1f)
                .SetEase(Ease.OutCubic)
                .OnComplete(() => _haloImage.gameObject.SetActive(false));
    }
    #endregion

    #region Timer Countdown
    public void InitializeTimerBar()
    {
        _lastDisplayedSeconds = -1;

        if (_TimerBarPrefabImage != null)
        {
            _TimerBarPrefabImage.fillAmount = 1f;
        }
        else
        {
            Debug.LogError("[BoardEView] 在生成的計時條上找不到 Image 元件！請檢查 Prefab。");
        }

        if (_timerText != null)
        {
            _timerText.color = Color.white;
        }
    }

    public void UpdateTimerDisplay(float remainingTime, float duration)
    {
        if (_TimerBarPrefabImage == null || duration <= 0f) return;

        float clampedTime = Mathf.Max(0f, remainingTime);
        float fillRatio = Mathf.Clamp01(clampedTime / duration);
        bool isWarning = fillRatio <= 0.2f;

        if (_TimerBarPrefabImage != null)
        {
            _TimerBarPrefabImage.fillAmount = fillRatio;
            _TimerBarPrefabImage.color = isWarning ? Color.red : Color.white;
        }

        if (_timerText != null)
        {
            int displaySeconds = Mathf.CeilToInt(clampedTime);
            if (displaySeconds != _lastDisplayedSeconds)
            {
                _lastDisplayedSeconds = displaySeconds;
                _timerText.text = displaySeconds.ToString();
            }

            _timerText.color = isWarning ? Color.red : Color.white;
        }
    }

    public void PlayTimeUpEffect()
    {
        Debug.Log("[BoardEView] 時間到！播放結束特效！");
    }
    #endregion

    #region Resolution
    public void ShowEndGamePanel()
    {
        EndGamePanel.Show();
    }

    public void HideEndGamePanel()
    {
        EndGamePanel.Hide();
    }
    #endregion
}