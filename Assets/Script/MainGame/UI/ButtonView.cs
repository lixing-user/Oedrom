using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Zenject;

public class ButtonView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler
{
    [InjectOptional] private readonly IAudioService _audio;
    [InjectOptional] private readonly UIAudioProfile _uiAudio;

    [Header("References")]
    [SerializeField] private Button button;

    [Header("Option Content (Optional)")]
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI descriptionText;
    [SerializeField] private Image iconImage;

    [Header("Audio (Optional)")]
    [Tooltip("勾選後不播放任何點擊音效（適合音效已由 Presenter 監聽 Signal 播放的按鈕）")]
    [SerializeField] private bool muteClickSfx;
    [Tooltip("留空則使用全域 UIAudioProfile 的預設點擊音效；有指定 clip 則覆蓋")]
    [SerializeField] private SfxCue clickSfxOverride;

    [Header("animation settings")]
    [SerializeField] private float pressscale = 0.9f;
    [SerializeField] private float animationduration = 0.1f;

    public event System.Action OnClicked;

    private void Awake()
    {
        button ??= GetComponent<Button>();
    }

    private void Start()
    {
        button ??= GetComponent<Button>();
        button.onClick.AddListener(HandleClick);

        //其他元素初始化（視覺、音效）
    }
    private void OnDestroy()
    {
        button.onClick.RemoveListener(HandleClick);
    }

    public void SetInteractable(bool interactable)
    {
        button ??= GetComponent<Button>();
        if (button != null)
            button.interactable = interactable;

        ColorBlock cb = button.colors;
        cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f); // 變暗 + 半透明
        button.colors = cb;
    }

    public void OnPointerDown(PointerEventData eventData){}
    public void OnPointerUp(PointerEventData eventData){}
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (button == null || !button.interactable) return;
        if (_audio == null || _uiAudio == null) return;

        _uiAudio.ButtonHover?.Play(_audio);
    }


    private void HandleClick()
    {
        PlayClickSfx();
        Debug.Log($"Button {gameObject.name} clicked.");
        OnClicked?.Invoke();
    }

    private void PlayClickSfx()
    {
        if (muteClickSfx || _audio == null) return;

        if (clickSfxOverride != null && clickSfxOverride.HasClip)
        {
            clickSfxOverride.Play(_audio);
            return;
        }

        _uiAudio?.ButtonClick?.Play(_audio);
    }

    // --- 供外部清空事件，防止重複使用時發生事件疊加 ---
    public void ClearListeners()
    {
        OnClicked = null;
    }

    // --- 供 BoardTView 設定選項文字 ---
    public void SetContent(string title, string description, Sprite icon = null)
    {
        if (titleText != null) titleText.text = title;
        if (descriptionText != null) descriptionText.text = description;
        if (iconImage != null && icon != null)
        {
            iconImage.sprite = icon;
            iconImage.gameObject.SetActive(true);
        }
    }
}
