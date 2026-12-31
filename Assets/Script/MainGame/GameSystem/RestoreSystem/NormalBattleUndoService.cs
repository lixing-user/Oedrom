using System;
using System.Collections.Generic;
using System.Linq;
using ChessPieceCardProduction;
using UnityEngine;
using Zenject;

public interface INormalBattleUndoService
{
    bool CanUndo { get; }
    void OnPlayerTurnEntered();
    void OnPlayerTurnExited();
    bool TryUndo();
    void ClearHistory();
}

public class NormalBattleUndoService : INormalBattleUndoService, IInitializable, IDisposable
{
    #region Fields & Properties
    private readonly SignalBus _signalBus;
    private readonly IBoardQueryService _boardQuery;
    private readonly IGameBoard _gameBoard;
    private readonly IPieceSpawner _pieceSpawner;
    [InjectOptional] private readonly IHandService _handService;
    [InjectOptional] private readonly IDeckService _deckService;
    private readonly IBoardVisualizer _boardVisualizer;
    private readonly BattleContextHolder _battleContext;
    private readonly GameFlowStateMachine _flowMachine;

    private readonly Stack<NormalBattleTurnSnapshot> _history = new();
    private bool _isPlayerTurn = false;
    private bool _isUndoing = false;

    public bool CanUndo
    {
        get
        {
            if (!_isPlayerTurn || _isUndoing || _history.Count == 0)
                return false;

            var top = _history.Peek();
            if (top == null || !top.HasBoardSnapshot)
                return false;

            return _history.Count > 1 || HasStateChangedFrom(top);
        }
    }

    public NormalBattleUndoService(
        SignalBus signalBus,
        IBoardQueryService boardQuery,
        IGameBoard gameBoard,
        IPieceSpawner pieceSpawner,
        IBoardVisualizer boardVisualizer,
        BattleContextHolder battleContext,
        GameFlowStateMachine flowMachine)
    {
        _signalBus = signalBus;
        _boardQuery = boardQuery;
        _gameBoard = gameBoard;
        _pieceSpawner = pieceSpawner;
        _boardVisualizer = boardVisualizer;
        _battleContext = battleContext;
        _flowMachine = flowMachine;
    }
    #endregion

    public void Initialize()
    {
        _signalBus.Subscribe<RequestTurnUndoSignal>(OnUndoRequested);
        _signalBus.Subscribe<ForceBattleResetSignal>(OnBattleReset);
        _signalBus.Subscribe<GameEndedSignal>(OnGameEnded);
        _signalBus.Subscribe<BoardInitializedSignal>(OnBoardInitialized);
    }

    public void Dispose()
    {
        _signalBus.TryUnsubscribe<RequestTurnUndoSignal>(OnUndoRequested);
        _signalBus.TryUnsubscribe<ForceBattleResetSignal>(OnBattleReset);
        _signalBus.TryUnsubscribe<GameEndedSignal>(OnGameEnded);
        _signalBus.TryUnsubscribe<BoardInitializedSignal>(OnBoardInitialized);
        _history.Clear();
    }

    public void OnPlayerTurnEntered()
    {
        _isPlayerTurn = true;

        if (_isUndoing) return;

        TryPushSnapshot("PlayerTurn 進入");
        NotifyAvailabilityChanged();
    }

    public void OnPlayerTurnExited()
    {
        _isPlayerTurn = false;
        NotifyAvailabilityChanged();
    }

    public void ClearHistory()
    {
        _history.Clear();
        NotifyAvailabilityChanged();
    }

    private void OnUndoRequested() => TryUndo();
    private void OnBattleReset(ForceBattleResetSignal signal) => ClearHistory();
    private void OnGameEnded(GameEndedSignal signal) => ClearHistory();

    private void OnBoardInitialized()
    {
        if (_isPlayerTurn && !_isUndoing && _history.Count == 0)
        {
            TryPushSnapshot("棋盤初始化完成補拍");
            NotifyAvailabilityChanged();
        }
    }

    private void TryPushSnapshot(string reason)
    {
        var snapshot = CaptureCurrentSnapshot();

        if (!snapshot.HasBoardSnapshot)
        {
            Debug.LogWarning($"[NormalBattleUndo] 盤面目前無有效棋子，跳過快照紀錄 ({reason})");
            return;
        }

        if (_history.Count == 0 || HasStateChangedFrom(_history.Peek()))
        {
            _history.Push(snapshot);
            Debug.Log($"[NormalBattleUndo] 已紀錄回合快照 ({reason})，棋子數: {snapshot.BoardPieces.Count}，手牌數: {snapshot.HandCards?.Count ?? 0}，堆疊深度: {_history.Count}");
        }
    }

