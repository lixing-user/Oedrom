using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

/// <summary>建議的原因,讓提示 UI 可以顯示不同的說明文字。</summary>
public enum AdviceReason
{
    WinningCapture,   // 這手能直接吃掉對方 target piece(立即獲勝)
    DefendTarget,     // 我方 target piece 下一手會被吃,這手化解威脅
    ApproachTarget    // 沒有立即勝負局面,朝對方 target piece 逼近
}

public sealed class TacticalAdvice
{
    public AIMovement Move { get; }
    public AdviceReason Reason { get; }

    public TacticalAdvice(AIMovement move, AdviceReason reason)
    {
        Move = move;
        Reason = reason;
    }
}

/// <summary>
/// 戰術層建議介面,AIService(黑方哨兵)與 MoveHintService(白方提示)共用。
/// 兩個方法都以參數指定「為哪一方出主意」,不綁死黑方。
/// </summary>
public interface ITacticalAdvisorService
{
    /// <summary>
    /// Tier 0 / Tier 1 等級的關鍵手;沒有這種局面回傳 null,
    /// 代表可以放心採用 Stockfish 的建議。
    /// </summary>
    AIMovement TryGetCriticalMove(Team aiTeam, Team opponentTeam);

    /// <summary>
    /// 為 team 方產生一個「帶原因」的建議。純函式、無狀態:
    /// 不會動到 AI 自己的獵手記憶(_currentHunterId),所以可以安全地替玩家
    /// (白方)算提示。includeApproach 為 true 時,沒有關鍵手會再補一個
    /// 「朝對方 target 逼近」的建議。
    /// </summary>
    TacticalAdvice GetAdvice(Team team, Team opponentTeam, bool includeApproach);
}

/// <summary>
/// 取代 FallbackTacticalAI / MGFFallbackAI / ManhattanChaserAIService,
/// 同時是 IAIService(第 N 手後的主力)、IFallbackAIService(Stockfish 失敗時
/// 的備案)、ITacticalAdvisorService(哨兵 + 玩家提示)。
///
/// 決策分層(數字越小優先度越高):
///  Tier 0  能直接吃掉敵方 target piece → 立即獲勝。
///          (已確認 ResolutionFlowStateS:attacker/defender 任一死亡對稱地結束戰鬥)
///  Tier 1  我方 target piece 下一手會被吃 → 退到安全格,或反吃威脅者。
///  Tier 2  持續追擊敵方 target piece,獵手有記憶、不會每回合洗牌(僅 AI 路徑)。
///  Tier 3  舊版貪婪解當安全網。
///
/// excludeKingFromMoves 對應舊版 MGFFallbackAI「King 不參與移動」的行為,
/// 只套用在 AI(黑方)這一邊,不會影響替玩家(白方)算提示。
///
/// GetAlivePieces 會過濾 IsCaptured:ResolutionFlowStateS 需要另外檢查
/// IsCaptured,代表既有查詢會回傳已死但物件仍殘留的棋子。
///
/// 已知限制:Tier 1「退到安全格」用的是目前盤面,沒有模擬己方落子後的局面;
/// 對 Knight 這類跳躍攻擊基本精確,滑動棋子的「擋路線」防守則無法處理。
/// 另外假設 IsValidMove 對「非當前走棋方」的棋子也回傳純幾何合法性。
/// </summary>
public class PriorityTacticalAI : IAIService, IFallbackAIService, ITacticalAdvisorService
{
    [Inject] private readonly IBoardQueryService _boardQuery;
    [Inject] private readonly IMoveValidateService _validator;
    [Inject] private readonly ITargetPieceService _targetPieceService;
    [InjectOptional] private readonly IThreatQueryService _threatQuery;

    private const Team AITeam = Team.Black;
    private const Team OpponentTeam = Team.White;

    private readonly bool _excludeKingFromMoves;

    // 獵手記憶(僅 AI 路徑使用)。PieceID 是 class,null 代表尚未指派。
    private PieceID _currentHunterId;

    public PriorityTacticalAI(bool excludeKingFromMoves = false)
    {
        _excludeKingFromMoves = excludeKingFromMoves;
    }

    // ================= IAIService =================
    public Task<AIMovement> ExecuteMoveAsync() => CalculateFallbackMoveAsync();

    // ================= IFallbackAIService =================
    public Task<AIMovement> CalculateFallbackMoveAsync()
    {
        try
        {
            var critical = TryGetCriticalMove(AITeam, OpponentTeam);
            if (critical != null) return Task.FromResult(critical);

            var hunt = TryHuntEnemyTarget();
            if (hunt != null) return Task.FromResult(hunt);

            var greedy = TryGreedyCaptureOrApproach();
            if (greedy != null) return Task.FromResult(greedy);

            return Task.FromResult(AIMovement.NoLegalMoves());
        }
        catch (Exception ex)
        {
            Debug.LogError($"[PriorityTacticalAI] 計算後備步驟時發生例外: {ex.Message}");
            return Task.FromResult(AIMovement.EngineError(ex));
        }
    }

