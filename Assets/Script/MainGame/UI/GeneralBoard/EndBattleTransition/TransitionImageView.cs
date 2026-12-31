using DG.Tweening;
using System;
using System.Collections;
using UnityEngine;

public interface ITransitionPlayer
{
    IEnumerator PlayIn();   // 蓋上
    IEnumerator PlayOut();  // 撤除
    void Cancel();
}

public class TransitionImageView : MonoBehaviour, ITransitionPlayer
{
    [Serializable]
    public class Item
    {
        public RectTransform target;
        public Vector2 enterFrom;   // 相對原位的入場起點偏移
        public Vector2 exitTo;      // 相對原位的出場終點偏移
        public float delay;
    }

    [SerializeField] private CanvasGroup _group;   // 可選：暗幕 + 擋點擊
    [SerializeField] private Item[] _items;
    [SerializeField] private float _fadeTime = 0.3f;
    [SerializeField] private float _moveTime = 0.5f;

    private Vector2[] _origin;
    private Sequence _seq;

    private void Awake()
    {
        _origin = new Vector2[_items.Length];
        for (int i = 0; i < _items.Length; i++)
            _origin[i] = _items[i].target.anchoredPosition;
        HideAll();
    }

    private void OnDestroy() => _seq?.Kill();

    public IEnumerator PlayIn()
    {
        _seq?.Kill();
        for (int i = 0; i < _items.Length; i++)
            _items[i].target.anchoredPosition = _origin[i] + _items[i].enterFrom;

        if (_group != null)
        {
            _group.alpha = 0f;
            _group.blocksRaycasts = true;   // 過場期間擋住按鈕
        }

        _seq = DOTween.Sequence().SetUpdate(true);
        if (_group != null) _seq.Append(_group.DOFade(1f, _fadeTime));
        for (int i = 0; i < _items.Length; i++)
            _seq.Join(_items[i].target.DOAnchorPos(_origin[i], _moveTime)
                .SetEase(Ease.OutCubic).SetDelay(_items[i].delay));

        yield return _seq.WaitForCompletion();
    }

    public IEnumerator PlayOut()
    {
        _seq?.Kill();
        _seq = DOTween.Sequence().SetUpdate(true);
        for (int i = 0; i < _items.Length; i++)
            _seq.Join(_items[i].target.DOAnchorPos(_origin[i] + _items[i].exitTo, _moveTime)
                .SetEase(Ease.InCubic).SetDelay(_items[i].delay));
        if (_group != null) _seq.Append(_group.DOFade(0f, _fadeTime));

        yield return _seq.WaitForCompletion();
        HideAll();
    }

    public void Cancel() => HideAll();

    private void HideAll()
    {
        _seq?.Kill();
        if (_group != null) { _group.alpha = 0f; _group.blocksRaycasts = false; }

        if (_origin == null) return;
        for (int i = 0; i < _items.Length; i++)
        {
            // 場景卸載後，由外部 coroutine 回來呼叫時 target 可能已被銷毀
            if (_items[i].target != null)
                _items[i].target.anchoredPosition = _origin[i];
        }
    }
}
