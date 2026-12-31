using System;
using Zenject;

/// <summary>
/// 負責將棋盤 Hover 事件轉為棋子的可操作發光回饋（與 CardInput 的 Hover 發光對齊）。
/// 不影響 PieceInfoPresenter 對敵我雙方的資訊檢視。
/// </summary>
public class PieceHoverPresenter : IInitializable, IDisposable
{
    [Inject] private readonly IBoardInputService _inputService;
    [Inject] private readonly IPieceViewRegistry _viewRegistry;
    [InjectOptional] private readonly SignalBus _signalBus;

    private PieceID _highlightedPieceId;

    public void Initialize()
    {
        _inputService.OnPieceHovered += OnPieceHovered;
        _inputService.OnPieceHoverExited += ClearHighlight;
        _inputService.OnPieceSelected += OnPieceSelected;
        _signalBus?.Subscribe<ForceBattleResetSignal>(OnBattleReset);
    }

    public void Dispose()
    {
        ClearHighlight();

        if (_inputService != null)
        {
            _inputService.OnPieceHovered -= OnPieceHovered;
            _inputService.OnPieceHoverExited -= ClearHighlight;
            _inputService.OnPieceSelected -= OnPieceSelected;
        }

        _signalBus?.TryUnsubscribe<ForceBattleResetSignal>(OnBattleReset);
    }

    private void OnPieceHovered(PieceID pieceId)
    {
        // 先清掉前一顆，避免滑鼠從我方棋子直接滑到鄰近敵方棋子時殘留高光
        ClearHighlight();

        if (pieceId == null || !_inputService.CanSelectPiece(pieceId))
            return;

        var view = _viewRegistry.GetView(pieceId);
        if (view == null) return;

        _highlightedPieceId = pieceId;
        view.SetHovered(true);
    }

    private void OnPieceSelected(PieceID _)
    {
        ClearHighlight();
    }

    private void OnBattleReset(ForceBattleResetSignal _)
    {
        ClearHighlight();
    }

    private void ClearHighlight()
    {
        if (_highlightedPieceId == null) return;

        var view = _viewRegistry.GetView(_highlightedPieceId);
        _highlightedPieceId = null;

        if (view != null)
            view.SetHovered(false);
    }
}