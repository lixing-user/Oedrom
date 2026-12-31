using System;
using ChessPieceCardProduction;
using UnityEngine;
using Zenject;

public interface IPiecePreviewVisualizerService
{
    void ShowFreeDragPreview(PieceID pieceId, Vector3 mouseWorldPos);
    void ShowSnappedPreview(PieceID pieceId, PiecePosition from, PiecePosition to);
    void ShowMovePath(PiecePosition from, PiecePosition to);
    void ClearMovePath();
    void SetDangerWarning(bool isDangerous);
    void ClearDraggingPreview();
    void ClearSnappedPreview();
    void ClearAllPreviews();
}

public class PiecePreviewVisualizerService : IPiecePreviewVisualizerService, IInitializable, IDisposable
{
    [Inject] private readonly IPiecePreviewView _view;
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly IBoardQueryService _board;
    [Inject] private readonly ICardConfigProvider _cardConfigProvider;
    [Inject] private readonly ICoordinateConverter _coordinateConverter;
    [Inject] private readonly ITerrainHeightSampler _heightSampler;
    [Inject] private readonly BoardSettings _settings;
    [InjectOptional] private readonly IStandbyZone _standbyZone;

    private PiecePosition _lastPathFrom;
    private PiecePosition _lastPathTo;
    private bool _isPathVisible;
    private Vector3[] _pathBuffer;


    #region Lifecycle
    public void Initialize()
    {
        _signalBus.Subscribe<PhaseEndRequestedSignal>(OnPhaseEnd);
    }

    public void Dispose()
    {
        _signalBus?.TryUnsubscribe<PhaseEndRequestedSignal>(OnPhaseEnd);
        ClearAllPreviews();
    }

    private void OnPhaseEnd(PhaseEndRequestedSignal _)
    {
        ClearAllPreviews();
    }
    #endregion

    #region IPiecePreviewVisualizerService
    public void ShowFreeDragPreview(PieceID pieceId, Vector3 mouseWorldPos)
    {
        if (!TryResolveVisualAssets(pieceId, out GameObject prefab, out Material teamMaterial))
            return;

        float terrainY = _heightSampler.GetTerrainHeightAt(mouseWorldPos);
        float dragOffset = _settings != null ? _settings.DragOffset : 0f;
        Vector3 targetPos = new Vector3(mouseWorldPos.x, terrainY + dragOffset, mouseWorldPos.z);

        _view.ShowFreeDrag(prefab, teamMaterial, targetPos);
    }

    public void ShowSnappedPreview(PieceID pieceId, PiecePosition from, PiecePosition to)
    {
        if (to == null) return;
        if (!TryResolveVisualAssets(pieceId, out GameObject prefab, out Material teamMaterial))
            return;

        Vector3 targetWorldPos = _coordinateConverter.PieceToWorldPosition(to);
        float terrainY = _heightSampler.GetTerrainHeightAt(to.X, to.Y);
        Vector3 snappedPos = new Vector3(targetWorldPos.x, terrainY, targetWorldPos.z);

        _view.ShowSnapped(prefab, teamMaterial, snappedPos);
    }

    public void ShowMovePath(PiecePosition from, PiecePosition to)
    {
        if (from == null || to == null || from.Equals(to))
        {
            ClearMovePath();
            return;
        }

        if (_isPathVisible && from.Equals(_lastPathFrom) && to.Equals(_lastPathTo))
            return;

        _lastPathFrom = from;
        _lastPathTo = to;
        _isPathVisible = true;

        int count = _view.PathSampleCount;
        if (_pathBuffer == null || _pathBuffer.Length < count)
            _pathBuffer = new Vector3[count];

        Vector3 start = _coordinateConverter.PieceToWorldPosition(from);
        Vector3 end = _coordinateConverter.PieceToWorldPosition(to);
        float heightOffset = _view.PathHeightOffset;

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / (count - 1);
            Vector3 point = Vector3.Lerp(start, end, t);
            point.y = _heightSampler.GetTerrainHeightAt(point) + heightOffset;
            _pathBuffer[i] = point;
        }

        _view.ShowMovePath(_pathBuffer, count);
    }

    public void ClearMovePath()
    {
        _lastPathFrom = null;
        _lastPathTo = null;
        _isPathVisible = false;
        _view.ClearMovePath();
    }

    public void SetDangerWarning(bool isDangerous)
    {
        _view.SetDangerWarning(isDangerous);
    }

    public void ClearDraggingPreview()
    {
        _view.ClearDragging();
    }

    public void ClearSnappedPreview()
    {
        _view.ClearSnapped();
    }

    public void ClearAllPreviews()
    {
        _lastPathFrom = null;
        _lastPathTo = null;
        _isPathVisible = false;
        _view.ClearAll();
    }
    #endregion

    #region Queries
    private bool TryResolveVisualAssets(PieceID pieceId, out GameObject previewPrefab, out Material teamMaterial)
    {
        previewPrefab = null;
        teamMaterial = null;

        ChessPiece piece = FindPiece(pieceId);
        if (piece == null || !_cardConfigProvider.TryGetConfig(piece.Type, out CardConfig config))
            return false;

        previewPrefab = config.previewPrefab;

        int teamIndex = (int)piece.Team;
        if (_settings != null && _settings.TeamMaterials != null &&
            teamIndex >= 0 && teamIndex < _settings.TeamMaterials.Length)
        {
            teamMaterial = _settings.TeamMaterials[teamIndex];
        }

        return previewPrefab != null;
    }

    private ChessPiece FindPiece(PieceID pieceId)
    {
        if (pieceId == null) return null;

        var piece = _board.GetPieceById(pieceId);
        if (piece != null) return piece;

        return _standbyZone != null ? _standbyZone.GetPieceById(pieceId) : null;
    }
    #endregion
}