using System;
using UnityEngine;
using Zenject;

/// <summary>
/// 跨場景共用的閒置提示表現層：訂閱 ShowMoveHintSignal / HideMoveHintSignal，
/// 顯示「起點→終點提示箭頭（或路徑線）」與「終點虛擬棋子」。
///
/// 防衝突設計：
/// 1. 只管理自己建立的提示狀態（_isShowingHint），未顯示時絕不呼叫任何 Clear。
/// 2. 只清理 SnappedPreview（不動 FreeDragPreview），避免誤清玩家拖曳中的棋子。
/// 3. 監聽 IBoardInputService.OnPieceSelected，玩家選棋瞬間搶先收起提示，
///    消除同幀內 HideMoveHintSignal 晚到而覆蓋玩家預覽的競態問題。
/// </summary>
public class MoveHintPresenter : IInitializable, IDisposable
{
    [Inject] private readonly SignalBus _signalBus;
    [InjectOptional] private readonly IPiecePreviewVisualizerService _previewVisualizer;
    [InjectOptional] private readonly IArrowVisualizerService _arrowVisualizer;
    [InjectOptional] private readonly IBoardInputService _inputService;

    // true  = 使用 3D 拋物線箭頭 (IArrowVisualizerService)
    // false = 改用貼地移動路徑線 (IPiecePreviewVisualizerService.ShowMovePath)
    //         ※ 若 MGF 的批次預覽也有用到 IArrowVisualizerService，請設為 false 以免 ClearArrows 誤清已規劃箭頭
    private readonly bool _useParabolicArrow;

    private bool _isShowingHint;

    public MoveHintPresenter(bool useParabolicArrow = true)
    {
        _useParabolicArrow = useParabolicArrow;
    }

    public void Initialize()
    {
        _signalBus.Subscribe<ShowMoveHintSignal>(OnShowHint);
        _signalBus.Subscribe<HideMoveHintSignal>(OnHideHint);
        _signalBus.Subscribe<PhaseEndRequestedSignal>(OnHideHint);
        _signalBus.Subscribe<ForceBattleResetSignal>(OnHideHint);

        if (_inputService != null)
        {
            _inputService.OnPieceSelected += OnPlayerSelectedPiece;
        }
    }

    public void Dispose()
    {
        HideCurrentHint();

        _signalBus?.TryUnsubscribe<ShowMoveHintSignal>(OnShowHint);
        _signalBus?.TryUnsubscribe<HideMoveHintSignal>(OnHideHint);
        _signalBus?.TryUnsubscribe<PhaseEndRequestedSignal>(OnHideHint);
        _signalBus?.TryUnsubscribe<ForceBattleResetSignal>(OnHideHint);

        if (_inputService != null)
        {
            _inputService.OnPieceSelected -= OnPlayerSelectedPiece;
        }
    }

    private void OnShowHint(ShowMoveHintSignal signal)
    {
        var hint = signal.Hint;
        if (hint == null || hint.PieceId == null || hint.From == null || hint.To == null)
            return;

        // 若前一個提示還在畫面上，先清乾淨再畫新的
        if (_isShowingHint)
        {
            HideCurrentHint();
        }

        // 1. 在目標格顯示半透明虛擬棋子（確保關閉可能殘留的危險警告）
        if (_previewVisualizer != null)
        {
            _previewVisualizer.SetDangerWarning(false);
            _previewVisualizer.ShowSnappedPreview(hint.PieceId, hint.From, hint.To);
        }

        // 2. 畫出起點到終點的引導箭頭或貼地路徑線
        if (_useParabolicArrow && _arrowVisualizer != null)
        {
            _arrowVisualizer.DrawBoardArrow(hint.From, hint.To);
        }
        else if (_previewVisualizer != null)
        {
            _previewVisualizer.ShowMovePath(hint.From, hint.To);
        }

        _isShowingHint = true;
        Debug.Log($"[MoveHintPresenter] 顯示提示 ({hint.Reason}): {hint.PieceId} ({hint.From.X},{hint.From.Y}) → ({hint.To.X},{hint.To.Y})");
    }

    private void OnHideHint()
    {
        HideCurrentHint();
    }

    private void OnPlayerSelectedPiece(PieceID _)
    {
        // 玩家剛點選棋子，立刻撤掉提示；此時 BoardInputService 還沒進入懸停預覽，不會誤清玩家預覽
        HideCurrentHint();
    }

    private void HideCurrentHint()
    {
        if (!_isShowingHint) return;
        _isShowingHint = false;

        if (_useParabolicArrow && _arrowVisualizer != null)
        {
            _arrowVisualizer.ClearArrows();
        }
        else if (_previewVisualizer != null)
        {
            _previewVisualizer.ClearMovePath();
        }

        // 只清吸附預覽（不動 FreeDragPreview）
        _previewVisualizer?.ClearSnappedPreview();
    }
}