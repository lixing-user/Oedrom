using System;
using System.Collections.Generic;
using Zenject;

/// <summary>
/// 戰鬥場景光線引導導演（Normal / Chase / Escape / Final Battle 共用）：
/// 監聽 FlowEnteredSignal（OnEnter 就緒後觸發）與棋盤輸入事件，
/// 同步點亮「盤面可行動白棋」與「StandbyZone 可回場白棋」的呼吸光。
/// </summary>
public class BattleFlowLightingDirector : IInitializable, IDisposable
{
    #region Dependencies
    [Inject] private readonly IBoardLightingView _view;
    [Inject] private readonly SignalBus _signalBus;
    [Inject] private readonly IBoardInputService _boardInputService;
    [Inject] private readonly IBoardQueryService _boardQuery;
    [Inject] private readonly IPieceViewRegistry _viewRegistry;
    [InjectOptional] private readonly IStandbyZone _standbyZone;
    [InjectOptional] private readonly GameFlowStateMachine _flowMachine;
    [InjectOptional] private readonly BoardContextId _myContextId;
    #endregion

    #region State
    private GameFlow _currentFlow = GameFlow.Setup;
    private bool _isHoldingPiece;

    private readonly HashSet<PieceID> _litPieceIds = new();
    #endregion

    #region Lifecycle
    public void Initialize()
    {
        _signalBus.Subscribe<FlowChangedSignal>(OnFlowChanged);
        _signalBus.Subscribe<FlowEnteredSignal>(OnFlowEntered);
        _signalBus.Subscribe<PieceSpawnedSignal>(OnPieceSpawned);
        _signalBus.Subscribe<PieceRemovalPresentedSignal>(OnPieceRemovalPresented);
        _signalBus.Subscribe<PieceRestoredSignal>(OnPieceRestored);
        _signalBus.Subscribe<ForceBattleResetSignal>(OnBattleReset);

        if (_boardInputService != null)
        {
            _boardInputService.OnPieceSelected += OnPieceSelected;
            _boardInputService.OnSelectionCanceled += OnSelectionCanceled;
        }

        // 若 GameFlowStateMachine 先於本 Director 完成初始化，主動同步當前狀態
        if (_flowMachine != null)
            ApplyEnteredFlow(_flowMachine.CurrentFlow, _flowMachine.GetPreviousFlow());
    }

    public void Dispose()
    {
        if (_signalBus != null)
        {
            _signalBus.TryUnsubscribe<FlowChangedSignal>(OnFlowChanged);
            _signalBus.TryUnsubscribe<FlowEnteredSignal>(OnFlowEntered);
            _signalBus.TryUnsubscribe<PieceSpawnedSignal>(OnPieceSpawned);
            _signalBus.TryUnsubscribe<PieceRemovalPresentedSignal>(OnPieceRemovalPresented);
            _signalBus.TryUnsubscribe<PieceRestoredSignal>(OnPieceRestored);
            _signalBus.TryUnsubscribe<ForceBattleResetSignal>(OnBattleReset);
        }

        if (_boardInputService != null)
        {
            _boardInputService.OnPieceSelected -= OnPieceSelected;
            _boardInputService.OnSelectionCanceled -= OnSelectionCanceled;
        }

        ClearAllActivePieceLights();
        _view?.StopAllEffects();
    }
    #endregion

    #region Signal & Input Handlers
    private void OnFlowChanged(FlowChangedSignal signal)
    {
        // 進入結算 / 敵方回合 / 結束的瞬間立刻收掉棋子呼吸光，避免等待演出期間殘留；
        // 主光切換交由 FlowEnteredSignal 處理，避開 Resolution 同幀穿透造成的重複 Tween。
        if (signal.CurrentFlow == GameFlow.Resolution ||
            signal.CurrentFlow == GameFlow.EnemyTurn ||
            signal.CurrentFlow == GameFlow.GameEnd)
        {
            _isHoldingPiece = false;
            _view.SetActivePieceBreath(ActivePieceBreathMode.Off);
            ClearAllActivePieceLights();
        }
    }

    private void OnFlowEntered(FlowEnteredSignal signal)
    {
        ApplyEnteredFlow(signal.CurrentFlow, signal.PreviousFlow);
    }

    private void OnPieceSelected(PieceID pieceId)
    {
        if (_currentFlow != GameFlow.PlayerTurn) return;

        _isHoldingPiece = true;
        _view.SetMood(BoardLightingMood.FocusBoard);
        _view.SetCardLight(CardLightMode.SoftDim);

        if (_litPieceIds.Count > 0)
            _view.SetActivePieceBreath(ActivePieceBreathMode.Steady);
    }

    private void OnSelectionCanceled()
    {
        if (!_isHoldingPiece) return;
        _isHoldingPiece = false;

        if (_currentFlow != GameFlow.PlayerTurn) return;

        _view.SetMood(BoardLightingMood.Normal);
        _view.SetCardLight(CardLightMode.Active);

        RefreshActiveWhitePieces();
        UpdateBreathState();
    }