    public bool TryUndo()
    {
        if (!CanUndo)
        {
            Debug.LogWarning("[NormalBattleUndo] 當前狀態無法執行反悔");
            return false;
        }

        _isUndoing = true;

        try
        {
            if (!HasStateChangedFrom(_history.Peek()) && _history.Count > 1)
            {
                _history.Pop();
            }

            var targetSnapshot = _history.Peek();
            if (targetSnapshot == null || !targetSnapshot.HasBoardSnapshot)
            {
                Debug.LogWarning("[NormalBattleUndo] 目標快照缺少有效棋盤資料，中止還原");
                return false;
            }

            RestoreSnapshot(targetSnapshot);
            Debug.Log($"[NormalBattleUndo] 反悔還原完成，剩餘可回溯層數: {_history.Count}");
            return true;
        }
        finally
        {
            _isUndoing = false;
            NotifyAvailabilityChanged();
        }
    }

    /// <summary>
    /// 只取得目前真正在棋盤上且座標有效的棋子（過濾已陣亡、待命區或 CurrentPosition 為 null 的棋子）
    /// </summary>
    private List<ChessPiece> GetActiveBoardPieces()
    {
        return _boardQuery.GetAllPieces()
            .Where(p => p != null
                     && !p.IsCaptured
                     && p.State != PieceState.InStandby
                     && p.CurrentPosition != null)
            .ToList();
    }

    private NormalBattleTurnSnapshot CaptureCurrentSnapshot()
    {
        var pieces = GetActiveBoardPieces()
            .Select(p => new PieceDTO(p))
            .ToList();

        List<CardDTO> hand = null;
        if (_handService != null)
        {
            var handSnapshot = _handService.CreateHandSnapshot();
            if (handSnapshot != null && handSnapshot.Count > 0)
            {
                hand = handSnapshot;
            }
        }

        return new NormalBattleTurnSnapshot(pieces, hand);
    }

    private void RestoreSnapshot(NormalBattleTurnSnapshot snapshot)
    {
        if (snapshot == null || !snapshot.HasBoardSnapshot)
        {
            Debug.LogWarning("[NormalBattleUndo] 快照無有效棋子資料，略過盤面清空與重建");
            return;
        }

        // 1. 清除殘留的格子高光與懸停框
        _boardVisualizer.RemoveHighlightTiles();
        _boardVisualizer.RemoveHoverTile();

        // 2. 銷毀所有棋子 View 並清空邏輯棋盤與未派發事件
        _pieceSpawner.RemoveAllPieces();
        _gameBoard.ClearBoard();
        _gameBoard.ClearEvents();

        // 3. 依快照原位重建所有棋子
        foreach (var dto in snapshot.BoardPieces)
        {
            PieceID pieceId = PieceID.FromString(dto.Pieceid);
            PiecePosition pos = new PiecePosition(dto.currentX, dto.currentY);
            Team team = (Team)dto.team;

            var restoredPiece = _pieceSpawner.SpawnPieceWithId(pieceId, dto.type, pos, team);

            if (restoredPiece != null && dto.isReversed)
                restoredPiece.ReverseDirection();
        }
        _gameBoard.ClearEvents();

        // 4. 有手牌快照才還原手牌與 UI；無手牌快照時只還原棋盤
        if (snapshot.HasHandSnapshot && _handService != null)
        {
            _handService.RestoreFromSnapshot(snapshot.HandCards);
            _deckService?.ReloadCardViews();
        }

        // 5. 重新標記戰鬥主次目標
        var currentBattle = _battleContext?.CurrentBattle;
        if (currentBattle != null)
        {
            _signalBus.Fire(new MarkTargetPieceSignal
            {
                TargetPieceId = currentBattle.DefenderId,
                IsPrimary = true
            });

            _signalBus.Fire(new MarkTargetPieceSignal
            {
                TargetPieceId = currentBattle.AttackerId,
                IsPrimary = false
            });
        }
    }

    private bool HasStateChangedFrom(NormalBattleTurnSnapshot snapshot)
    {
        if (snapshot == null || !snapshot.HasBoardSnapshot)
            return true;

        var currentPieces = GetActiveBoardPieces();
        if (currentPieces.Count != snapshot.BoardPieces.Count)
            return true;

        var snapshotPieceMap = snapshot.BoardPieces.ToDictionary(p => p.Pieceid);
        foreach (var piece in currentPieces)
        {
            if (!snapshotPieceMap.TryGetValue(piece.Id.Value, out var dto))
                return true;

            if (piece.CurrentPosition.X != dto.currentX ||
                piece.CurrentPosition.Y != dto.currentY ||
                (int)piece.Team != dto.team)
                return true;
        }

        if (snapshot.HasHandSnapshot && _handService != null)
        {
            var currentHand = _handService.GetHandCards();
            if (currentHand == null || currentHand.Count != snapshot.HandCards.Count)
                return true;

            for (int i = 0; i < currentHand.Count; i++)
            {
                if (currentHand[i].CardId.Value != snapshot.HandCards[i].cardId ||
                    currentHand[i].GetStatus() != snapshot.HandCards[i].status)
                    return true;
            }
        }

        return false;
    }

    private void NotifyAvailabilityChanged()
    {
        _signalBus.Fire(new UndoAvailabilityChangedSignal(CanUndo));
    }
}