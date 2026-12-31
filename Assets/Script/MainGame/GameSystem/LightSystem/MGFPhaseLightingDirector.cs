using System;
using System.Collections.Generic;
using Zenject;

/// <summary>
/// MGF 階段光線引導導演（純邏輯協調層）：
/// 監聽階段切換、出牌、選棋、移動預覽與結束請求，管理可行動白棋的 ActivePiece 光層，
/// 並向 IMGFPhaseLightingView 下達語意化燈光指令。
/// </summary>
public class MGFPhaseLightingDirector : IInitializable, IDisposable
{
    #region Dependencies
    [Inject] private readonly IMGFPhaseLightingView _view;
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly ITurnManager _turnManager;
    [Inject] private readonly IBoardInputService _boardInputService;
    [Inject] private readonly IBoardQueryService _boardQuery;
    [Inject] private readonly IPieceViewRegistry _viewRegistry;
    [InjectOptional] private readonly BoardContextId _myContextId;
    #endregion

    #region State
    private GamePhaseState _currentPhase = GamePhaseState.MainPhase1;
    private bool _isPlayerTurn;
    private bool _hasPlacedCardThisTurn;
    private bool _isHoldingPiece;

    private readonly HashSet<PieceID> _litPieceIds = new();
    private readonly HashSet<PieceID> _plannedPieceIds = new();
    #endregion

    #region Lifecycle
    public void Initialize()
    {
        _signalBus.Subscribe<PhaseChangedSignal>(OnPhaseChanged);
        _signalBus.Subscribe<PhaseEndRequestedSignal>(OnPhaseEndRequested);
        _signalBus.Subscribe<PieceSpawnedSignal>(OnPieceSpawned);
        _signalBus.Subscribe<PreviewMoveSignal>(OnPreviewMove);
        _signalBus.Subscribe<PieceMovedSignal>(OnPieceMoved);
        _signalBus.Subscribe<PieceRemovedSignal>(OnPieceRemoved);
        _signalBus.Subscribe<BoardInitializedSignal>(OnBoardInitialized);

        if (_boardInputService != null)
        {
            _boardInputService.OnPieceSelected += OnPieceSelected;
            _boardInputService.OnSelectionCanceled += OnSelectionCanceled;
        }

        SyncInitialState();
    }

    public void Dispose()
    {
        if (_signalBus != null)
        {
            _signalBus.TryUnsubscribe<PhaseChangedSignal>(OnPhaseChanged);
            _signalBus.TryUnsubscribe<PhaseEndRequestedSignal>(OnPhaseEndRequested);
            _signalBus.TryUnsubscribe<PieceSpawnedSignal>(OnPieceSpawned);
            _signalBus.TryUnsubscribe<PreviewMoveSignal>(OnPreviewMove);
            _signalBus.TryUnsubscribe<PieceMovedSignal>(OnPieceMoved);
            _signalBus.TryUnsubscribe<PieceRemovedSignal>(OnPieceRemoved);
            _signalBus.TryUnsubscribe<BoardInitializedSignal>(OnBoardInitialized);
        }

        if (_boardInputService != null)
        {
            _boardInputService.OnPieceSelected -= OnPieceSelected;
            _boardInputService.OnSelectionCanceled -= OnSelectionCanceled;
        }

        ClearAllActivePieceLights();
        _view?.StopAllEffects();
    }

    private void SyncInitialState()
    {
        if (_turnManager == null) return;

        _isPlayerTurn = _turnManager.CurrentTurn == Team.White;
        if (_isPlayerTurn)
            EnterWhiteTurnIdle();
        else
            EnterEnemyTurn();
    }
    #endregion

    #region Signal & Input Handlers
    private void OnBoardInitialized(BoardInitializedSignal _)
    {
        if (_isPlayerTurn && IsInteractivePhase(_currentPhase))
        {
            RefreshActiveWhitePieces();
            UpdateBreathState();
        }
    }

    private void OnPhaseChanged(PhaseChangedSignal signal)
    {
        _currentPhase = signal.CurrentPhase;
        _isPlayerTurn = _turnManager != null && _turnManager.CurrentTurn == Team.White;

        if (!_isPlayerTurn)
        {
            EnterEnemyTurn();
            return;
        }

        switch (_currentPhase)
        {
            case GamePhaseState.MainPhase1:
                if (signal.PreviousPhase == GamePhaseState.MovementPhase)
                    ReturnToCardChoice();
                else
                    EnterWhiteTurnIdle();
                break;

            case GamePhaseState.MovementPhase:
                EnterPlayerMovement();
                break;

            case GamePhaseState.MainPhase2:
            case GamePhaseState.ResolutionPhase:
            case GamePhaseState.EndPhase:
                EnterNonInteractivePlayer();
                break;
        }
    }

    private void OnPhaseEndRequested(PhaseEndRequestedSignal _)
    {
        if (!_isPlayerTurn) return;

        // 玩家點擊結束按鈕或熱鍵的瞬間立刻收光，避免等結算協程時棋子還在呼吸
        _isHoldingPiece = false;
        _view.FadeActivePieceOff();
        ClearAllActivePieceLights();
    }

    private void OnPieceSpawned(PieceSpawnedSignal signal)
    {
        if (_myContextId != null && signal.ContextId != _myContextId) return;
        if (!_isPlayerTurn || _currentPhase != GamePhaseState.MainPhase1) return;

        var view = _viewRegistry?.GetView(signal.PieceId);
        if (view == null || view.GetTeam() != Team.White) return;

        _hasPlacedCardThisTurn = true;
        TriggerPostCardPlacementGuidance();
    }

