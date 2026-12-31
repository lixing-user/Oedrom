using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

public class TacticalRouteView : MonoBehaviour
{
    [Header("UI 互動與阻擋")]
    [SerializeField] private Button _toggleButton;          // 右上角開啟/關閉按鈕
    [SerializeField] private GameObject _inputBlockerPanel; // 全螢幕透明 Raycast Blocker（層級在 _toggleButton 下方）
    [SerializeField] private CanvasGroup _modeHintBanner;   // 底部提示字（例如「[戰術路線] 再按一次或 Esc 返回」）

    [Header("3D 路線繪製")]
    [SerializeField] private LineRenderer _routeLine;
    [SerializeField] private Transform _nodeMarkerContainer;
    [SerializeField] private GameObject _nodeMarkerPrefab;  // 轉折點圓環 Prefab
    [SerializeField] private GameObject _goalMarkerPrefab;  // 終點菱形 Prefab

    [Header("URP 重濾鏡")]
    [SerializeField] private Volume _tacticalFilterVolume;  // 專屬 Global Volume（預設 weight = 0）

    public event Action OnToggleButtonClicked;

    private readonly List<GameObject> _spawnedMarkers = new();
    private Tween _volumeTween;
    private Tween _bannerTween;

    private void Awake()
    {
        if (_toggleButton != null)
            _toggleButton.onClick.AddListener(() => OnToggleButtonClicked?.Invoke());

        SetImmediateHidden();
    }

    private void OnDestroy()
    {
        _volumeTween?.Kill();
        _bannerTween?.Kill();
    }

    public void Show(List<Vector3> sampledLinePoints, List<Vector3> nodeWorldPositions, float fadeDuration)
    {
        if (_inputBlockerPanel != null) _inputBlockerPanel.SetActive(true);

        // 1. 繪製貼地路線
        if (_routeLine != null)
        {
            _routeLine.positionCount = sampledLinePoints.Count;
            _routeLine.SetPositions(sampledLinePoints.ToArray());
            _routeLine.enabled = true;
        }

        // 2. 生成節點標記
        RebuildMarkers(nodeWorldPositions);

        // 3. 濾鏡與提示字淡入
        TweenVolume(1f, fadeDuration);
        TweenBanner(1f, fadeDuration);
    }

    public void Hide(float fadeDuration)
    {
        if (_inputBlockerPanel != null) _inputBlockerPanel.SetActive(false);
        if (_routeLine != null) _routeLine.enabled = false;

        ClearMarkers();
        TweenVolume(0f, fadeDuration);
        TweenBanner(0f, fadeDuration);
    }

    private void RebuildMarkers(List<Vector3> nodeWorldPositions)
    {
        ClearMarkers();
        if (_nodeMarkerContainer == null || nodeWorldPositions == null) return;

        for (int i = 0; i < nodeWorldPositions.Count; i++)
        {
            bool isGoal = (i == nodeWorldPositions.Count - 1);
            GameObject prefab = (isGoal && _goalMarkerPrefab != null) ? _goalMarkerPrefab : _nodeMarkerPrefab;
            if (prefab == null) continue;

            var marker = Instantiate(prefab, nodeWorldPositions[i], Quaternion.identity, _nodeMarkerContainer);
            _spawnedMarkers.Add(marker);
        }
    }

    private void ClearMarkers()
    {
        foreach (var marker in _spawnedMarkers)
        {
            if (marker != null) Destroy(marker);
        }
        _spawnedMarkers.Clear();
    }

    private void TweenVolume(float targetWeight, float duration)
    {
        if (_tacticalFilterVolume == null) return;
        _volumeTween?.Kill();
        _volumeTween = DOTween.To(
            () => _tacticalFilterVolume.weight,
            w => _tacticalFilterVolume.weight = w,
            targetWeight,
            duration
        ).SetUpdate(true);
    }

    private void TweenBanner(float targetAlpha, float duration)
    {
        if (_modeHintBanner == null) return;
        _bannerTween?.Kill();
        _bannerTween = _modeHintBanner.DOFade(targetAlpha, duration).SetUpdate(true);
    }

    private void SetImmediateHidden()
    {
        if (_inputBlockerPanel != null) _inputBlockerPanel.SetActive(false);
        if (_routeLine != null) _routeLine.enabled = false;
        if (_tacticalFilterVolume != null) _tacticalFilterVolume.weight = 0f;
        if (_modeHintBanner != null) _modeHintBanner.alpha = 0f;
    }
}