    private void OnPieceSpawned(PieceSpawnedSignal signal)
    {
        if (_myContextId != null && signal.ContextId != _myContextId) return;
        if (_currentFlow != GameFlow.PlayerTurn) return;

        // 處理 NormalBattle 單步反悔重生成等留在 PlayerTurn 內部的盤面變動
        RefreshActiveWhitePieces();
        if (!_isHoldingPiece) UpdateBreathState();
    }

    private void OnPieceRemovalPresented(PieceRemovalPresentedSignal signal)
    {
        if (_myContextId != null && signal.ContextId != _myContextId) return;

        if (signal.Mode == CaptureMode.Remove)
            SetPieceLit(signal.PieceId, false);

        if (_currentFlow == GameFlow.PlayerTurn)
        {
            RefreshActiveWhitePieces();
            if (!_isHoldingPiece) UpdateBreathState();
        }
    }

    private void OnPieceRestored(PieceRestoredSignal signal)
    {
        if (_myContextId != null && signal.ContextId != _myContextId) return;
        if (_currentFlow != GameFlow.PlayerTurn) return;

        RefreshActiveWhitePieces();
        if (!_isHoldingPiece) UpdateBreathState();
    }

    private void OnBattleReset(ForceBattleResetSignal _)
    {
        _isHoldingPiece = false;
        _view.SetActivePieceBreath(ActivePieceBreathMode.Off);
        ClearAllActivePieceLights();
    }
    #endregion

    #region Flow Transitions
    private void ApplyEnteredFlow(GameFlow currentFlow, GameFlow previousFlow)
    {
        _currentFlow = currentFlow;
        _isHoldingPiece = false;

        switch (currentFlow)
        {
            case GameFlow.Setup:
                EnterSetup();
                break;

            case GameFlow.PlayerTurn:
                EnterPlayerTurn(fromSetup: previousFlow == GameFlow.Setup);
                break;

            case GameFlow.EnemyTurn:
                EnterEnemyTurn();
                break;

            case GameFlow.Resolution:
            case GameFlow.GameEnd:
                EnterNonInteractive();
                break;
        }
    }

    private void EnterSetup()
    {
        _view.SetMood(BoardLightingMood.SetupDim);
        _view.SetCardLight(CardLightMode.Active);
        _view.SetActivePieceBreath(ActivePieceBreathMode.Off);
        ClearAllActivePieceLights();
    }

    private void EnterPlayerTurn(bool fromSetup)
    {
        if (fromSetup)
            _view.PlayMainLightPulse(BoardLightingMood.Normal);
        else
            _view.SetMood(BoardLightingMood.Normal);

        _view.SetCardLight(CardLightMode.Active);

        RefreshActiveWhitePieces();
        UpdateBreathState();
    }

    private void EnterEnemyTurn()
    {
        _view.SetMood(BoardLightingMood.EnemyTurn);
        _view.SetCardLight(CardLightMode.Locked);
        _view.SetActivePieceBreath(ActivePieceBreathMode.Off);
        ClearAllActivePieceLights();
    }

    private void EnterNonInteractive()
    {
        _view.SetCardLight(CardLightMode.Locked);
        _view.SetActivePieceBreath(ActivePieceBreathMode.Off);
        ClearAllActivePieceLights();
    }
    #endregion

    #region Active Piece & StandbyZone Layer Management
    private void UpdateBreathState()
    {
        _view.SetActivePieceBreath(_litPieceIds.Count > 0
            ? ActivePieceBreathMode.WeakBreath
            : ActivePieceBreathMode.Off);
    }

    private void RefreshActiveWhitePieces()
    {
        ClearAllActivePieceLights();

        uint layerBit = _view.ActivePieceLayerBit;
        if (layerBit == 0u || _viewRegistry == null)
            return;

        // 1. 棋盤上的白方棋子
        if (_boardQuery != null)
        {
            var boardPieces = _boardQuery.GetPiecesByTeam(Team.White);
            if (boardPieces != null)
            {
                foreach (var piece in boardPieces)
                {
                    if (piece == null || piece.CurrentPosition == null || piece.IsCaptured)
                        continue;

                    TryLightPiece(piece.Id);
                }
            }
        }

        // 2. 待命區（StandbyZone）的白方棋子
        if (_standbyZone != null)
        {
            var standbyPieces = _standbyZone.GetStandbyPieces(Team.White);
            if (standbyPieces != null)
            {
                foreach (var piece in standbyPieces)
                {
                    if (piece == null) continue;
                    TryLightPiece(piece.Id);
                }
            }
        }
    }

    private void TryLightPiece(PieceID pieceId)
    {
        if (pieceId == null || _litPieceIds.Contains(pieceId))
            return;

        // 統一由 BoardInputService 判定（自動遵守教學鎖定、角落滿格無法回場等規則）
        if (_boardInputService != null && !_boardInputService.CanSelectPiece(pieceId))
            return;

        SetPieceLit(pieceId, true);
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
    #endregion
}