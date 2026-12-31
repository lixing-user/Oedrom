using System;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

public class TacticalRoutePresenter : IInitializable, ITickable, IDisposable
{
    private const string CameraLockToken = "TacticalRouteView";

    [Inject] private readonly TacticalRouteView _view;
    [Inject] private readonly RecommendedRouteConfig _config;
    [Inject] private readonly ICameraPresenter _cameraPresenter;
    [Inject] private readonly ICoordinateConverter _coordinateConverter;
    [Inject] private readonly ITerrainHeightSampler _heightSampler;
    [Inject] private readonly BoardDimensions _dimensions;
    [Inject] private readonly SignalBus _signalBus;

    private readonly KeyCode _toggleKey = KeyCode.Tab; // 快捷鍵切換戰術路線模式
    private bool _isActive;

    public bool IsActive => _isActive;


    public void Initialize()
    {
        _view.OnToggleButtonClicked += ToggleMode;
        _signalBus.Subscribe<BattleStartSignal>(OnForceExit);
        _signalBus.Subscribe<ForceBattleResetSignal>(OnForceExit);
    }

    public void Dispose()
    {
        if (_view != null) _view.OnToggleButtonClicked -= ToggleMode;
        _signalBus.TryUnsubscribe<BattleStartSignal>(OnForceExit);
        _signalBus.TryUnsubscribe<ForceBattleResetSignal>(OnForceExit);

        if (_isActive)
            _cameraPresenter.LockCamera(CameraLockToken, false);
    }

    public void Tick()
    {
        if (Input.GetKeyDown(_toggleKey))
        {
            ToggleMode();
            return;
        }

        if (_isActive && Input.GetKeyDown(KeyCode.Escape))
        {
            ExitMode();
        }
    }

    public void ToggleMode()
    {
        if (_isActive) ExitMode();
        else EnterMode();
    }

    private void EnterMode()
    {
        if (_isActive || _config == null || _config.RouteNodes.Count < 2) return;

        _isActive = true;

        // 1. 先切俯視角，再上鏡頭鎖（順序不可反）
        _cameraPresenter.RequestTopViewMode();
        _cameraPresenter.LockCamera(CameraLockToken, true);

        // 2. 計算貼地路線與節點座標
        BuildTerrainSampledRoute(out var linePoints, out var nodePoints);

        // 3. 顯示路線、濾鏡與阻擋層
        _view.Show(linePoints, nodePoints, _config.FilterFadeDuration);
    }

    private void ExitMode()
    {
        if (!_isActive) return;

        _isActive = false;

        // 1. 關閉視覺與阻擋層
        _view.Hide(_config.FilterFadeDuration);

        // 2. 先解鏡頭鎖，再還原預設視角
        _cameraPresenter.LockCamera(CameraLockToken, false);
        _cameraPresenter.RequestDefaultMode();
    }

    private void OnForceExit() => ExitMode();

    private void BuildTerrainSampledRoute(out List<Vector3> linePoints, out List<Vector3> nodePoints)
    {
        linePoints = new List<Vector3>();
        nodePoints = new List<Vector3>();

        var nodes = _config.RouteNodes;
        for (int i = 0; i < nodes.Count; i++)
        {
            Vector3 worldPos = GridToTerrainWorld(nodes[i]);
            nodePoints.Add(worldPos);
        }

        int samples = Mathf.Max(2, _config.SamplesPerSegment);
        for (int i = 0; i < nodePoints.Count - 1; i++)
        {
            Vector3 start = nodePoints[i];
            Vector3 end = nodePoints[i + 1];

            for (int s = 0; s < samples; s++)
            {
                // 避免相鄰線段重複加入同一個轉折點
                if (i > 0 && s == 0) continue;

                float t = (float)s / (samples - 1);
                Vector3 sample = Vector3.Lerp(start, end, t);
                sample.y = _heightSampler.GetTerrainHeightAt(sample) + _config.TerrainHeightOffset;
                linePoints.Add(sample);
            }
        }
    }

    private Vector3 GridToTerrainWorld(Vector2Int grid)
    {
        var piecePos = PiecePosition.Create(grid.x, grid.y, _dimensions);
        Vector3 world = _coordinateConverter.PieceToWorldPosition(piecePos);
        world.y = _heightSampler.GetTerrainHeightAt(world) + _config.TerrainHeightOffset;
        return world;
    }
}