    // ================= ITacticalAdvisorService =================
    public AIMovement TryGetCriticalMove(Team aiTeam, Team opponentTeam)
        => TryGetCriticalAdvice(aiTeam, opponentTeam)?.Move;

    public TacticalAdvice GetAdvice(Team team, Team opponentTeam, bool includeApproach)
    {
        try
        {
            var critical = TryGetCriticalAdvice(team, opponentTeam);
            if (critical != null || !includeApproach) return critical;

            var approach = FindApproachMove(team, opponentTeam);
            return approach != null ? new TacticalAdvice(approach, AdviceReason.ApproachTarget) : null;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[PriorityTacticalAI] 計算建議時發生例外: {ex.Message}");
            return null;
        }
    }

    #region 內部邏輯
    private TacticalAdvice TryGetCriticalAdvice(Team team, Team opponentTeam)
    {
        // Tier 0: 能直接吃掉對方 target piece。
        var enemyTarget = _targetPieceService.GetTargetPiece(opponentTeam);
        if (enemyTarget != null && enemyTarget.CurrentPosition != null)
        {
            var winningMove = FindCaptureMove(team, enemyTarget.CurrentPosition);
            if (winningMove != null)
            {
                Debug.Log($"[PriorityTacticalAI] Tier0 命中({team}):可直接吃掉對方 target piece。");
                return new TacticalAdvice(winningMove, AdviceReason.WinningCapture);
            }
        }

        // Tier 1: 我方 target piece 下一手就會被吃。
        var myTarget = _targetPieceService.GetTargetPiece(team);
        if (myTarget != null &&
            myTarget.CurrentPosition != null &&
            IsThreatenedAfterMove(myTarget, opponentTeam, myTarget.CurrentPosition))
        {
            var defense = FindDefensiveMove(team, opponentTeam, myTarget);
            if (defense != null)
            {
                Debug.Log($"[PriorityTacticalAI] Tier1 命中({team}):target piece 告急,採用防禦手。");
                return new TacticalAdvice(defense, AdviceReason.DefendTarget);
            }
        }

        return null;
    }

    private AIMovement FindCaptureMove(Team team, PiecePosition targetPos)
    {
        foreach (var piece in GetMovablePool(team))
        {
            if (_validator.IsValidMove(piece.Id, targetPos))
                return AIMovement.Success(piece.Id, piece.CurrentPosition, targetPos);
        }
        return null;
    }

    private AIMovement FindDefensiveMove(Team team, Team opponentTeam, ChessPiece myTarget)
    {
        // 選項 A: target piece 自己退到安全格（優先考慮能順手吃子的安全格）。
        var safeMove = GetLegalMoves(myTarget)
            .Where(m => !IsThreatenedAfterMove(myTarget, opponentTeam, m.to))
            .OrderByDescending(m => m.isCapture)
            .FirstOrDefault();

        if (safeMove.to != null)
        {
            Debug.Log($"[PriorityTacticalAI] Target piece 撤往安全格 ({safeMove.to.X},{safeMove.to.Y})。");
            return AIMovement.Success(myTarget.Id, myTarget.CurrentPosition, safeMove.to);
        }

        // 選項 B: 找不到安全格，反吃威脅來源。
        var attackers = GetThreateningPieces(opponentTeam, myTarget.CurrentPosition);
        foreach (var attacker in attackers)
        {
            if (attacker.CurrentPosition == null) continue;

            var counter = FindCaptureMove(team, attacker.CurrentPosition);
            if (counter != null)
            {
                Debug.Log($"[PriorityTacticalAI] 無安全格可退,反吃威脅者 {attacker.Id}。");
                return counter;
            }
        }

        Debug.LogWarning("[PriorityTacticalAI] Target piece 面臨無法化解的威脅。");
        return null;
    }

    // AI(黑方)路徑:獵手有記憶,不會每回合洗牌。
    private AIMovement TryHuntEnemyTarget()
    {
        var enemyTarget = _targetPieceService.GetTargetPiece(OpponentTeam);
        if (enemyTarget == null || enemyTarget.CurrentPosition == null) return null;

        var myPieces = GetMovablePool(AITeam);
        if (myPieces.Count == 0) return null;

        ChessPiece hunter = null;
        if (_currentHunterId != null)
        {
            hunter = myPieces.FirstOrDefault(p => object.Equals(p.Id, _currentHunterId));
            if (hunter == null) _currentHunterId = null; // 獵手已死或不可用,重新指派
        }

        if (hunter == null)
        {
            hunter = PickNearestMobilePiece(myPieces, enemyTarget);
            if (hunter == null) return null;

            _currentHunterId = hunter.Id;
            Debug.Log($"[PriorityTacticalAI] 指派新獵手 {hunter.Id}。");
        }

        var move = PickHuntMove(hunter, enemyTarget);
        if (move == null)
        {
            Debug.Log($"[PriorityTacticalAI] 獵手 {hunter.Id} 已無合法動作,釋出獵手身份。");
            _currentHunterId = null;
        }
        return move;
    }

