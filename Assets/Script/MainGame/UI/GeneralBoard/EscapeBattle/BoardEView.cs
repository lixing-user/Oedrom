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

    [Header("Lighting")]
    [SerializeField] private Light _battlefieldSpotLight;
    [SerializeField] private Light _sideAssistLight01;
    [SerializeField] private Light _sideAssistLight02;
    [SerializeField] private float _setupDimIntensity = 0.0f; // 佈陣時的暗度
    [SerializeField] private float _normalIntensity = 100.0f;   // 遊戲開始時的正常亮度
    [SerializeField] private float _lightFadeDuration = 0.4f; // 燈光漸變時間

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

        // 2. 複製一份 Shader 材質，避免改到全域材質，並確保預設隱藏
        EnsureHaloMaterial();
    }
    private void OnDestroy()
    {
        startGameButton.OnClicked -= HandleStartGameClicked;
        EndGameButton.OnClicked -= HandleEndGameClicked;
        _setupSlideTween?.Kill();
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
        SetSetupLighting();
    }
    public void HideSetupPanel()
    {
        _isSetupHiding = true;
        PlayClickRadiateEffect();
        SetBattlefieldLighting();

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
        _haloImage.gameObject.SetActive(false); // 補回預設隱藏,行為與 Phase 一致
    }


    private void PlayEntranceShrinkEffect()
    {
        EnsureHaloMaterial();
        if (_haloMat == null) return;

        _haloImage.gameObject.SetActive(true);
        _haloMat.DOKill();

        // 假設 Shader 中的半徑變數為 _Radius，從 1.0 縮小到 0.4
        _haloMat.SetFloat("_Radius", 0.8f);
        _haloMat.DOFloat(0.2f, "_Radius", 1.5f)
                .SetEase(Ease.OutQuad)
                .SetLoops(-1, LoopType.Restart);
    }

    private void PlayClickRadiateEffect()
    {
        EnsureHaloMaterial();
        if (_haloMat == null) return;

        _haloMat.DOKill(); // 強制打斷收縮動畫

        // 從 0.4 瞬間向外輻射到 1.5，擴散完畢後自動隱藏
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
        // 計算剩餘時間的比例 (會得到 0.0 ~ 1.0 的浮點數)
        float fillRatio = Mathf.Clamp01(clampedTime / duration);
        bool isWarning = fillRatio <= 0.2f;

        // 1. 更新進度條
        if (_TimerBarPrefabImage != null)
        {
            _TimerBarPrefabImage.fillAmount = fillRatio;
            _TimerBarPrefabImage.color = isWarning ? Color.red : Color.white;
        }

        // 2. 更新文字顯示 (只在秒數變化時更新)
        if (_timerText != null)
        {
            int displaySeconds = Mathf.CeilToInt(clampedTime);
            if (displaySeconds != _lastDisplayedSeconds)
            {
                _lastDisplayedSeconds = displaySeconds;
                _timerText.text = displaySeconds.ToString();
                // 若想加上單位可改為：_timerText.text = $"{displaySeconds}s";
            }

            _timerText.color = isWarning ? Color.red : Color.white;
        }
    }

    public void PlayTimeUpEffect()
    {
        Debug.Log("[BoardEView] 時間到！播放結束特效！");
        // 這裡可以加入例如畫面震動、計時條閃爍等 Animator 觸發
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

    #region Lighting Control
    private void SetSetupLighting()
    {
        if (_battlefieldSpotLight != null)
        {
            _battlefieldSpotLight.DOKill();
            _battlefieldSpotLight.DOIntensity(_setupDimIntensity, _lightFadeDuration).SetEase(Ease.OutCubic);
            _sideAssistLight01.DOIntensity(_setupDimIntensity, _lightFadeDuration).SetEase(Ease.OutCubic);
            _sideAssistLight02.DOIntensity(_setupDimIntensity, _lightFadeDuration).SetEase(Ease.OutCubic);
        }
    }

    private void SetBattlefieldLighting()
    {
        if (_battlefieldSpotLight != null)
        {
            _battlefieldSpotLight.DOKill();
            _battlefieldSpotLight.DOIntensity(_normalIntensity, _lightFadeDuration).SetEase(Ease.OutCubic);
            _sideAssistLight01.DOIntensity(_normalIntensity, _lightFadeDuration).SetEase(Ease.OutCubic);
            _sideAssistLight02.DOIntensity(_normalIntensity, _lightFadeDuration).SetEase(Ease.OutCubic);
        }
    }
    #endregion
}
