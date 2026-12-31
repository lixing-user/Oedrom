using System;
using Zenject;

/// <summary>
/// 表現層：依玩家的選取狀態，控制棋子本體的「拿起／放下」。
/// 跟隨游標的半透明分身仍由 PiecePreviewVisualizerService 負責。
/// </summary>
public class PieceHeldPresenter : IInitializable, IDisposable
{
    [Inject] private readonly IBoardInputService _inputService;
    [Inject] private readonly IPieceViewRegistry _viewRegistry;

    private PieceView _heldView;

    public void Initialize()
    {
        _inputService.OnPieceSelected += Hold;
        _inputService.OnSelectionCanceled += Release;   // 取消與放置都會走這個事件
    }

    public void Dispose()
    {
        _inputService.OnPieceSelected -= Hold;
        _inputService.OnSelectionCanceled -= Release;
        _heldView = null;   // 場景卸載中，不再建立新的 Tween
    }

    private void Hold(PieceID pieceId)
    {
        Release();   // 保險：同時間只會有一顆被拿起

        _heldView = _viewRegistry.GetView(pieceId);
        if (_heldView != null) _heldView.SetHeld(true);
    }

    // 可重複呼叫（ForceCancel 會連續觸發兩次取消事件）
    private void Release()
    {
        if (_heldView != null) _heldView.SetHeld(false);
        _heldView = null;
    }
}