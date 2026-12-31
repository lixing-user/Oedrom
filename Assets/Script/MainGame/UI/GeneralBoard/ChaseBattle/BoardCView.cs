using DG.Tweening;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BoardCView : MonoBehaviour
{
    #region Fields & Properties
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

    [Header("Token 入場（插入）動畫設定")]
    [SerializeField] private float _insertDistance = 45f;           // 從外側多遠開始插進來
    [SerializeField] private float _insertDuration = 0.25f;         // 單根插入時間
    [SerializeField] private float _insertStartDelay = 0.2f;        // 按下開始後延遲幾秒開始插（配合 StartPanel 滑開）
    [SerializeField] private float _insertStagger = 0.06f;          // 每根之間的錯開間隔
    [SerializeField] private Ease _insertEase = Ease.OutBack;       // OutBack 會有「卡進去」的阻尼感
    [Header("Token 消滅動畫設定")]
    [SerializeField] private float _pullOutDistance = 35f;          // 往外拔出的距離
    [SerializeField] private float _pullOutDuration = 0.2f;         // 拔出動作時間
    [SerializeField] private float _fadeDelay = 0.15f;              // 拔出開始後幾秒開始淡出（等於 _pullOutDuration 即完全拔出後才淡出）
    [SerializeField] private float _fadeOutDuration = 0.35f;        // 淡出時間
    [SerializeField] private Ease _pullOutEase = Ease.OutCubic;

    private RectTransform _setupRect;
    private Vector2 _setupOriginPos;
    private Tween _setupSlideTween;
    private bool _isSetupHiding;

    public event System.Action OnStartGameClicked;
    public event System.Action OnBackMainGameRequest;
    public event System.Action OnBackClicked;
    private readonly List<TokenSlot> _moveTokens = new List<TokenSlot>();
    #endregion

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
        KillAllTokenTweens();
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
    private class TokenSlot
    {
        public GameObject GameObject;
        public RectTransform Rect;
        public CanvasGroup CanvasGroup;
        public Vector2 OriginPos;
        public Vector2 OutwardDir;
        public bool IsAvailable;
        public Sequence ActiveSeq;
    }

    // 初始化並生成最大數量的步數 Token
    public void InitializeTokens(int maxMoves, bool playInsertAnim = false)
    {
        ClearTokens();
        GenerateTokens(maxMoves);

        if (playInsertAnim)
        {
            PlayInsertAnimations();
        }

        Debug.Log($"[BoardCView] 已初始化 {maxMoves} 個 Token");
    }


    // 更新 UI 顯示，根據剩餘步數熄滅或隱藏 Token
    /// <param name="currentMoves">玩家已使用的步數</param>
    /// <param name="maxMoves">最大可用步數</param>
    public void UpdateMovesDisplay(int currentMoves, int maxMoves, bool animate = true)
    {
        // 計算「剩餘步數」（避免出現負數）
        int movesLeft = Mathf.Max(0, maxMoves - currentMoves);

        for (int i = 0; i < _moveTokens.Count; i++)
        {
            // 邏輯：從列表最後一個開始扣除，或者根據 index 熄滅
            // 例如：剩餘 2 步，則 index 0, 1 為 True(亮起)，index 2 為 False(熄滅)
            TokenSlot slot = _moveTokens[i];
            bool shouldBeAvailable = i < movesLeft;

            // 狀態沒變就不動，避免打斷正在播放的拔出動畫或重複播
            if (slot.IsAvailable == shouldBeAvailable) continue;

            slot.IsAvailable = shouldBeAvailable;

            if (shouldBeAvailable)
            {
                // 恢復可用（例如步數重置）
                slot.ActiveSeq?.Kill();
                slot.Rect.anchoredPosition = slot.OriginPos;
                slot.CanvasGroup.alpha = 1f;
                slot.GameObject.SetActive(true);
            }
            else if (animate)
            {
                PlayConsumeAnimation(slot);
            }
            else
            {
                slot.ActiveSeq?.Kill();
                slot.GameObject.SetActive(false);
            }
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

            CanvasGroup canvasGroup = token.GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = token.AddComponent<CanvasGroup>();
            }
            canvasGroup.alpha = 1f;

            // 計算當前 Token 的角度
            float currentAngle = _startAngle + (i * _angleSpacing);
            // 將角度轉換為弧度給 Mathf.Sin/Cos 使用
            float radian = currentAngle * Mathf.Deg2Rad;

            Vector2 outwardDir = new Vector2(Mathf.Cos(radian), Mathf.Sin(radian));
            Vector2 originPos = outwardDir * _radius;

            rectTransform.anchoredPosition = originPos;
            rectTransform.localScale = Vector3.one;
            rectTransform.localRotation = Quaternion.Euler(0, 0, currentAngle - 90f);

            _moveTokens.Add(new TokenSlot
            {
                GameObject = token,
                Rect = rectTransform,
                CanvasGroup = canvasGroup,
                OriginPos = originPos,
                OutwardDir = outwardDir,
                IsAvailable = true
            });
        }
    }

    public void ClearTokens()
    {
        foreach (var slot in _moveTokens)
        {
            slot.ActiveSeq?.Kill();
            if (slot.GameObject != null) Destroy(slot.GameObject);
        }
        _moveTokens.Clear();

        if (_movesText != null)
        {
            _movesText.text = string.Empty;
        }
    }

    private void PlayInsertAnimations()
    {
        for (int i = 0; i < _moveTokens.Count; i++)
        {
            TokenSlot slot = _moveTokens[i];
            slot.ActiveSeq?.Kill();

            Vector2 startPos = slot.OriginPos + slot.OutwardDir * _insertDistance;
            slot.Rect.anchoredPosition = startPos;
            slot.CanvasGroup.alpha = 0f;
            slot.GameObject.SetActive(true);

            float delay = _insertStartDelay + (i * _insertStagger);

            Sequence seq = DOTween.Sequence().SetLink(slot.GameObject);
            seq.SetDelay(delay);
            seq.Join(slot.Rect.DOAnchorPos(slot.OriginPos, _insertDuration).SetEase(_insertEase));
            seq.Join(slot.CanvasGroup.DOFade(1f, _insertDuration * 0.6f).SetEase(Ease.OutQuad));

            slot.ActiveSeq = seq;
        }
    }

    private void PlayConsumeAnimation(TokenSlot slot)
    {
        slot.ActiveSeq?.Kill();
        slot.GameObject.SetActive(true);
        slot.Rect.anchoredPosition = slot.OriginPos;
        slot.CanvasGroup.alpha = 1f;

        Vector2 pullOutPos = slot.OriginPos + slot.OutwardDir * _pullOutDistance;
        float fadeStartTime = Mathf.Max(0f, _fadeDelay);

        Sequence seq = DOTween.Sequence().SetLink(slot.GameObject);
        seq.Append(slot.Rect.DOAnchorPos(pullOutPos, _pullOutDuration).SetEase(_pullOutEase));
        seq.Insert(fadeStartTime, slot.CanvasGroup.DOFade(0f, _fadeOutDuration).SetEase(Ease.InQuad));
        seq.OnComplete(() => slot.GameObject.SetActive(false));

        slot.ActiveSeq = seq;
    }

    private void KillAllTokenTweens()
    {
        foreach (var slot in _moveTokens)
        {
            slot.ActiveSeq?.Kill();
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