    private void OnPieceSelected(PieceID pieceId)
    {
        if (!_isPlayerTurn || !IsInteractivePhase(_currentPhase)) return;

        _isHoldingPiece = true;
        _view.ApplyPieceHeldFocus(_hasPlacedCardThisTurn);

        if (_litPieceIds.Count > 0)
            _view.SetActivePieceSteady();
    }

    private void OnSelectionCanceled()
    {
        if (!_isHoldingPiece) return;
        _isHoldingPiece = false;

        if (!_isPlayerTurn || !IsInteractivePhase(_currentPhase)) return;

        if (!_hasPlacedCardThisTurn && _currentPhase == GamePhaseState.MainPhase1)
            _view.ApplyReturnToCardChoice();

        RefreshActiveWhitePieces();
        UpdateBreathState();
    }

    private void OnPreviewMove(PreviewMoveSignal signal)
    {
        if (!_isPlayerTurn || signal.PieceId == null) return;

        _plannedPieceIds.Add(signal.PieceId);
        SetPieceLit(signal.PieceId, false);

        if (_litPieceIds.Count == 0)
            _view.FadeActivePieceOff();
    }

    private void OnPieceMoved(PieceMovedSignal signal)
    {
        if (_myContextId != null && signal.ContextId != _myContextId) return;
        if (signal.PieceId == null) return;

        _plannedPieceIds.Add(signal.PieceId);
        SetPieceLit(signal.PieceId, false);
    }

    private void OnPieceRemoved(PieceRemovedSignal signal)
    {
        if (_myContextId != null && signal.ContextId != _myContextId) return;
        if (signal.PieceId == null) return;

        SetPieceLit(signal.PieceId, false);
    }
    #endregion

    #region State Transitions
    private void EnterWhiteTurnIdle()
    {
        _hasPlacedCardThisTurn = false;
        _isHoldingPiece = false;
        _plannedPieceIds.Clear();

        _view.ApplyWhiteTurnIdle();
        RefreshActiveWhitePieces();
        UpdateBreathState();
    }

    private void ReturnToCardChoice()
    {
        _isHoldingPiece = false;

        _view.ApplyReturnToCardChoice();
        RefreshActiveWhitePieces();
        UpdateBreathState();
    }

    private void TriggerPostCardPlacementGuidance()
    {
        _view.PlayPostCardGuidancePulse();
        RefreshActiveWhitePieces();

        if (!_isHoldingPiece)
            UpdateBreathState();
    }

    private void EnterPlayerMovement()
    {
        _view.ApplyMovementFocus(_hasPlacedCardThisTurn);
        RefreshActiveWhitePieces();

        if (_isHoldingPiece && _litPieceIds.Count > 0)
            _view.SetActivePieceSteady();
        else
            UpdateBreathState();
    }

    private void EnterNonInteractivePlayer()
    {
        _isHoldingPiece = false;
        _hasPlacedCardThisTurn = false;
        _plannedPieceIds.Clear();

        _view.ApplyNonInteractivePlayer();
        ClearAllActivePieceLights();
    }

    private void EnterEnemyTurn()
    {
        _isHoldingPiece = false;
        _hasPlacedCardThisTurn = false;
        _plannedPieceIds.Clear();

        _view.ApplyEnemyTurn();
        ClearAllActivePieceLights();
    }
    #endregion

    #region Active Piece Layer Management
    private void UpdateBreathState()
    {
        if (_litPieceIds.Count == 0)
        {
            _view.FadeActivePieceOff();
            return;
        }

        if (_hasPlacedCardThisTurn)
            _view.StartStrongBreath();
        else
            _view.StartWeakBreath();
    }

    private void RefreshActiveWhitePieces()
    {
        ClearAllActivePieceLights();

        uint layerBit = _view.ActivePieceLayerBit;
        if (layerBit == 0u || _boardQuery == null || _viewRegistry == null)
            return;

        var whitePieces = _boardQuery.GetPiecesByTeam(Team.White);
        if (whitePieces == null) return;

        foreach (var piece in whitePieces)
        {
            if (piece == null || piece.CurrentPosition == null || piece.IsCaptured)
                continue;

            if (_plannedPieceIds.Contains(piece.Id))
                continue;

            if (_boardInputService != null && !_boardInputService.CanSelectPiece(piece.Id))
                continue;

            SetPieceLit(piece.Id, true);
        }
    }

    private void SetPieceLit(PieceID pieceId, bool lit)
    {
        uint layerBit = _view.ActivePieceLayerBit;
        if (pieceId == null || layerBit == 0u || _viewRegistry == null)
            return;

        var pieceView = _viewRegistry.GetView(pieceId);
        if (pieceView != null)
            pieceView.SetActivePieceLight(lit, layerBit);

        if (lit) _litPieceIds.Add(pieceId);
        else _litPieceIds.Remove(pieceId);
    }

    private void ClearAllActivePieceLights()
    {
        if (_litPieceIds.Count == 0) return;

        uint layerBit = _view.ActivePieceLayerBit;
        if (_viewRegistry != null && layerBit != 0u)
        {
            foreach (var id in _litPieceIds)
            {
                var pieceView = _viewRegistry.GetView(id);
                if (pieceView != null)
                    pieceView.SetActivePieceLight(false, layerBit);
            }
        }

        _litPieceIds.Clear();
    }

    private static bool IsInteractivePhase(GamePhaseState phase)
    {
        return phase == GamePhaseState.MainPhase1 || phase == GamePhaseState.MovementPhase;
    }
    #endregion
}