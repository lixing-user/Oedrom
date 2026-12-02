using DG.Tweening;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BoardCView : MonoBehaviour
{
    [Header("Setup")]
    [SerializeField] private PanelView setupPanel;
    [SerializeField] public ButtonView startGameButton;

    [Header("UI 元件綁定")]
    [SerializeField] private Transform _tokenContainer; // 裝 Token 的 Layout Group 容器 (右下角)
    [SerializeField] private GameObject _moveTokenPrefab; // 單一步數的圓點圖示 Prefab
    [SerializeField] private TMP_Text _movesText; // 顯示剩餘步數的文字

    [Header("衛星環繞設定")]
    [SerializeField] private float _radius = 120f;       // 軌道半徑
    [SerializeField] private float _startAngle = 180f;   // 起始角度
    [SerializeField] private float _angleSpacing = -30f; // 每個 Token 的角度間距 (負數代表順時針排列)

    [Header("Resolution")]
    [SerializeField] private PanelView MGFSceneTransitionPanel;
    [SerializeField] private ButtonView backMGFButton;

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
    public event System.Action OnBackMainGameRequest;
    public event System.Action OnBackClicked;
    private List<GameObject> _moveTokens = new List<GameObject>();

    #region Unity Lifecycle
    private void Awake()
    {
        // 記錄 Setup 面板的原始位置，供滑出 / 復位使用
        _setupRect = setupPanel.GetComponent<RectTransform>();
        _setupOriginPos = _setupRect.anchoredPosition;
    }
    private void Start()
    {
        startGameButton.OnClicked += HandleStartGameClicked;
        backMGFButton.OnClicked += HandleBackMainGame;

        // 複製一份 Shader 材質，避免改到全域材質，並確保預設隱藏
        EnsureHaloMaterial();
    }
    private void OnDestroy()
    {
        startGameButton.OnClicked -= HandleStartGameClicked;
        backMGFButton.OnClicked -= HandleBackMainGame;

        _setupSlideTween?.Kill();
        if (_haloMat != null) _haloMat.DOKill();
    }

    private void HandleStartGameClicked()
    {
        if (_isSetupHiding) return;
        OnStartGameClicked?.Invoke();
    }

    private void HandleBackMainGame()
    {
        OnBackMainGameRequest?.Invoke();    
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
        Debug.Log("[BoardCView] HideSetupPanel called");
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
        _haloImage.gameObject.SetActive(false); // 預設隱藏
    }

    private void PlayEntranceShrinkEffect()
    {
        EnsureHaloMaterial();
        if (_haloMat == null) return;

        _haloImage.gameObject.SetActive(true);
        _haloMat.DOKill();

        // 假設 Shader 中的半徑變數為 _Radius，從 0.8 縮小到 0.2 並循環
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

        // 瞬間向外輻射到 1.5，擴散完畢後自動隱藏
        _haloMat.DOFloat(1.5f, "_Radius", 0.1f)
                .SetEase(Ease.OutCubic)
                .OnComplete(() => _haloImage.gameObject.SetActive(false));
    }
    #endregion

    #region Move Tokens
    // 初始化並生成最大數量的步數 Token
    public void InitializeTokens(int maxMoves)
    {
        // 1. 清理舊的 (如果有的話)
        foreach (var token in _moveTokens)
        {
            Destroy(token);
        }
        _moveTokens.Clear();

        GenerateTokens(maxMoves);

        Debug.Log($"[BoardCView] 已初始化 {maxMoves} 個 Token");
    }


    // 更新 UI 顯示，根據剩餘步數熄滅或隱藏 Token
    /// <param name="currentMoves">玩家已使用的步數</param>
    /// <param name="maxMoves">最大可用步數</param>
    public void UpdateMovesDisplay(int currentMoves, int maxMoves)
    {
        // 計算「剩餘步數」（避免出現負數）
        int movesLeft = Mathf.Max(0, maxMoves - currentMoves);

        for (int i = 0; i < _moveTokens.Count; i++)
        {
            // 邏輯：從列表最後一個開始扣除，或者根據 index 熄滅
            // 例如：剩餘 2 步，則 index 0, 1 為 True(亮起)，index 2 為 False(熄滅)
            bool isAvailable = i < movesLeft;

            // 這裡可以換成更酷的表現方式，例如播放「碎裂」動畫
            // 目前簡單地用 SetActive 處理
            _moveTokens[i].SetActive(isAvailable);
        }

        // 更新數字倒數顯示
        if (_movesText != null)
        {
            _movesText.text = movesLeft.ToString();
            // 若想顯示「剩餘 / 上限」可改為：_movesText.text = $"{movesLeft}/{maxMoves}";
            _movesText.color = movesLeft <= 1 ? Color.red : Color.white;
        }
        Debug.Log($"[BoardCView] 更新 UI：剩餘 {movesLeft} 步");
    }

    private void GenerateTokens(int maxMoves)
    {
        // 2. 根據最大步數生成 Token
        for (int i = 0; i < maxMoves; i++)
        {
            // 將 Token 生成在容器下
            GameObject token = Instantiate(_moveTokenPrefab, _tokenContainer);
            RectTransform rectTransform = token.GetComponent<RectTransform>();

            // 計算當前 Token 的角度
            float currentAngle = _startAngle + (i * _angleSpacing);
            // 將角度轉換為弧度給 Mathf.Sin/Cos 使用
            float radian = currentAngle * Mathf.Deg2Rad;

            // 圓形座標公式：x = r * cos(θ), y = r * sin(θ)
            float x = _radius * Mathf.Cos(radian);
            float y = _radius * Mathf.Sin(radian);

            // 設定相對位置 (以 Container 的中心點為基準)
            rectTransform.anchoredPosition = new Vector2(x, y);

            // 強制重置 Scale，避免生成時因為層級關係導致尺寸變形
            rectTransform.localScale = Vector3.one;

            // 設定旋轉，使 Token 面向圓心 (或其他需求的方向)
            rectTransform.localRotation = Quaternion.Euler(0, 0, currentAngle - 90f);

            _moveTokens.Add(token);
        }
    }
    #endregion

    #region Resolution
    public void ShowMGFScenePanel()
    {
        Debug.Log("[BoardCView] ShowMGFScenePanel called");
        MGFSceneTransitionPanel.Show();
    }
    public void HideMGFScenePanel()
    {
        MGFSceneTransitionPanel.Hide();
    }
    #endregion
}