    // 玩家提示路徑:無狀態,每次重新挑最近且可動的棋子,不動到 _currentHunterId。
    private AIMovement FindApproachMove(Team team, Team opponentTeam)
    {
        var enemyTarget = _targetPieceService.GetTargetPiece(opponentTeam);
        if (enemyTarget == null || enemyTarget.CurrentPosition == null) return null;

        var hunter = PickNearestMobilePiece(GetMovablePool(team), enemyTarget);
        return hunter == null ? null : PickHuntMove(hunter, enemyTarget);
    }

    private ChessPiece PickNearestMobilePiece(List<ChessPiece> pool, ChessPiece enemyTarget)
    {
        return pool
            .Where(p => GetLegalMoves(p).Count > 0)
            .OrderBy(p => ManhattanDistance(p.CurrentPosition, enemyTarget.CurrentPosition))
            .FirstOrDefault();
    }

    private AIMovement PickHuntMove(ChessPiece hunter, ChessPiece enemyTarget)
    {
        var legalMoves = GetLegalMoves(hunter);
        if (legalMoves.Count == 0) return null;

        var best = legalMoves
            .OrderByDescending(m => m.isCapture)
            .ThenBy(m => ManhattanDistance(m.to, enemyTarget.CurrentPosition))
            .First();

        return AIMovement.Success(hunter.Id, hunter.CurrentPosition, best.to);
    }

    private AIMovement TryGreedyCaptureOrApproach()
    {
        var whitePieces = GetAlivePieces(OpponentTeam);
        var blackPieces = GetMovablePool(AITeam);
        if (whitePieces.Count == 0 || blackPieces.Count == 0) return null;

        var candidates = new List<(PieceID pieceId, PiecePosition from, PiecePosition to, bool isCapture, int dist)>();

        foreach (var piece in blackPieces)
        {
            foreach (var move in GetLegalMoves(piece))
            {
                int minDist = whitePieces.Min(w => ManhattanDistance(move.to, w.CurrentPosition));
                candidates.Add((piece.Id, piece.CurrentPosition, move.to, move.isCapture, minDist));
            }
        }

        if (!candidates.Any()) return null;

        var captures = candidates.Where(c => c.isCapture).ToList();
        var best = captures.Any()
            ? captures.OrderBy(c => c.dist).First()
            : candidates.OrderBy(c => c.dist).First();

        return AIMovement.Success(best.pieceId, best.from, best.to);
    }
    #endregion

    #region 威脅查詢與工具方法
    /// <summary>
    /// 查詢 piece 移動到 targetPos 後是否會受 opponentTeam 威脅
    /// （傳入 piece.CurrentPosition 即等同檢查原地是否告急）。
    /// 優先使用 IThreatQueryService；未綁定時安全降級為 validator 掃描。
    /// </summary>
    private bool IsThreatenedAfterMove(ChessPiece piece, Team opponentTeam, PiecePosition targetPos)
    {
        if (_threatQuery != null)
        {
            return _threatQuery.IsPositionThreatenedAfterMove(piece.Id, targetPos);
        }

        foreach (var enemy in GetAlivePieces(opponentTeam))
        {
            if (_validator.IsValidMove(enemy.Id, targetPos))
                return true;
        }
        return false;
    }

    /// <summary>
    /// 找出目前能直接吃到 targetPos（已佔據格）的敵方存活棋子，供「無法撤退時反吃威脅者」使用。
    /// </summary>
    private List<ChessPiece> GetThreateningPieces(Team opponentTeam, PiecePosition targetPos)
    {
        var result = new List<ChessPiece>();
        foreach (var enemy in GetAlivePieces(opponentTeam))
        {
            if (_validator.IsValidMove(enemy.Id, targetPos))
                result.Add(enemy);
        }
        return result;
    }

    private List<ChessPiece> GetAlivePieces(Team team)
        => _boardQuery.GetPiecesForTeam(team)
            .Where(p => p != null && !p.IsCaptured && p.CurrentPosition != null)
            .ToList();

    // King 排除只套用在 AI(黑方),不影響替玩家算提示。
    private List<ChessPiece> GetMovablePool(Team team)
    {
        var alive = GetAlivePieces(team);
        return (_excludeKingFromMoves && team == AITeam)
            ? alive.Where(p => p.Type != ChessPieceType.King).ToList()
            : alive;
    }

    private List<(PiecePosition to, bool isCapture)> GetLegalMoves(ChessPiece piece)
    {
        var moves = new List<(PiecePosition to, bool isCapture)>();
        var dims = _boardQuery.Dimensions;

        for (int x = 0; x < dims.BoardSizeX; x++)
        {
            for (int y = 0; y < dims.BoardSizeY; y++)
            {
                var pos = new PiecePosition(x, y);
                if (!_validator.IsValidMove(piece.Id, pos)) continue;

                var occupant = _boardQuery.GetPieceAt(pos);
                bool isCapture = occupant != null && !occupant.IsCaptured && occupant.Team != piece.Team;
                moves.Add((pos, isCapture));
            }
        }
        return moves;
    }

    private static int ManhattanDistance(PiecePosition a, PiecePosition b)
        => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
    #endregion
}