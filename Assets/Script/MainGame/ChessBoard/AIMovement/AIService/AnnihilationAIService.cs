using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

/// 評分優先序：
/// 1. 安全吃子（目標價值高者優先）
/// 2. 划算／等價兌子（目標價值 >= 己方價值）
/// 3. 安全逼近（縮短與最近白棋的曼哈頓距離，避免原地橫移）
/// 4. 虧本兌子 → 最後才是踩入敵方射程的非吃子步（優先犧牲低價值棋子）
public class AnnihilationAIService : IAIService, IFallbackAIService
{
    [InjectOptional] private readonly IThreatQueryService _threatQuery;
    [InjectOptional] private readonly ITutorialOverrideService _overrideService;
    [Inject] private readonly IBoardQueryService _queryService;
    [Inject] private readonly IMoveValidateService _validator;

    private const Team AITeam = Team.Black;
    private const Team OpponentTeam = Team.White;

    private readonly bool _avoidUnfavorableTrades;

    public Task<AIMovement> ExecuteMoveAsync()
    {
        // 1. 【最高優先】教學強制指令攔截
        if (_overrideService != null && _overrideService.TryGetForcedAIMove(out string forcedMove))
        {
            return Task.FromResult(ExecuteForcedMove(forcedMove));
        }

        return CalculateBestAnnihilationMoveAsync();
    }

    public Task<AIMovement> CalculateFallbackMoveAsync()
        => CalculateBestAnnihilationMoveAsync();

    private Task<AIMovement> CalculateBestAnnihilationMoveAsync()
    {
        try
        {
            var whitePieces = GetAlivePieces(OpponentTeam);
            var blackPieces = GetAlivePieces(AITeam);

            if (whitePieces.Count == 0 || blackPieces.Count == 0)
            {
                return Task.FromResult(AIMovement.NoLegalMoves());
            }

            var dimensions = _queryService.Dimensions;
            bool hasBest = false;
            int bestScore = int.MinValue;
            PieceID bestPieceId = null;
            PiecePosition bestFrom = null;
            PiecePosition bestTo = null;

            foreach (var blackPiece in blackPieces)
            {
                var fromPos = blackPiece.CurrentPosition;
                if (fromPos == null) continue;

                int myValue = GetPieceValue(blackPiece.Type);
                int currentMinDist = GetMinManhattanDistance(fromPos, whitePieces);

                for (int x = 0; x < dimensions.BoardSizeX; x++)
                {
                    for (int y = 0; y < dimensions.BoardSizeY; y++)
                    {
                        var targetPos = new PiecePosition(x, y);
                        if (!_validator.IsValidMove(blackPiece.Id, targetPos)) continue;

                        var occupant = _queryService.GetPieceAt(targetPos);
                        bool isCapture = occupant != null && !occupant.IsCaptured && occupant.Team == OpponentTeam;
                        bool isThreatened = _avoidUnfavorableTrades &&
                                            _threatQuery != null &&
                                            _threatQuery.IsPositionThreatenedAfterMove(blackPiece.Id, targetPos);

                        int score = EvaluateMove(
                            myValue,
                            currentMinDist,
                            targetPos,
                            isCapture ? occupant : null,
                            isThreatened,
                            whitePieces);

                        if (!hasBest || score > bestScore)
                        {
                            hasBest = true;
                            bestScore = score;
                            bestPieceId = blackPiece.Id;
                            bestFrom = fromPos;
                            bestTo = targetPos;
                        }
                    }
                }
            }

            if (hasBest)
            {
                Debug.Log($"[AnnihilationAI] 決定移動: 棋子 {bestPieceId} ({bestFrom.X},{bestFrom.Y}) → ({bestTo.X},{bestTo.Y})，評分: {bestScore}");
                return Task.FromResult(AIMovement.Success(bestPieceId, bestFrom, bestTo));
            }

            return Task.FromResult(AIMovement.NoLegalMoves());
        }
        catch (Exception ex)
        {
            Debug.LogError($"[AnnihilationAI] 運算異常: {ex.Message}");
            return Task.FromResult(AIMovement.EngineError(ex));
        }
    }

