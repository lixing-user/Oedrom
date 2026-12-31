using DG.Tweening;
using System;
using System.Collections;
using TMPro;
using UnityEngine;

public class RewindTransitionView : MonoBehaviour
{
    #region Fields & Properties 
    [Header("UI 容器")]
    [SerializeField] private CanvasGroup _mainCanvasGroup;
    [SerializeField] private float _fadeInTime = 0.5f;
    [SerializeField] private float _fadeOutTime = 0.5f;

    //[Header("Rewind 特效")]
    //[SerializeField] private RectTransform _rewindTextTransform;
    //[SerializeField] private TMP_Text _rewindText;

        [Header("Image Animation Settings")]
    [SerializeField] private RectTransform _leftImage;
    [SerializeField] private RectTransform _rightImage;
    [SerializeField] private Vector2 _moveOffset = new Vector2(1250f, 165f);
    [SerializeField] private float _moveTime = 0.5f;

    private Vector2 _leftOriginalPos;
    private Vector2 _rightOriginalPos;
    #endregion


    private void Awake()
    {
        if (_leftImage != null) _leftOriginalPos = _leftImage.anchoredPosition;
        if (_rightImage != null) _rightOriginalPos = _rightImage.anchoredPosition;

        HideAllEffects();
    }

    private void OnDestroy()
    {
        KillAllTweens();
    }

    #region 舊版實作
    //public void PlayRewindEffect(Team winner)
    //{
    //    if (_mainCanvasGroup != null)
    //    {
    //        _mainCanvasGroup.alpha = 1f;
    //        _mainCanvasGroup.blocksRaycasts = true;
    //        // 背景黑幕平滑淡入 (0.3秒)
    //        _mainCanvasGroup.DOFade(1f, 0.3f).SetUpdate(true);
    //    }

    //    //if (_rewindTextTransform != null && _rewindText != null)
    //    //{
    //    //    _rewindTextTransform.gameObject.SetActive(true);

    //    //    // 為了通用性，不論誰贏，回溯動畫都採用統一的視覺顏色 (例如藍色/黃色)
    //    //    _rewindText.color = Color.cyan;
    //    //    _rewindText.text = "REWIND";

    //    //    // 文字瞬間放大後縮回原比例，增加打擊感
    //    //    _rewindTextTransform.localScale = Vector3.one * 5f;
    //    //    _rewindTextTransform.DOScale(Vector3.one, 0.4f).SetEase(Ease.OutBounce).SetUpdate(true);
    //    //}
    //}

    //public void FadeOutEffects(Action onComplete = null)
    //{
    //    if (_mainCanvasGroup == null && _rewindTextTransform == null)
    //    {
    //        // 防呆：如果沒有任何 UI 元素，也要確保 Callback 被執行，以免流程卡死
    //        onComplete?.Invoke();
    //        return;
    //    }
    //    // 停止進場時的動畫，防止互相干擾
    //    _rewindTextTransform.DOKill();

    //    if (_mainCanvasGroup != null)
    //    {
    //        // 黑幕平滑淡出 (0.5秒)，完全透明後再把整個物件關閉
    //        _mainCanvasGroup.DOFade(0f, 0.5f).SetUpdate(true).OnComplete(() =>
    //        {
    //            HideAllEffects();
    //            onComplete?.Invoke();
    //        });
    //    }
    //    else
    //    {
    //        // 防呆：如果沒有 CanvasGroup，也要確保 Callback 被執行，以免流程卡死
    //        HideAllEffects();
    //        onComplete?.Invoke();
    //    }
    //}
    #endregion

    /// <summary>
    /// 蓋幕：暗幕淡入 -> 左右圖片斜向入場定格（並顯示選填文字）
    /// </summary>
    public IEnumerator PlayCoverInRoutine()
    {
        KillAllTweens();

        // 1. 圖片先歸置於畫面外起始點 (左圖左下，右圖右上)
        if (_leftImage != null) _leftImage.anchoredPosition = _leftOriginalPos - _moveOffset;
        if (_rightImage != null) _rightImage.anchoredPosition = _rightOriginalPos + _moveOffset;

        if (_mainCanvasGroup != null)
        {
            _mainCanvasGroup.alpha = 0f;
            _mainCanvasGroup.blocksRaycasts = true;
            _mainCanvasGroup.interactable = false;

            // 2. 暗幕淡入
            yield return _mainCanvasGroup
                .DOFade(1f, _fadeInTime)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .WaitForCompletion();
        }

        // 3. 圖片斜向入場 + 文字彈出
        Sequence enterSeq = DOTween.Sequence().SetUpdate(true);

        if (_leftImage != null)
            enterSeq.Join(_leftImage.DOAnchorPos(_leftOriginalPos, _moveTime).SetEase(Ease.OutCubic));
        if (_rightImage != null)
            enterSeq.Join(_rightImage.DOAnchorPos(_rightOriginalPos, _moveTime).SetEase(Ease.OutCubic));

        yield return enterSeq.WaitForCompletion();
    }

    /// <summary>
    /// 撤幕：左右圖片繼續斜向出場 -> 暗幕淡出 -> 隱藏並歸位
    /// </summary>
    public IEnumerator PlayCoverOutRoutine()
    {
        KillAllTweens();

        // 1. 圖片斜向出場 (左圖往右上，右圖往左下)
        Sequence exitSeq = DOTween.Sequence().SetUpdate(true);

        if (_leftImage != null)
            exitSeq.Join(_leftImage.DOAnchorPos(_leftOriginalPos + _moveOffset, _moveTime).SetEase(Ease.InCubic));
        if (_rightImage != null)
            exitSeq.Join(_rightImage.DOAnchorPos(_rightOriginalPos - _moveOffset, _moveTime).SetEase(Ease.InCubic));

        yield return exitSeq.WaitForCompletion();

        // 2. 暗幕淡出
        if (_mainCanvasGroup != null)
        {
            yield return _mainCanvasGroup
                .DOFade(0f, _fadeOutTime)
                .SetEase(Ease.InQuad)
                .SetUpdate(true)
                .WaitForCompletion();
        }

        // 3. 關閉遮罩並將圖片歸位
        HideAllEffects();
    }

    public void HideAllEffects()
    {
        KillAllTweens();

        if (_mainCanvasGroup != null)
        {
            _mainCanvasGroup.alpha = 0f;
            _mainCanvasGroup.blocksRaycasts = false;
            _mainCanvasGroup.interactable = false;
        }

        if (_leftImage != null) _leftImage.anchoredPosition = _leftOriginalPos;
        if (_rightImage != null) _rightImage.anchoredPosition = _rightOriginalPos;
        // 分別進行防呆與隱藏/清除動畫
        //if (_rewindTextTransform != null)
        //{
        //    _rewindTextTransform.gameObject.SetActive(false);
        //    _rewindTextTransform.DOKill();
        //}
    }

    private void KillAllTweens()
    {
        if (_mainCanvasGroup != null) _mainCanvasGroup.DOKill();
        if (_leftImage != null) _leftImage.DOKill();
        if (_rightImage != null) _rightImage.DOKill();
        //if (_rewindTextTransform != null) _rewindTextTransform.DOKill();
    }
}
