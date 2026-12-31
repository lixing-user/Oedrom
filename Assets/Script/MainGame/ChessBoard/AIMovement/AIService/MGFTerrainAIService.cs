using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

/// <summary>
/// MGF（MainGameField）專用地形戰術 AI。
/// 取代原本的 AIService(SandboxChess) + MGFFallbackAI：
/// - 全程透過 IMoveValidateService (MoveValidatorT + TerrainMoveRule) 遵守地形限制。
/// - 將每顆棋子的掃描與移動範圍限縮在自身周圍 (2 * radius + 1) 的方框內（預設 radius = 2，即 5×5）。
/// - 預設禁止移動黑方 King。
/// - 評分優先序：主動攻擊白棋（觸發戰鬥） > 縮短與最近白棋距離 > 避開立刻走回上一回合原格。
/// </summary>
public class MGFTerrainAIService : IAIService
{
    [Inject] private readonly ITutorialOverrideService _overrideService;
    [Inject] private readonly IBoardQueryService _queryService;
    [Inject] private readonly IMoveValidateService _validator;

    private readonly int _moveRadius;
    private readonly bool _excludeKing;

    private const Team AITeam = Team.Black;
    private const Team OpponentTeam = Team.White;

    // 輕量防折返記憶：記錄上一回合移動的棋子與起點，避免在地形障礙旁來回踏步
    private PieceID _lastMovedPieceId;
    private PiecePosition _lastFromPos;

    public MGFTerrainAIService(int moveRadius = 2, bool excludeKing = true)
    {
        _moveRadius = moveRadius;
        _excludeKing = excludeKing;
    }

    public Task<AIMovement> ExecuteMoveAsync()
    {
        try
        {
            // 1. 【最高優先】教學強制指令攔截
            if (_overrideService != null && _overrideService.TryGetForcedAIMove(out string forcedMove))
            {
                return Task.FromResult(ExecuteForcedMove(forcedMove));
            }

            // 2. 取得場上存活棋子
            var whitePieces = GetAlivePieces(OpponentTeam);
            var blackPieces = GetAlivePieces(AITeam);

            if (_excludeKing)
            {
                blackPieces = blackPieces.Where(p => p.Type != ChessPieceType.King).ToList();
            }

            if (whitePieces.Count == 0 || blackPieces.Count == 0)
            {
                return Task.FromResult(AIMovement.NoLegalMoves());
            }

            // 3. 在每顆黑棋周圍 5×5 視窗內搜尋合法步並評分
            var dims = _queryService.Dimensions;
            bool hasBest = false;
            int bestScore = int.MinValue;
            PieceID bestPieceId = null;
            PiecePosition bestFrom = null;
            PiecePosition bestTo = null;

            foreach (var blackPiece in blackPieces)
            {
                var fromPos = blackPiece.CurrentPosition;
                if (fromPos == null) continue;

                int currentMinDist = GetMinManhattanDistance(fromPos, whitePieces);

                int minX = Math.Max(0, fromPos.X - _moveRadius);
                int maxX = Math.Min(dims.BoardSizeX - 1, fromPos.X + _moveRadius);
                int minY = Math.Max(0, fromPos.Y - _moveRadius);
                int maxY = Math.Min(dims.BoardSizeY - 1, fromPos.Y + _moveRadius);

                for (int x = minX; x <= maxX; x++)
                {
                    for (int y = minY; y <= maxY; y++)
                    {
                        if (x == fromPos.X && y == fromPos.Y) continue;

                        var targetPos = new PiecePosition(x, y);
                        if (!_validator.IsValidMove(blackPiece.Id, targetPos)) continue;

                        var occupant = _queryService.GetPieceAt(targetPos);
                        bool isCapture = occupant != null && !occupant.IsCaptured && occupant.Team == OpponentTeam;

                        int score = EvaluateMove(
                            blackPiece,
                            fromPos,
                            targetPos,
                            currentMinDist,
                            isCapture ? occupant : null,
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
                _lastMovedPieceId = bestPieceId;
                _lastFromPos = bestFrom;

                Debug.Log($"[MGFTerrainAI] 決定移動: 棋子 {bestPieceId} ({bestFrom.X},{bestFrom.Y}) → ({bestTo.X},{bestTo.Y})，評分: {bestScore}");
                return Task.FromResult(AIMovement.Success(bestPieceId, bestFrom, bestTo));
            }

            return Task.FromResult(AIMovement.NoLegalMoves());
        }
        catch (Exception ex)
        {
            Debug.LogError($"[MGFTerrainAI] 計算移動時發生例外: {ex.Message}");
            return Task.FromResult(AIMovement.EngineError(ex));
        }
    }

    private int EvaluateMove(
        ChessPiece piece,
        PiecePosition fromPos,
        PiecePosition targetPos,
        int currentMinDist,
        ChessPiece capturedEnemy,
        List<ChessPiece> whitePieces)
    {
        int nextMinDist = GetMinManhattanDistance(targetPos, whitePieces, excludePiece: capturedEnemy);

        // 1. 能主動攻擊白棋（發起戰鬥）優先
        if (capturedEnemy != null)
        {
            int targetValue = GetPieceValue(capturedEnemy.Type);
            return 3000 + targetValue * 10 - nextMinDist;
        }

        // 2. 逼近最近白棋，並對「實際縮短距離」額外加分，避免原地平移
        int distProgress = currentMinDist - nextMinDist;
        int score = 1000 - nextMinDist * 20 + distProgress * 15;

        // 3. 若這步剛好走回同一顆棋子上一回合離開的格子，給予扣分防止折返
        if (_lastMovedPieceId != null &&
            _lastFromPos != null &&
            object.Equals(piece.Id, _lastMovedPieceId) &&
            targetPos.X == _lastFromPos.X &&
            targetPos.Y == _lastFromPos.Y)
        {
            score -= 80;
        }

        return score;
    }

    private AIMovement ExecuteForcedMove(string forcedMove)
    {
        if (forcedMove == "skip_turn")
        {
            Debug.Log("[MGFTerrainAI] 教學指定跳過回合");
            return AIMovement.NoLegalMoves();
        }

        var parseResult = UCIParser.Parse(forcedMove);
        if (!parseResult.IsSuccess)
        {
            Debug.LogWarning($"[MGFTerrainAI] 教學強制步 UCI 解析失敗: {parseResult.Error}");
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

        Debug.Log($"[MGFTerrainAI] 執行教學強制步: {forcedMove}");
        return AIMovement.Success(piece.Id, from, to);
    }

    private List<ChessPiece> GetAlivePieces(Team team)
        => _queryService.GetPiecesForTeam(team)
            .Where(p => p != null && !p.IsCaptured && p.CurrentPosition != null)
            .ToList();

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