    private int EvaluateMove(
        int myValue,
        int currentMinDist,
        PiecePosition targetPos,
        ChessPiece capturedEnemy,
        bool isThreatened,
        List<ChessPiece> whitePieces)
    {
        // 吃子後對「其他存活白棋」的壓迫距離（若這步吃掉最後一顆白棋，距離為 0）
        int nextMinDist = GetMinManhattanDistance(targetPos, whitePieces, excludePiece: capturedEnemy);

        if (capturedEnemy != null)
        {
            int targetValue = GetPieceValue(capturedEnemy.Type);

            // 吃掉最後一顆白棋直接全滅獲勝，無需在意威脅
            if (whitePieces.Count == 1)
                return 10000;

            if (!isThreatened)
            {
                // Tier 1：免費安全吃子，優先吃高價值棋子
                return 3000 + targetValue * 10 - nextMinDist;
            }

            int tradeDelta = targetValue - myValue;
            if (tradeDelta >= 0)
            {
                // Tier 2：划算或等價兌子
                return 2000 + tradeDelta * 10 + targetValue - nextMinDist;
            }

            // Tier 4：虧本兌子（至少換掉對方一顆棋，仍略優於白白走進射程送死）
            return -500 + tradeDelta * 10 - nextMinDist;
        }

        // 非吃子步：鼓勵真正拉近距離
        int distProgress = currentMinDist - nextMinDist;

        if (!isThreatened)
        {
            // Tier 3：安全逼近
            return 1000 - nextMinDist * 20 + distProgress * 15;
        }

        // Tier 5：無意義走進敵方攻擊範圍（盡量避免；迫不得已時派最便宜的棋子）
        return -1500 - myValue * 10 - nextMinDist * 10;
    }

    private AIMovement ExecuteForcedMove(string forcedMove)
    {
        if (forcedMove == "skip_turn")
        {
            Debug.Log("[AnnihilationAI] 教學指定跳過回合");
            return AIMovement.NoLegalMoves();
        }

        var parseResult = UCIParser.Parse(forcedMove);
        if (!parseResult.IsSuccess)
        {
            Debug.LogWarning($"[AnnihilationAI] 教學強制步 UCI 解析失敗: {parseResult.Error}");
            return AIMovement.ParseError(forcedMove, parseResult.Error);
        }

        var data = parseResult.Value;
        var from = new PiecePosition(data.FromX, data.FromY);
        var to = new PiecePosition(data.ToX, data.ToY);
        var piece = _queryService.GetPieceAt(from);

        if (piece == null || piece.IsCaptured)
        {
            return AIMovement.DomainValidationFailed($"教學強制步起點 ({from.X},{from.Y}) 找不到有效棋子");
        }

        Debug.Log($"[AnnihilationAI] 執行教學強制步: {forcedMove}");
        return AIMovement.Success(piece.Id, from, to);
    }

    private List<ChessPiece> GetAlivePieces(Team team)
        => _queryService.GetPiecesForTeam(team).Where(p => !p.IsCaptured).ToList();

    private static int GetMinManhattanDistance(
        PiecePosition from,
        List<ChessPiece> targets,
        ChessPiece excludePiece = null)
    {
        int minDist = int.MaxValue;
        foreach (var target in targets)
        {
            if (excludePiece != null && object.Equals(target.Id, excludePiece.Id))
                continue;
            if (target.CurrentPosition == null)
                continue;

            int d = Math.Abs(from.X - target.CurrentPosition.X) +
                    Math.Abs(from.Y - target.CurrentPosition.Y);
            if (d < minDist) minDist = d;
        }

        return minDist == int.MaxValue ? 0 : minDist;
    }

    private static int GetPieceValue(ChessPieceType type) => type switch
    {
        ChessPieceType.Pawn => 10,
        ChessPieceType.Knight => 30,
        ChessPieceType.Bishop => 30,
        ChessPieceType.Rook => 50,
        ChessPieceType.Queen => 90,
        ChessPieceType.King => 100,
        _ => 10
    };
}
