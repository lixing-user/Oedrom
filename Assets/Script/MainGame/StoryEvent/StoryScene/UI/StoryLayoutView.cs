using DG.Tweening;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class StoryLayoutView : MonoBehaviour, IStoryView, IStoryStageView
{
    #region Fields and Properties
    [Header("Layout")]
    [SerializeField] private Image spriteLeft; // Sprite for the left character
    [SerializeField] private Image spriteRight; // Sprite for the right character
    [SerializeField] private Image spriteMiddle;
    [SerializeField] private Image background;

    [SerializeField] private TMP_Text nameText; 
    [SerializeField] private TMP_Text dialogueText;
    [SerializeField] private GameObject dialogueBox;
    [SerializeField] private GameObject nameBox;

    [Header("Typewriter")]
    [SerializeField] private float punctuationPause = 0.04f;   // 逗號、句號之後多停一下（秒），0 = 不停

    [Header("Character Size")]
    [SerializeField] private float normalScale = 1.0f;
    [SerializeField] private float largeScale = 1.25f;
    [SerializeField] private bool flipLeftSprite = true;

    [Header("Character Layout（選填：三個眼睛落點都沒指定時，維持舊的擺法）")]
    [Tooltip("左側角色的眼睛要落在哪裡。放一個空的 RectTransform 在舞台上，拖到想要的位置。")]
    [SerializeField] private RectTransform eyePointLeft;
    [SerializeField] private RectTransform eyePointCenter;
    [SerializeField] private RectTransform eyePointRight;
    [Tooltip("整個舞台範圍（它的底邊 = 畫面底邊）。用來檢查立繪腳底有沒有露空，可直接指定 Canvas 的 RectTransform。")]
    [SerializeField] private RectTransform stageRoot;
    [Tooltip("腳底沒碰到舞台底邊時，自動把立繪放大到剛好蓋住。")]
    [SerializeField] private bool coverStageBottom = true;
    [Tooltip("自動放大的上限倍率。超過代表資料有誤（baseScale 或眼睛位置標錯），只會警告。")]
    [SerializeField] private float maxCoverBoost = 1.15f;


    [Header("Button")]
    [SerializeField] public ToggleViewS autoPlayToggle; 
    [SerializeField] public ButtonViewS skipRequestButton; 
    [SerializeField] public ButtonViewS skipConfirmButton; 
    [SerializeField] public ButtonViewS visibleButton; 
    [SerializeField] public ButtonViewS logButton; 
    [SerializeField] public ButtonViewS hideLogButton;
    [SerializeField] public ButtonViewS quitRequestButton;
    [SerializeField] public ButtonViewS quitConfirmButton;


    [Header("LogPanel")]
    [SerializeField] public PanelViewS logPanel; // Panel to display History dialogue log
    [SerializeField] public TMP_Text logPanelText;
    [SerializeField] private ScrollRect logScrollRect;
    [SerializeField] private float logNameGap = 20f;

    [Header("SettingPanel")]
    [SerializeField] public PanelViewS quitPanel;

    [Header("SkipWarning")]
    [SerializeField] public PanelViewS skipWarningPanel;

    [Header("CG Display Components")]
    [SerializeField] private GameObject cgPanel;        // CG 面板
    [SerializeField] private Image cgImage;             // 顯示 CG 的 Image 組件
    [SerializeField] private CanvasGroup cgCanvasGroup; // 控制透明度

    [Header("Effects")]
    [SerializeField] private GameObject focusOverlay;
    [SerializeField] private Color inactiveColor = new Color(0.7f, 0.7f, 0.7f, 1f); // 一般對話：沒說話的人稍微變暗
    [SerializeField] private Color darkenedColor = new Color(0.3f, 0.3f, 0.3f, 1f); // Think / Mask：深度變暗

    // View Events
    public event Action<bool> OnAutoPlayToggled;
    public event Action OnVisibilityToggled;
    public event Action OnLogShowRequested;
    public event Action OnLogHideRequested;
    public event Action OnSkipRequested;
    public event Action OnSkipConfirmed;
    public event Action OnSkipCanceled;
    public event Action OnQuitRequested;
    public event Action OnQuitConfirmed;
    public event Action OnBackClicked;

    private bool _uiVisible = true;   // 玩家有沒有按「隱藏 UI」
    private bool _hasName;            // 這一句有沒有名字

    private Coroutine _cgFadeRoutine;
    private TypewriterEffect _typewriter;
    private readonly HashSet<string> _layoutWarned = new();
    private readonly HashSet<string> _logNames = new();
    private readonly StringBuilder _logBuilder = new();

    private static void Tint(Image img, Color tint) { tint.a = img.color.a; img.color = tint; }
    #endregion

    #region Initialization
    // 立繪的初始隱藏放在 Awake：LoadChapter 可能早於 Start，
    // 否則 Start 會把剛顯示的立繪又關掉
    void Awake()
    {
        _typewriter = new TypewriterEffect(dialogueText, this) { PunctuationPause = punctuationPause };

        spriteLeft.gameObject.SetActive(false);
        spriteRight.gameObject.SetActive(false);
        spriteMiddle.gameObject.SetActive(false);
        RefreshNameBox();
    }

    void Start()
    {
        autoPlayToggle.OnValueChanged += HandleAutoPlayToggled;
        visibleButton.OnClicked += HandleVisibilityToggled;
        logButton.OnClicked += HandleLogShowRequested;
        hideLogButton.OnClicked += HandleLogHideRequested;
        skipRequestButton.OnClicked += HandleSkipRequested;
        skipConfirmButton.OnClicked += HandleSkipConfirmed;
        quitRequestButton.OnClicked += HandleQuitRequested;
        quitConfirmButton.OnClicked += HandleQuitConfirmed;

        quitPanel.OnBackRequested += HandleBackClicked;
        skipWarningPanel.OnBackRequested += HandleSkipCanceled;

        HideLogPanel();
        HideSkipWarningPanel();
    }

    void OnDestroy()
    {
        autoPlayToggle.OnValueChanged -= HandleAutoPlayToggled;
        visibleButton.OnClicked -= HandleVisibilityToggled;
        logButton.OnClicked -= HandleLogShowRequested;
        hideLogButton.OnClicked -= HandleLogHideRequested;
        skipRequestButton.OnClicked -= HandleSkipRequested;
        skipConfirmButton.OnClicked -= HandleSkipConfirmed;
        quitRequestButton.OnClicked -= HandleQuitRequested;
        quitConfirmButton.OnClicked -= HandleQuitConfirmed;

        quitPanel.OnBackRequested -= HandleBackClicked;
        skipWarningPanel.OnBackRequested -= HandleSkipCanceled;
    }

    private void HandleAutoPlayToggled(bool isOn) => OnAutoPlayToggled?.Invoke(isOn);
    private void HandleVisibilityToggled() => OnVisibilityToggled?.Invoke();
    private void HandleLogShowRequested() => OnLogShowRequested?.Invoke();
    private void HandleLogHideRequested() => OnLogHideRequested?.Invoke();
    private void HandleSkipRequested() => OnSkipRequested?.Invoke();
    private void HandleSkipConfirmed() => OnSkipConfirmed?.Invoke();
    private void HandleSkipCanceled() => OnSkipCanceled?.Invoke();
    private void HandleQuitRequested() => OnQuitRequested?.Invoke();
    private void HandleQuitConfirmed() => OnQuitConfirmed?.Invoke();
    private void HandleBackClicked() => OnBackClicked?.Invoke();
    #endregion

    #region IStoryStageView 舞台表現

    #region Dialogue
    public void SetDialogue(string _name, string _dialogue, float charsPerSecond)
    {
        _hasName = !string.IsNullOrWhiteSpace(_name);
        nameText.text = _name;
        RefreshNameBox();
        _typewriter.Play(_dialogue, charsPerSecond);
    }

    public bool IsDialogueTyping => _typewriter != null && _typewriter.IsTyping;

    public void CompleteDialogue() => _typewriter?.Complete();

    private void RefreshNameBox()
    {
        bool show = _uiVisible && _hasName;
        if (nameBox != null) nameBox.SetActive(show);
        nameText.gameObject.SetActive(show);   // 名字文字不論是不是名字框的子物件，都一起處理
    }
    #endregion

    #region Character
    public void SetCharacter(StoryPortrait portrait, CharacterSpritePosition position, CharacterSpriteSize size, CharacterTransition transition = CharacterTransition.Fade)
    {
        Image target = GetSpriteSlot(position);
        if (target == null || portrait == null) return;
        target.DOKill();
        target.sprite = portrait?.sprite;

        RectTransform eyePoint = GetEyePoint(position);
        if (eyePoint == null)
        {
            // 沒指定眼睛落點：維持舊的擺法（位置與大小完全由場景裡的 Image 決定）
            target.rectTransform.localScale = GetLegacyScale(position, size);
        }
        else
        {
            ApplyEyeLayout(target, eyePoint, portrait, position, size);
        }

        bool isNewAppearance = !target.gameObject.activeSelf || target.color.a <= 0.01f;
        target.gameObject.SetActive(true);

        if (isNewAppearance)
        {
            // 若是剛出場，將 Alpha 歸零再淡入 (0.3秒)
            Color c = target.color;
            c.a = 0f;
            target.color = c;

            target.DOFade(1f, 0.3f).SetEase(Ease.OutQuad);

            Vector2 originPos = target.rectTransform.anchoredPosition;
            switch (transition)
            {
                case CharacterTransition.SlideLeft:
                    target.rectTransform.anchoredPosition = originPos + new Vector2(100f, 0);
                    target.rectTransform.DOAnchorPos(originPos, 0.3f).SetEase(Ease.OutCubic);
                    break;
                case CharacterTransition.SlideRight:
                    target.rectTransform.anchoredPosition = originPos + new Vector2(-100f, 0);
                    target.rectTransform.DOAnchorPos(originPos, 0.3f).SetEase(Ease.OutCubic);
                    break;
                case CharacterTransition.SlideDown:
                    target.rectTransform.anchoredPosition = originPos + new Vector2(0, 100f);
                    target.rectTransform.DOAnchorPos(originPos, 0.3f).SetEase(Ease.OutCubic);
                    break;
            }
        }
        else
        {
            // 若已在場上只是換圖或換位置，確保目標是不透明的
            target.DOFade(1f, 0.15f);
        }
    }

    /// <summary>
    /// 以「眼睛」為基準擺放立繪：
    /// 1. 用素材原始尺寸（不受場景裡 Image 預設大小影響）
    /// 2. pivot 設在眼睛上（UI Image 不看 Sprite 的 pivot，只看 RectTransform.pivot）
    /// 3. 縮放 = 臉部校正 × 景別，必要時再加大到腳底蓋住舞台底邊
    /// 4. 左側角色水平翻轉（繞著眼睛翻，臉不會跑掉）
    /// 5. 把眼睛放到「眼睛落點」
    /// </summary>
    private void ApplyEyeLayout(Image image, RectTransform eyePoint, StoryPortrait portrait,
                                CharacterSpritePosition position, CharacterSpriteSize size)
    {
        RectTransform rt = image.rectTransform;

        image.preserveAspect = false;
        //image.SetNativeSize();
        rt.pivot = portrait.eyeAnchor;

        float scale = portrait.baseScale * (size == CharacterSpriteSize.Large ? largeScale : normalScale);
        scale = FitToStageBottom(rt, eyePoint, portrait, scale);

        float x = (position == CharacterSpritePosition.Left && flipLeftSprite) ? -scale : scale;
        rt.localScale = new Vector3(x, scale, 1f);

        // 設定 RectTransform.position 就是設定 pivot（也就是眼睛）的世界座標
        rt.position = eyePoint.position;
    }

    /// <summary>
    /// 檢查「眼睛到立繪底邊」的距離，夠不夠到達舞台底邊。
    /// 不夠就代表腳底懸在半空，下面會露出背景。
    /// 啟用 coverStageBottom 時自動放大到剛好蓋住（有上限），並提示建議的 baseScale。
    /// </summary>
    private float FitToStageBottom(RectTransform rt, RectTransform eyePoint, StoryPortrait portrait, float scale)
    {
        if (stageRoot == null) return scale;

        // 眼睛落點到舞台底邊的距離（以舞台座標為單位）
        float eyeToStageBottom = stageRoot.InverseTransformPoint(eyePoint.position).y - stageRoot.rect.yMin;

        // 縮放後，立繪「眼睛到圖片底邊」的距離（換算成同一個單位）
        float unit = rt.parent != null ? Mathf.Abs(rt.parent.lossyScale.y / stageRoot.lossyScale.y) : 1f;
        float eyeToSpriteBottom = portrait.eyeAnchor.y * rt.rect.height * scale * unit;

        string key = portrait.sprite != null ? portrait.sprite.name : "(null)";

        if (eyeToSpriteBottom <= 0.01f)
        {
            WarnLayoutOnce(key, $"[View] 立繪 '{key}' 的 eyeAnchor.y 太接近 0，無法檢查腳底。眼睛應該在圖片的中上方。");
            return scale;
        }

        if (eyeToSpriteBottom >= eyeToStageBottom - 0.5f) return scale;   // 蓋得住

        float needed = scale * eyeToStageBottom / eyeToSpriteBottom;        // 剛好蓋住所需的縮放
        float applied = coverStageBottom ? Mathf.Min(needed, scale * maxCoverBoost) : scale;

        WarnLayoutOnce(key,
            $"[View] 立繪 '{key}' 的腳底沒碰到舞台底邊（差 {eyeToStageBottom - eyeToSpriteBottom:0} 單位）。" +
            $"建議 baseScale >= {portrait.baseScale * needed / scale:0.00}（目前 {portrait.baseScale:0.00}）。" +
            (coverStageBottom ? $"執行時已自動放大為 {applied / scale:P0}。" : "未啟用自動補足。"));

        return applied;
    }

    private void WarnLayoutOnce(string key, string message)
    {
        if (!Debug.isDebugBuild) return;
        if (_layoutWarned.Add(key)) Debug.LogWarning(message, this);
    }

    private Image GetSpriteSlot(CharacterSpritePosition position) => position switch
    {
        CharacterSpritePosition.Left => spriteLeft,
        CharacterSpritePosition.Right => spriteRight,
        CharacterSpritePosition.Center => spriteMiddle,
        _ => null
    };
    private RectTransform GetEyePoint(CharacterSpritePosition position) => position switch
    {
        CharacterSpritePosition.Left => eyePointLeft,
        CharacterSpritePosition.Right => eyePointRight,
        CharacterSpritePosition.Center => eyePointCenter,
        _ => null
    };
    private Vector3 GetLegacyScale(CharacterSpritePosition position, CharacterSpriteSize size)
    {
        float s = size == CharacterSpriteSize.Large ? largeScale : normalScale;
        float x = (position == CharacterSpritePosition.Left && flipLeftSprite) ? -s : s;
        return new Vector3(x, s, 1f);
    }

    public void ClearCharacter(CharacterSpritePosition position, CharacterTransition transition = CharacterTransition.Fade)
    {
        Image target = GetSpriteSlot(position);
        if (target != null && target.gameObject.activeSelf)
        {
            target.DOKill();
            // 執行 0.3 秒的淡出，並在動畫結束時將物件隱藏
            target.DOFade(0f, 0.3f).SetEase(Ease.OutQuad).OnComplete(() => target.gameObject.SetActive(false));

            // 處理退場位移動畫 (以當前位置為基準往外滑)
            Vector2 currentPos = target.rectTransform.anchoredPosition;
            switch (transition)
            {
                case CharacterTransition.SlideLeft:
                    target.rectTransform.DOAnchorPosX(currentPos.x - 100f, 0.3f).SetEase(Ease.OutCubic);
                    break;
                case CharacterTransition.SlideRight:
                    target.rectTransform.DOAnchorPosX(currentPos.x + 100f, 0.3f).SetEase(Ease.OutCubic);
                    break;
                case CharacterTransition.SlideDown:
                    target.rectTransform.DOAnchorPosY(currentPos.y - 100f, 0.3f).SetEase(Ease.OutCubic);
                    break;
            }
        }
    }
    #endregion

    #region Background and CG
    public void SetBackground(Sprite sprite)
    {
        background.sprite = sprite;
    }

    public void ChangeBackground(Sprite sprite, float fadeTime)
    {
        // TODO: fadeTime 目前未使用（與舊版相同，直接換圖）。之後要做淡入淡出再補。
        background.sprite = sprite;
        Debug.Log($"[View] 切換背景: {sprite.name}");
    }

    public void ShowCG(Sprite cgSprite, float fadeTime)
    {
        cgImage.sprite = cgSprite;
        cgPanel.SetActive(true);
        StartCgFade(0f, 1f, fadeTime);

        Debug.Log($"[View] 顯示 CG: {cgSprite.name}");
    }

    public void HideCG(float fadeTime)
    {
        StartCgFade(cgCanvasGroup.alpha, 0f, fadeTime, () => cgPanel.SetActive(false));

        Debug.Log("[View] 隱藏 CG");
    }

    private void StartCgFade(float from, float to, float duration, Action onComplete = null)
    {
        if (_cgFadeRoutine != null) StopCoroutine(_cgFadeRoutine);
        _cgFadeRoutine = StartCoroutine(FadeCG(from, to, duration, onComplete));
    }

    private IEnumerator FadeCG(float from, float to, float duration, Action onComplete = null)
    {
        float elapsed = 0;
        while (elapsed < duration)
        {
            cgCanvasGroup.alpha = Mathf.Lerp(from, to, elapsed / duration);
            elapsed += Time.deltaTime;
            yield return null;
        }
        cgCanvasGroup.alpha = to;
        onComplete?.Invoke();
    }
    #endregion

    public void SetDialogueEffect(DialogueEffect effect, CharacterSpritePosition activePosition)
    {
        // 1. 動態調整圖層優先級：將正在說話的角色移到最上層 (Hierarchy 的最底端)
        if (activePosition != CharacterSpritePosition.None)
        {
            switch (activePosition)
            {
                case CharacterSpritePosition.Left:
                    if (spriteLeft != null) spriteLeft.transform.SetAsLastSibling();
                    break;
                case CharacterSpritePosition.Right:
                    if (spriteRight != null) spriteRight.transform.SetAsLastSibling();
                    break;
                case CharacterSpritePosition.Center:
                    if (spriteMiddle != null) spriteMiddle.transform.SetAsLastSibling();
                    break;
            }
        }

        // 2. 處理顏色與遮罩
        Color normalColor = Color.white;

        switch (effect)
        {
            case DialogueEffect.None:
                // 關閉遮罩，所有立繪恢復正常亮度
                if (focusOverlay != null) focusOverlay.SetActive(false);
                // 依照誰在說話，亮的人是正常色，沒說話的人稍微變暗
                Tint(spriteLeft, (activePosition == CharacterSpritePosition.Left) ? normalColor : inactiveColor);
                Tint(spriteRight, (activePosition == CharacterSpritePosition.Right) ? normalColor : inactiveColor);
                Tint(spriteMiddle, (activePosition == CharacterSpritePosition.Center) ? normalColor : inactiveColor);
                break;

            case DialogueEffect.Think:
                // 開啟遮罩，只有當前說話者亮，其他人變暗
                if (focusOverlay != null) focusOverlay.SetActive(true);
                Tint(spriteLeft, (activePosition == CharacterSpritePosition.Left) ? normalColor : darkenedColor);
                Tint(spriteRight, (activePosition == CharacterSpritePosition.Right) ? normalColor : darkenedColor);
                Tint(spriteMiddle, (activePosition == CharacterSpritePosition.Center) ? normalColor : darkenedColor);
                break;

            case DialogueEffect.Mask:
                // 開啟遮罩，且「所有人」不論是誰都直接變暗
                if (focusOverlay != null) focusOverlay.SetActive(true);
                Tint(spriteLeft, darkenedColor);
                Tint(spriteRight, darkenedColor);
                Tint(spriteMiddle, darkenedColor);
                break;
        }
    }

    public void ShakeScreen(float duration, float strength)
    {
        if (stageRoot != null)
        {
            stageRoot.DOKill(complete: true); // 避免連續觸發導致位移偏移
            // 搖晃 UI 節點，結束後強制歸零確保不會跑位
            stageRoot.DOShakeAnchorPos(duration, strength, vibrato: 10, randomness: 90, snapping: false, fadeOut: true)
                     .OnComplete(() => stageRoot.anchoredPosition = Vector2.zero);
        }
    }
    #endregion

    #region IStoryView 互動界面
    public void ShowLogPanel(List<DialogueHistoryLine> history)
    {
        logPanel.Show();

        // 1. 名字欄寬度 = 最寬的名字 + 間距（每個名字只量一次）
        _logNames.Clear();
        float nameWidth = 0f;
        foreach (var line in history)
        {
            if (string.IsNullOrEmpty(line.character) || !_logNames.Add(line.character)) continue;
            nameWidth = Mathf.Max(nameWidth, logPanelText.GetPreferredValues(line.character).x);
        }
        int indent = Mathf.CeilToInt(nameWidth + logNameGap);

        // 2. 整段縮進 → 名字拉回最左 → 台詞從縮進處開始
        _logBuilder.Clear();
        _logBuilder.Append($"<indent={indent}>");
        foreach (var line in history)
        {
            if (!string.IsNullOrEmpty(line.character))
                _logBuilder.Append($"<pos=0>{line.character}<pos={indent}>");
            _logBuilder.Append(line.content).Append('\n');
        }
        logPanelText.text = _logBuilder.ToString();

        Canvas.ForceUpdateCanvases();
        if (logScrollRect != null) logScrollRect.verticalNormalizedPosition = 0f;
    }
    public void HideLogPanel()
    {
        logPanel.Hide();
    }


    public void ShowSkipWarningPanel()
    {
        skipWarningPanel.Show();
    }
    public void HideSkipWarningPanel()
    {
        skipWarningPanel.Hide();
    }


    public void ShowQuitPanel()
    {
        quitPanel.Show();
    }
    public void HideQuitPanel()
    {
        quitPanel.Hide();
    }


    public void ToggleUIVisibility(bool visible)
    {
        _uiVisible = visible;
        RefreshNameBox();
        dialogueText.gameObject.SetActive(visible);
        autoPlayToggle.gameObject.SetActive(visible);
        skipRequestButton.gameObject.SetActive(visible);
        logButton.gameObject.SetActive(visible);
        hideLogButton.gameObject.SetActive(visible);
        visibleButton.gameObject.SetActive(visible);
        quitRequestButton.gameObject.SetActive(visible);
    }


    public void SetAutoPlayState(bool isOn)
    {
        autoPlayToggle.SetIsOnWithoutNotify(isOn);
    }
    #endregion
}


public interface IStoryView
{
    event Action<bool> OnAutoPlayToggled;
    event Action OnVisibilityToggled;
    event Action OnLogShowRequested;
    event Action OnLogHideRequested;
    event Action OnSkipRequested;
    event Action OnSkipConfirmed;
    event Action OnSkipCanceled;
    event Action OnQuitRequested;
    event Action OnQuitConfirmed;
    event Action OnBackClicked;

    void ShowLogPanel(System.Collections.Generic.List<DialogueHistoryLine> history);
    void HideLogPanel();
    void ShowSkipWarningPanel();
    void HideSkipWarningPanel();
    void ShowQuitPanel();
    void HideQuitPanel();
    void ToggleUIVisibility(bool visible);
    void SetAutoPlayState(bool isOn);
}